using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using app.Models;
using app.Repositories;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;
using LibGit2Sharp;

namespace app.Services;

public record VersionFile(string Key, string Name, string? DiskPath = null, string? BlobId = null)
{
    public string Change { get; init; } = "";
    public string DisplayName => Change + Name;
}
public record DiffRow(int? BeforeNumber, string Before, bool Removed, int? AfterNumber, string After, bool Added);

public class GitService(Project project, GitCommitRepository commits, ArtifactRepository artifacts,
    ArtifactDependencyRepository links)
{
    internal static string RepositoryPath(int id) => Path.GetFullPath($".papersynchub/{id}.git");
    private readonly string _repository = RepositoryPath(project.Id);

    public Task<string> CheckResultsAsync() => Task.Run(async () =>
    {
        using var db = new ApplicationDbContext();
        var paths = db.Artifacts.Where(a => a.ProjectId == project.Id).ToArray()
            .ToLookup(a => Path.GetFullPath(Path.Combine(project.LocalPath, a.RelativePath)), a => a.Id);
        var warnings = new List<string>();
        string? python = null;
        foreach (var group in paths.Where(p => Path.GetExtension(p.Key).Equals(".py", StringComparison.OrdinalIgnoreCase)))
        {
            var path = group.Key;
            var id = group.First();
            var last = db.ExecutionLogs.Where(r => r.ArtifactId == id)
                .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).FirstOrDefault();
            var name = Path.GetFileName(path);
            if (last == null) { warnings.Add($"{name} — нет запусков"); continue; }
            var check = await RunCheck.InspectAsync(path, last, python ??= await PythonRunner.VersionAsync());
            if (check.Warning) warnings.Add($"{name} — {check.Title}. {check.Detail}");
            if (RunEvidence.Read(last.EvidenceJson) is not { } data) continue;
            foreach (var file in data.Inputs.Concat(data.Outputs))
                if (!paths.Contains(Path.Combine(Path.GetDirectoryName(path)!, file.Name)))
                    warnings.Add($"{name} — {file.Name} не добавлен в проект и не войдёт в снимок");
        }
        return string.Join("\n", warnings);
    });

    public Task<string> DescribeAsync() => Task.Run(() =>
    {
        using var db = new ApplicationDbContext();
        var items = db.Artifacts.Where(a => a.ProjectId == project.Id).ToArray();
        var current = ProjectState.Capture(db, project, items);
        var previous = db.GitCommits.Where(c => c.ProjectId == project.Id && c.CommitHash.Length == 40)
            .OrderByDescending(c => c.CreatedAt).FirstOrDefault();
        using var repo = previous == null ? null : new Repository(_repository);
        var tree = previous == null ? null : Resolve(repo!, previous).Tree;
        var old = tree == null ? null : ProjectState.Read(tree, project.Name);
        var changes = new List<string>();
        var paths = items.ToDictionary(a => a.Id, a => Path.Combine(project.LocalPath, a.RelativePath));
        void ListFiles(string label, IEnumerable<FileState> files)
        {
            var names = files.Select(f => f.Name).ToArray();
            if (names.Length > 0) changes.Add(label + ": " + string.Join(", ", names.Take(5)) +
                (names.Length > 5 ? $" и ещё {names.Length - 5}" : ""));
        }
        ListFiles(old == null ? "Первый снимок" : "Добавлено", current.Files.Where(f => tree?[f.Key] == null));
        if (old == null && current.Files.Length == 0) changes.Add($"Первый снимок проекта «{project.Name}»");
        if (old != null)
        {
            var previousFiles = old.Files.ToHashSet();
            ListFiles("Изменено", current.Files.Where(f => tree![f.Key]?.Target is Blob blob &&
                (blob.Id.Sha != FileHash(paths[f.Id]) || !previousFiles.Contains(f))));
            ListFiles("Удалено", old.Files.ExceptBy(current.Files.Select(f => f.Key), f => f.Key));
        }
        if (old != null && old.Name != current.Name) changes.Add("Переименован проект");
        if (!current.Tasks.SequenceEqual(old?.Tasks ?? [])) changes.Add("Обновлены задачи");
        if (!current.References.SequenceEqual(old?.References ?? [])) changes.Add("Обновлена библиография");
        if (!current.Links.SequenceEqual(old?.Links ?? [])) changes.Add("Изменены связи");
        if (!current.Runs.SequenceEqual(old?.Runs ?? [])) changes.Add("Обновлен журнал запусков");
        return string.Join(" · ", changes);
    });

    private static string FileHash(string path)
    {
        using var file = File.OpenRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        hash.AppendData(Encoding.ASCII.GetBytes($"blob {file.Length}\0"));
        var buffer = new byte[81920];
        int count;
        while ((count = file.Read(buffer)) > 0) hash.AppendData(buffer, 0, count);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private async Task<VersionFile[]> WorkingFiles()
    {
        var items = await artifacts.GetByProjectIdAsync(project.Id);
        return items.Select(a => new VersionFile($"{a.Id}-{Path.GetFileName(a.RelativePath)}",
            Path.GetFileName(a.RelativePath), Path.Combine(project.LocalPath, a.RelativePath))).ToArray();
    }

    public async Task<GitCommit> CreateCommitAsync(string message, string authorName)
    {
        if (await links.HasOutdatedLinksAsync(project.Id))
            throw new InvalidOperationException("В проекте есть устаревшие связи. Проверьте зависимости перед созданием версии.");

        var previous = (await commits.GetByProjectIdAsync(project.Id)).FirstOrDefault(c => c.HasSnapshot);

        var version = await Task.Run(() =>
        {
            using var db = new ApplicationDbContext();
            var items = db.Artifacts.Where(a => a.ProjectId == project.Id).ToArray();
            var state = ProjectState.Capture(db, project, items);
            var paths = items.ToDictionary(a => a.Id, a => Path.Combine(project.LocalPath, a.RelativePath));
            if (!Directory.Exists(_repository) && previous == null)
                Repository.Init(_repository, true);
            using var repo = new Repository(_repository);
            var parent = previous == null ? null : Resolve(repo, previous);
            var tree = new TreeDefinition();
            foreach (var file in state.Files)
            {
                using var input = File.OpenRead(paths[file.Id]);
                tree.Add(file.Key, repo.ObjectDatabase.CreateBlob(input), Mode.NonExecutableFile);
            }
            using var metadata = new MemoryStream(state.Encode());
            tree.Add(ProjectState.Metadata, repo.ObjectDatabase.CreateBlob(metadata), Mode.NonExecutableFile);
            var root = repo.ObjectDatabase.CreateTree(tree);
            if (parent?.Tree.Id == root.Id)
                throw new InvalidOperationException("С последнего снимка проект не изменился.");

            var now = DateTimeOffset.UtcNow;
            var author = new Signature(authorName, $"project-{project.Id}@papersynchub.local", now);
            var commit = repo.ObjectDatabase.CreateCommit(author, author, message, root,
                parent == null ? [] : [parent], false);
            repo.Refs.Add(repo.Head.CanonicalName, commit.Id, true);
            return new GitCommit
            {
                CommitHash = commit.Sha, ProjectId = project.Id, Message = message,
                AuthorName = authorName, CreatedAt = now.UtcDateTime
            };
        });
        await commits.AddAsync(version);
        return version;
    }

    private static Commit Resolve(Repository repo, GitCommit version) =>
        repo.Lookup<Commit>(version.CommitHash) ?? throw new InvalidOperationException("Снимок недоступен.");

    private async Task<VersionFile[]> Files(GitCommit? version)
    {
        if (version == null) return await WorkingFiles();
        using var repo = new Repository(_repository);
        return Resolve(repo, version).Tree.Where(e => e.Name != ProjectState.Metadata).Select(e => new VersionFile(e.Name, e.Name.Split('-', 2)[1], BlobId: e.Target.Id.Sha)).ToArray();
    }

    public async Task<VersionFile[]> TextFiles(GitCommit from, GitCommit? to)
    {
        var left = (await Files(from)).ToDictionary(f => f.Key);
        var right = (await Files(to)).ToDictionary(f => f.Key);
        return right.Keys.Union(left.Keys).Select(key =>
            {
                if (!right.TryGetValue(key, out var current)) return left[key] with { Change = "− " };
                if (!left.TryGetValue(key, out var old)) return current with { Change = "+ " };
                return to != null && current.BlobId != old.BlobId ? current with { Change = "● " } : current;
            })
            .Where(f => FileFormats.IsText(f.Name))
            .OrderByDescending(f => f.Change.Length > 0).ThenBy(f => f.Name).ToArray();
    }

    private static string Read(Stream stream)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true);
        return reader.ReadToEnd();
    }

    private static string? ReadVersion(Repository repo, GitCommit version, string key) =>
        Resolve(repo, version).Tree[key]?.Target is Blob blob ? Read(blob.GetContentStream()) : null;

    public DiffRow[] Compare(GitCommit from, GitCommit? to, VersionFile file)
    {
        using var repo = new Repository(_repository);
        var before = ReadVersion(repo, from, file.Key);
        var after = to != null ? ReadVersion(repo, to, file.Key)
            : file.DiskPath == null ? null : Read(File.OpenRead(file.DiskPath));
        if (before == after) return [];
        if (before == null || after == null)
        {
            var lines = (before ?? after)!.ReplaceLineEndings("\n").Split('\n');
            return lines.Select((line, i) => before == null
                ? new DiffRow(null, "", false, i + 1, line, true)
                : new DiffRow(i + 1, line, true, null, "", false)).ToArray();
        }
        var diff = SideBySideDiffBuilder.Diff(before, after, ignoreWhiteSpace: false);
        return diff.OldText.Lines.Zip(diff.NewText.Lines, (l, r) =>
            new DiffRow(l.Position, l.Text ?? "", l.Type is ChangeType.Deleted or ChangeType.Modified,
                r.Position, r.Text ?? "", r.Type is ChangeType.Inserted or ChangeType.Modified)).ToArray();
    }
}
