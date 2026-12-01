using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CodebaseReviewTool.Persistence;

/// <summary>
/// SQLite storage for the tool. Application reaches it as <see cref="IReviewDbContext"/>, created per operation by
/// <see cref="IReviewDbContextFactory"/>; the table mappings are the <c>Configurations</c> classes.
/// </summary>
public class ReviewDbContext(DbContextOptions<ReviewDbContext> options) : DbContext(options), IReviewDbContext
{
    // TODO (Step 3): these sets are only for the pages and background services that still query the database
    // directly. Once they call use cases, remove them and register the entities in OnModelCreating instead.
    public DbSet<FlowStep> FlowSteps => this.Set<FlowStep>();

    public DbSet<PullRequest> PullRequests => this.Set<PullRequest>();

    public DbSet<Review> Reviews => this.Set<Review>();

    public DbSet<ReviewStepRun> ReviewStepRuns => this.Set<ReviewStepRun>();

    public DbSet<Issue> Issues => this.Set<Issue>();

    void IReviewDbContext.Add<TEntity>(TEntity entity)
        => this.Add(entity);

    IQueryable<TEntity> IReviewDbContext.GetEntities<TEntity>()
        => this.Set<TEntity>();

    void IReviewDbContext.Remove<TEntity>(TEntity entity)
        => this.Remove(entity);

    async Task IReviewDbContext.SaveChangesAsync(CancellationToken cancellationToken)
    {
        // One save is one transaction, so either every change is written or none is.
        _ = await this.SaveChangesAsync(cancellationToken);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enums use EF's default integer storage. Every DateTime is UTC and comes back with Kind = Utc.
        _ = configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        _ = configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        _ = modelBuilder.ApplyConfigurationsFromAssembly(typeof(ReviewDbContext).Assembly);
    }

    // Commands are run from the repository root. The design-time factory points them at a scratch database under
    // %TEMP%; set REVIEWTOOL_DB_PATH to point them at another one (the -DEV database, say).
    //
    // Create Migration Command
    // dotnet ef migrations add NAME --project src/CodebaseReviewTool.Persistence --startup-project src/CodebaseReviewTool.Persistence --output-dir Migrations
    //
    // Apply Migration Command (Not usually needed: Host applies pending migrations at startup, in StartupInitializer)
    // dotnet ef database update --project src/CodebaseReviewTool.Persistence --startup-project src/CodebaseReviewTool.Persistence
    //
    // Revert Applied Migration Command (Will revert to having NAME as the latest applied migration)
    // dotnet ef database update NAME --project src/CodebaseReviewTool.Persistence --startup-project src/CodebaseReviewTool.Persistence
    //
    // Remove Previous Migrations Command (Can only do after reverting the applied migrations, or if it hasn't been applied yet)
    // dotnet ef migrations remove --project src/CodebaseReviewTool.Persistence --startup-project src/CodebaseReviewTool.Persistence

    internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        value => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
