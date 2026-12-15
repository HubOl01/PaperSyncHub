using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using app.Models;
using app.Services;
using Microsoft.EntityFrameworkCore;
using Task = System.Threading.Tasks.Task;

namespace app.Repositories;

public class GitCommitRepository
{
    private readonly ApplicationDbContext _context;

    public GitCommitRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<List<GitCommit>> GetAllAsync()
    {
        return await _context.GitCommits.ToListAsync();
    }

    public Task<List<GitCommit>> GetByProjectIdAsync(int projectId) =>
        _context.GitCommits.Where(c => c.ProjectId == projectId)
            .OrderByDescending(c => c.CreatedAt).ToListAsync();

    public async Task<GitCommit?> GetByHashAsync(string hash)
    {
        return await _context.GitCommits
            .FirstOrDefaultAsync(x => x.CommitHash == hash);
    }

    public async Task AddAsync(GitCommit commit)
    {
        var project = await _context.Projects.FindAsync(commit.ProjectId)
            ?? throw new System.InvalidOperationException("Проект не найден.");
        var previous = project.GitCommitHash;
        project.GitCommitHash = commit.CommitHash;
        try
        {
            await _context.GitCommits.AddAsync(commit);
            await _context.SaveChangesAsync();
        }
        catch
        {
            _context.Entry(commit).State = EntityState.Detached;
            project.GitCommitHash = previous;
            throw;
        }
    }
}