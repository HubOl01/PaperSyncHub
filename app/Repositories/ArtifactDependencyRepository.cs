using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using app.Models;
using app.Services;
using Microsoft.EntityFrameworkCore;

namespace app.Repositories;

public class ArtifactDependencyRepository
    : RepositoryBase<ArtifactDependency>
{
    public ArtifactDependencyRepository(
        ApplicationDbContext context)
        : base(context)
    {
    }

    public Task<bool> HasLinksAsync(int artifactId) =>
        Context.ArtifactDependencies.AnyAsync(link =>
            link.SourceArtifactId == artifactId || link.TargetArtifactId == artifactId);

    public Task<bool> HasOutdatedLinksAsync(int projectId) =>
        Context.ArtifactDependencies.AnyAsync(link =>
            link.SourceArtifact!.ProjectId == projectId && link.IsDeprecated);

    public async Task<List<ArtifactDependency>>
        GetDependenciesAsync(int artifactId)
    {
        return await Context.ArtifactDependencies
            .Where(x => x.SourceArtifactId == artifactId)
            .ToListAsync();
    }
}