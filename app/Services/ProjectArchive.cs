using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using app.Models;
using LibGit2Sharp;
using Microsoft.EntityFrameworkCore;

namespace app.Services;

public static class ProjectArchive
{
    internal const string TemplatesPath = ".papersynchub/templates.json";
    private record Payload(int Index, string Digest);
    private record State(ProjectState Data, Dictionary<int, Payload> Files);
    private record Snapshot(string Message, string Author, DateTime Created, State? Content);
    private record Package(DateTime Created, DateTime? Updated, State Current, Snapshot[] History);
    private record Manifest(int Version, Package[] Projects, ArticleTemplate[] Templates);
    private const long MaxManifest = 128L * 1024 * 1024;
    private const string ManifestName = "papersynchub.json";

    public static Task ExportAsync(string destination, int? projectId = null, string? snapshot = null) =>
        Task.Run(() =>
        {
            if (snapshot != null && projectId == null) throw new ArgumentException("Укажите проект снимка.");
            using var db = new ApplicationDbContext();
            using var transaction = db.Database.BeginTransaction(System.Data.IsolationLevel.Serializable);
            var projects = db.Projects.AsNoTracking().Where(p => projectId == null || p.Id == projectId).ToArray();
            if (projectId != null && projects.Length == 0) throw new InvalidOperationException("Проект не найден.");
            var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
                {
                    var blobs = new Dictionary<string, Payload>();
                    int index = 0;
                    Payload Store(Stream input)
                    {
                        using (input)
                        using (var output = zip.CreateEntry($"files/{++index}").Open())
                        using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                        {
                            var buffer = new byte[81920];
                            int n;
                            while ((n = input.Read(buffer)) > 0)
                            {
                                output.Write(buffer, 0, n);
                                hash.AppendData(buffer, 0, n);
                            }
                            return new(index, Convert.ToHexString(hash.GetHashAndReset()));
                        }
                    }

                    Package Pack(Project project)
                    {
                        var versions = db.GitCommits.AsNoTracking().Where(c => c.ProjectId == project.Id
                            && (snapshot == null || c.CommitHash == snapshot)).OrderBy(c => c.CreatedAt).ToArray();
                        using var repo = versions.Any(v => v.HasSnapshot)
                            ? new Repository(GitService.RepositoryPath(project.Id)) : null;
                        var history = versions.Select(v =>
                        {
                            State? state = null;
                            if (v.HasSnapshot)
                            {
                                var tree = repo!.Lookup<Commit>(v.CommitHash)?.Tree
                                    ?? throw new InvalidDataException($"Снимок {v.CommitHash} недоступен.");
                                var data = ProjectState.Read(tree, project.Name);
                                if (snapshot != null) AddReviewCopy(zip, tree, data);
                                state = new(data, data.Files.ToDictionary(f => f.Id, f =>
                                {
                                    var blob = (Blob)tree[f.Key].Target;
                                    if (!blobs.TryGetValue(blob.Id.Sha, out var item))
                                        blobs[blob.Id.Sha] = item = Store(blob.GetContentStream());
                                    return item;
                                }));
                            }
                            return new Snapshot(v.Message, v.AuthorName, v.CreatedAt, state);
                        }).ToArray();
                        if (snapshot != null)
                        {
                            var selected = history.SingleOrDefault();
                            if (selected?.Content == null) throw new InvalidDataException("Нет данных снимка.");
                            return new(project.CreatedAt, selected.Created, selected.Content, history);
                        }
                        var files = db.Artifacts.AsNoTracking().Where(a => a.ProjectId == project.Id).ToArray();
                        var live = new State(ProjectState.Capture(db, project, files), files.ToDictionary(f => f.Id,
                            f => Store(File.OpenRead(Path.Combine(project.LocalPath, f.RelativePath)))));
                        return new(project.CreatedAt, project.UpdatedAt, live, history);
                    }

                    var manifest = new Manifest(1, projects.Select(Pack).ToArray(), projectId == null ? Templates() : []);
                    using var entry = zip.CreateEntry(ManifestName).Open();
                    JsonSerializer.Serialize(entry, manifest);
                }
                using (var check = ZipFile.OpenRead(temporary))
                    if (check.GetEntry(ManifestName)!.Length > MaxManifest)
                        throw new InvalidDataException("Слишком много метаданных. Экспортируйте проекты отдельно.");
                transaction.Commit();
                File.Move(temporary, destination, true);
            }
            finally { File.Delete(temporary); }
        });

    private static ArticleTemplate[] Templates() => File.Exists(TemplatesPath)
        ? JsonSerializer.Deserialize<ArticleTemplate[]>(File.ReadAllText(TemplatesPath)) ?? throw new InvalidDataException()
        : [];

    // A readable copy for reviewers. Import continues to use only verified manifest payloads.
    private static void AddReviewCopy(ZipArchive zip, Tree tree, ProjectState data)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notes = new List<string> { data.Name, "Материалы снимка находятся в папке review.",
            "Для восстановления в ОргСтатье импортируйте исходный ZIP целиком.",
            "Перед запуском проверьте код и зависимости. Сведения ниже относятся к последнему запуску каждого скрипта.",
            "Для проверки актуальности импортируйте архив и откройте «Вычисления». Версии пакетов не фиксируются.", "" };
        foreach (var f in data.Files)
        {
            ValidateName(f.Name);
            if (f.Folder.Length > 0) foreach (var part in f.Folder.Split('/')) ValidateName(part);
            var name = f.Folder.Length == 0 ? f.Name : $"{f.Folder}/{f.Name}";
            if (!used.Add(name)) name = $"duplicates/{f.Id}/{f.Name}";
            using var input = ((Blob)tree[f.Key].Target).GetContentStream();
            using var output = zip.CreateEntry("review/" + name).Open();
            input.CopyTo(output);
            notes.Add(name);
            var last = data.Runs.LastOrDefault(r => r.File == f.Id);
            if (last == null) continue;
            notes.Add($"Запуск {last.Created:u} · код {last.Code}");
            notes.Add(RunEvidence.Read(last.EvidenceJson)?.Describe() ?? "Нет сведений о файлах запуска");
            notes.Add("");
        }
        using var writer = new StreamWriter(zip.CreateEntry("README.txt").Open());
        foreach (var line in notes) writer.WriteLine(line);
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.EndsWith('.')
            || string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(' ') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || name.IndexOfAny(['/', '\\', ':', '\0']) >= 0)
            throw new InvalidDataException("Некорректное имя файла в архиве.");
    }

    public static Task<int[]> ImportAsync(string source, string root) => Task.Run(() =>
    {
        using var zip = ZipFile.OpenRead(source);
        var entry = zip.GetEntry(ManifestName) ?? throw new InvalidDataException("Нет описания архива ОргСтатья.");
        if (entry.Length > MaxManifest) throw new InvalidDataException("Описание архива слишком большое.");
        using var manifestStream = entry.Open();
        var manifest = JsonSerializer.Deserialize<Manifest>(manifestStream);
        if (manifest is not { Version: 1 }) throw new InvalidDataException("Неизвестный формат архива.");
        using var db = new ApplicationDbContext();
        using var transaction = db.Database.BeginTransaction();
        var created = new List<string>();
        var projects = new List<int>();
        var staging = Directory.CreateTempSubdirectory("PaperSyncHub-");
        var verified = new Dictionary<int, Payload>();
        var templateTemp = TemplatesPath + "." + Guid.NewGuid().ToString("N");
        var hadTemplates = File.Exists(TemplatesPath);
        var originalTemplates = hadTemplates ? File.ReadAllBytes(TemplatesPath) : null;
        bool replaced = false;
        try
        {
            // Only numbered payloads are read. ZIP entry names never become local paths.
            string Materialize(Payload payload)
            {
                var path = Path.Combine(staging.FullName, payload.Index.ToString());
                if (verified.TryGetValue(payload.Index, out var known))
                {
                    if (known != payload) throw new InvalidDataException();
                    return path;
                }
                var item = zip.GetEntry($"files/{payload.Index}") ?? throw new InvalidDataException("Нет файла в архиве.");
                using var input = item.Open();
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite);
                var buffer = new byte[81920];
                int n;
                while ((n = input.Read(buffer)) > 0)
                {
                    if (file.Position + n > item.Length) throw new InvalidDataException("Неверная длина файла.");
                    file.Write(buffer, 0, n);
                }
                file.Position = 0;
                if (file.Length != item.Length || Convert.ToHexString(SHA256.HashData(file)) != payload.Digest)
                    throw new InvalidDataException("Файл повреждён. Проверьте архив.");
                verified.Add(payload.Index, payload);
                return path;
            }

            foreach (var package in manifest.Projects)
            {
                var folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                created.Add(folder);
                var project = new Project { Name = package.Current.Data.Name, LocalPath = folder,
                    CreatedAt = package.Created, UpdatedAt = package.Updated, GitCommitHash = "" };
                db.Projects.Add(project);
                db.SaveChanges();
                projects.Add(project.Id);
                Restore(db, package, project, Materialize, created);
            }
            if (manifest.Templates.Length > 0)
            {
                var all = Templates().ToList();
                var id = all.Select(t => t.Id).DefaultIfEmpty(8).Max();
                foreach (var t in manifest.Templates)
                {
                    if (t.Format != "Мои" || t.Title == null || t.Body == null) throw new InvalidDataException();
                    if (all.Any(a => a.Title == t.Title && a.Body == t.Body)) continue;
                    t.Id = ++id;
                    all.Add(t);
                }
                Directory.CreateDirectory(".papersynchub");
                File.WriteAllText(templateTemp, JsonSerializer.Serialize(all));
                File.Move(templateTemp, TemplatesPath, true);
                replaced = true;
            }
            transaction.Commit();
            return projects.ToArray();
        }
        catch
        {
            if (replaced)
            {
                if (originalTemplates != null) File.WriteAllBytes(TemplatesPath, originalTemplates);
                else File.Delete(TemplatesPath);
            }
            foreach (var directory in created.Where(Directory.Exists)) Directory.Delete(directory, true);
            throw;
        }
        finally
        {
            staging.Delete(true);
            File.Delete(templateTemp);
        }
    });

    private static void Restore(ApplicationDbContext db, Package package, Project project,
        Func<Payload, string> materialize, List<string> created)
    {
        var current = package.Current.Data;
        var ids = new Dictionary<int, int>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Reserve IDs for deleted files as well, so they cannot collide with future additions.
        var historical = package.History.Where(h => h.Content != null).SelectMany(h => h.Content!.Data.Files);
        var live = current.Files.Select(f => f.Id).ToHashSet();
        foreach (var f in current.Files.Concat(historical).DistinctBy(f => f.Id).OrderBy(f => f.Id))
        {
            ValidateName(f.Name);
            var path = f.Name;
            if (live.Contains(f.Id))
            {
                if (!string.IsNullOrEmpty(f.Folder))
                {
                    var parts = f.Folder.Split('/');
                    foreach (var part in parts) ValidateName(part);
                    path = Path.Combine(Path.Combine(parts), f.Name);
                }
                if (!names.Add(path)) path = Path.Combine($"duplicates-{f.Id}", f.Name);
            }
            var item = new Artifact { ProjectId = project.Id, Title = f.Title, Context = f.Context,
                Type = f.Type, RelativePath = path };
            db.Artifacts.Add(item);
            db.SaveChanges();
            ids.Add(f.Id, item.Id);
            if (!live.Contains(f.Id)) { db.Artifacts.Remove(item); continue; }
            var target = Path.Combine(project.LocalPath, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(materialize(package.Current.Files[f.Id]), target);
        }
        foreach (var t in current.Tasks)
            db.Tasks.Add(new TaskItem { ProjectId = project.Id, Title = t.Title, Description = t.Description,
                Priority = t.Priority, Status = t.Status, CreatedAt = t.Created, UpdatedAt = t.Updated, DueDate = t.Due });
        foreach (var b in current.References)
            db.Bibliography.Add(new BibliographyItem { ProjectId = project.Id, CitationKey = b.Key,
                authors = b.Authors, title = b.Title, Year = b.Year, RawBibtex = b.Bibtex });
        foreach (var r in current.Runs)
            db.ExecutionLogs.Add(new ExecutionLog { ArtifactId = ids[r.File], CreatedAt = r.Created,
                DurationMs = r.Duration, ExitCode = r.Code, Output = r.Output, EvidenceJson = r.EvidenceJson });
        foreach (var l in current.Links)
            db.ArtifactDependencies.Add(new ArtifactDependency { SourceArtifactId = ids[l.Source],
                TargetArtifactId = ids[l.Target], RelationType = l.Relation, IsDeprecated = l.Deprecated });

        var repoPath = GitService.RepositoryPath(project.Id);
        bool hasSnapshots = package.History.Any(h => h.Content != null);
        if (hasSnapshots)
        {
            if (Directory.Exists(repoPath)) throw new IOException("Папка истории уже занята.");
            created.Add(repoPath);
            Repository.Init(repoPath, true);
        }
        using var repo = hasSnapshots ? new Repository(repoPath) : null;
        Commit? parent = null;
        foreach (var version in package.History)
        {
            var hash = Guid.NewGuid().ToString("N")[..8];
            if (version.Content is { } state)
            {
                var tree = new TreeDefinition();
                foreach (var f in state.Data.Files)
                {
                    ValidateName(f.Name);
                    using var input = File.OpenRead(materialize(state.Files[f.Id]));
                    tree.Add($"{ids[f.Id]}-{f.Name}", repo!.ObjectDatabase.CreateBlob(input), Mode.NonExecutableFile);
                }
                using var metadata = new MemoryStream(state.Data.Remap(ids).Encode());
                tree.Add(ProjectState.Metadata, repo!.ObjectDatabase.CreateBlob(metadata), Mode.NonExecutableFile);
                var author = new Signature(version.Author, $"project-{project.Id}@papersynchub.local",
                    DateTime.SpecifyKind(version.Created, DateTimeKind.Utc));
                parent = repo.ObjectDatabase.CreateCommit(author, author, version.Message,
                    repo.ObjectDatabase.CreateTree(tree), parent == null ? [] : [parent], false);
                project.GitCommitHash = hash = parent.Sha;
            }
            db.GitCommits.Add(new GitCommit { ProjectId = project.Id, CommitHash = hash,
                AuthorName = version.Author, Message = version.Message, CreatedAt = version.Created });
        }
        if (parent != null) repo!.Refs.Add(repo.Head.CanonicalName, parent.Id, true);
        db.SaveChanges();
    }
}
