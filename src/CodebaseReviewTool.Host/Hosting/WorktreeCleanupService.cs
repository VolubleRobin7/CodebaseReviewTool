using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Application.Repositories;
using CodebaseReviewTool.Application.Reviews;
using CodebaseReviewTool.Git;
using CodebaseReviewTool.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseReviewTool.Host.Hosting;

/// <summary>
/// Removes the worktrees of finished (completed or failed) reviews: <c>Git:AutoCleanupAfterPullRequestClosedDays</c>
/// days after their pull request was completed or abandoned, or otherwise <c>Git:AutoCleanupAfterDays</c> days after
/// the review finished, whichever comes first. Runs shortly after startup, then every six hours. A review still queued
/// or running is never touched. A worktree that cannot be removed is logged and tried again on the next run (or
/// removed from the Worktrees section of the Configuration page).
/// </summary>
public sealed class WorktreeCleanupService(
    IDbContextFactory<ReviewDbContext> dbContextFactory,
    IRepositoryRegistry registry,
    ISourceControl sourceControl,
    ReviewEvents events,
    IOptions<GitOptions> options,
    ILogger<WorktreeCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan _startupDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _interval = TimeSpan.FromHours(6);

    private readonly IDbContextFactory<ReviewDbContext> _dbContextFactory = dbContextFactory;
    private readonly IRepositoryRegistry _registry = registry;
    private readonly ISourceControl _sourceControl = sourceControl;
    private readonly ReviewEvents _events = events;
    private readonly GitOptions _options = options.Value;
    private readonly ILogger<WorktreeCleanupService> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (EF.IsDesignTime)
        {
            return;
        }

        try
        {
            await Task.Delay(_startupDelay, stoppingToken);
            while (true)
            {
                await CleanUpAsync(stoppingToken);
                await Task.Delay(_interval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping.
        }
    }

    private async Task CleanUpAsync(CancellationToken cancellationToken)
    {
        try
        {
            var now = DateTime.UtcNow;
            var finishedCutoff = now.AddDays(-_options.AutoCleanupAfterDays);
            var closedCutoff = now.AddDays(-_options.AutoCleanupAfterPullRequestClosedDays);

            // The cache keeps no close time: the poller stops refreshing LastSeenAt once a pull request leaves the
            // active list, so LastSeenAt is when it was last known to be open.
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            var expired = await db.Reviews
                .Where(r => r.WorktreePath != "" && r.WorktreeRemovedAt == null && r.CompletedAt != null)
                .Where(r => r.CompletedAt < finishedCutoff
                    || (r.CompletedAt < closedCutoff
                        && r.PullRequest != null
                        && !r.PullRequest.IsOpen
                        && r.PullRequest.LastSeenAt < closedCutoff))
                .OrderBy(r => r.Id)
                .ToListAsync(cancellationToken);

            foreach (var review in expired)
            {
                var repository = _registry.Find(review.RepositoryKey);
                if (repository is null)
                {
                    _logger.LogWarning(
                        "Not removing the worktree of review {ReviewId}: repository {RepositoryKey} is no longer configured",
                        review.Id, review.RepositoryKey);
                    continue;
                }

                var result = await _sourceControl.RemoveWorktreeAsync(repository.LocalPath, review.WorktreePath, cancellationToken);
                if (!result.Succeeded)
                {
                    _logger.LogWarning("Could not remove the worktree of review {ReviewId} at {Path}: {Error}", review.Id, review.WorktreePath, result.Error);
                    continue;
                }

                review.WorktreeRemovedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                _logger.LogInformation("Removed the worktree of review {ReviewId} at {Path}: {Detail}", review.Id, review.WorktreePath, result.Value);
                _events.PublishReviewChanged(new ReviewChangedEventArgs(review.Id, review.PullRequestId, review.RepositoryKey));
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Worktree cleanup failed; it runs again in {Interval}", _interval);
        }
    }
}
