using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using app.Models;
using LibGit2Sharp;
using Microsoft.EntityFrameworkCore;

namespace app.Services;

// Portable records deliberately exclude local paths, navigation properties and database keys.
internal record FileState(int Id, string Name, string Title, ArtifactType Type, string Context)
{
    public string Folder { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Key => $"{Id}-{Name}";
}
internal record Job(string Title, string Description, Models.TaskStatus Status, TaskPriority Priority,
    DateTime? Due, DateTime Created, DateTime? Updated);
internal record ReferenceData(string? Key, string? Authors, string? Title, int? Year, string? Bibtex);
internal record LinkData(int Source, int Target, string? Relation, bool Deprecated);
internal record RunData(int File, DateTime Created, int Duration, int Code, string Output, string? EvidenceJson = null);

internal record ProjectState(string Name, FileState[] Files, Job[] Tasks, ReferenceData[] References,
    LinkData[] Links, RunData[] Runs)
{
    internal const string Metadata = ".project.json";
    public byte[] Encode() => JsonSerializer.SerializeToUtf8Bytes(this);

    public static ProjectState Capture(ApplicationDbContext db, Project project, Artifact[] files)
    {
        int id = project.Id;
        string Folder(Artifact item)
        {
            if (string.IsNullOrEmpty(project.LocalPath)) return "";
            var path = Path.Combine(project.LocalPath, item.RelativePath);
            var relative = Path.GetRelativePath(project.LocalPath, Path.GetDirectoryName(path)!);
            if (Path.IsPathRooted(relative) || relative is "." or ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar))
                return "";
            return relative.Replace(Path.DirectorySeparatorChar, '/');
        }
        return new(project.Name, files.OrderBy(f => f.Id).Select(f =>
                new FileState(f.Id, Path.GetFileName(f.RelativePath), f.Title, f.Type, f.Context) { Folder = Folder(f) }).ToArray(),
            db.Tasks.Where(t => t.ProjectId == id).OrderBy(t => t.Id)
                .Select(t => new Job(t.Title, t.Description, t.Status, t.Priority, t.DueDate, t.CreatedAt, t.UpdatedAt)).ToArray(),
            db.Bibliography.Where(b => b.ProjectId == id).OrderBy(b => b.Id)
                .Select(b => new ReferenceData(b.CitationKey, b.authors, b.title, b.Year, b.RawBibtex)).ToArray(),
            db.ArtifactDependencies.Where(l => l.SourceArtifact!.ProjectId == id && l.TargetArtifact!.ProjectId == id)
                .OrderBy(l => l.Id).Select(l => new LinkData(l.SourceArtifactId, l.TargetArtifactId, l.RelationType, l.IsDeprecated)).ToArray(),
            db.ExecutionLogs.Where(r => r.Artifact!.ProjectId == id).OrderBy(r => r.Id)
                .Select(r => new RunData(r.ArtifactId, r.CreatedAt, r.DurationMs, r.ExitCode, r.Output, r.EvidenceJson)).ToArray());
    }

    public static ProjectState Read(Tree tree, string name)
    {
        if (tree[Metadata]?.Target is Blob metadata)
        {
            using var input = metadata.GetContentStream();
            return JsonSerializer.Deserialize<ProjectState>(input) ?? throw new InvalidDataException();
        }
        // Older Git snapshots only contain file blobs. Never substitute newer tasks or logs.
        return new(name, tree.Select(entry =>
        {
            var parts = entry.Name.Split('-', 2);
            var type = Path.GetExtension(parts[1]).ToLowerInvariant() switch
            {
                ".py" => ArtifactType.Code,
                ".md" or ".markdown" or ".tex" => ArtifactType.Article,
                ".txt" => ArtifactType.Note,
                _ => ArtifactType.Dataset
            };
            return new FileState(int.Parse(parts[0]), parts[1], parts[1], type, "");
        }).OrderBy(f => f.Id).ToArray(), [], [], [], []);
    }

    public ProjectState Remap(Dictionary<int, int> ids) => this with
    {
        Files = Files.Select(f => f with { Id = ids[f.Id] }).OrderBy(f => f.Id).ToArray(),
        Links = Links.Select(l => l with { Source = ids[l.Source], Target = ids[l.Target] }).ToArray(),
        Runs = Runs.Select(r => r with { File = ids[r.File] }).ToArray()
    };
}
