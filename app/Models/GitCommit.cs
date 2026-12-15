using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace app.Models;

[Table("git_commits")]
public class GitCommit
{
    [Key]
    public string CommitHash { get; set; } = "";
    [NotMapped] public bool HasSnapshot => CommitHash.Length == 40;
    [NotMapped] public string Label => $"{CommitHash[..Math.Min(8, CommitHash.Length)]} · {Message}";
    public int ProjectId { get; set; }

    public string Message { get; set; } = "";
    public string AuthorName { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    
    public Project? Project { get; set; }
}