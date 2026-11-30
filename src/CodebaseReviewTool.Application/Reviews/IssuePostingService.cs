using System.Globalization;
using System.Text;
using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Application.Common.Models;
using CodebaseReviewTool.Application.Reporting;
using CodebaseReviewTool.Application.Repositories;
using CodebaseReviewTool.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace CodebaseReviewTool.Application.Reviews;

/// <summary>Outcome of <see cref="IssuePostingService.PostAsync"/>.</summary>
/// <param name="Requested">Issues asked for that had not been posted already.</param>
/// <param name="Posted">Issues posted by this call.</param>
/// <param name="Error">Why posting stopped early; null when every requested issue was posted.</param>
public sealed record IssuePostResult(int Requested, int Posted, string? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// Posts a review's issues to its pull request, one active comment thread per issue, anchored to the issue's file and
/// line where it has them. Each posted issue records its thread, so it is never posted twice.
/// </summary>
public sealed class IssuePostingService(
    IReviewDbContextFactory dbContextFactory,
    IRepositoryRegistry registry,
    IRepositoryHostRegistry hostRegistry,
    ReviewEvents events,
    ILogger<IssuePostingService> logger) : IDisposable
{
    private readonly IReviewDbContextFactory _dbContextFactory = dbContextFactory;
    private readonly IRepositoryRegistry _registry = registry;
    private readonly IRepositoryHostRegistry _hostRegistry = hostRegistry;
    private readonly ReviewEvents _events = events;
    private readonly ILogger<IssuePostingService> _logger = logger;

    // Serialises posting, so a double click or a second browser tab cannot post the same issue twice.
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Posts the issues of review <paramref name="reviewId"/> named by <paramref name="issueIds"/>, in report order,
    /// skipping any already posted. Stops at the first failure, since what fails one (credentials, permissions, the
    /// network) fails the rest; the issues posted before it stay recorded. Raises
    /// <see cref="ReviewEvents.ReviewChanged"/> when anything was posted. Throws <see cref="InvalidOperationException"/>
    /// when the review does not exist or its repository is no longer configured.
    /// </summary>
    public async Task<IssuePostResult> PostAsync(int reviewId, IReadOnlyCollection<int> issueIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(issueIds);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = _dbContextFactory.CreateDbContext();

            var review = db.GetEntities<Review>().FirstOrDefault(r => r.Id == reviewId)
                ?? throw new InvalidOperationException($"Review {reviewId} no longer exists.");

            var repository = _registry.Find(review.RepositoryKey)
                ?? throw new InvalidOperationException(
                    $"The repository '{review.RepositoryKey}' is no longer configured, so its pull request cannot be found.");

            var ids = issueIds.ToHashSet();
            var issues = db.GetEntities<Issue>()
                .Where(i => i.ReviewId == reviewId && ids.Contains(i.Id) && i.PostedAt == null)
                .ToList();

            // The same order as the report, so the threads read in that order on the pull request.
            issues = [.. issues
                .OrderBy(i => i.Severity)
                .ThenBy(i => i.File, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Line ?? 0)
                .ThenBy(i => i.Id)];

            if (issues.Count == 0)
            {
                return new IssuePostResult(0, 0, null);
            }

            if (!_hostRegistry.TryGetHost(repository.Key, out var host))
            {
                throw new InvalidOperationException($"The repository '{repository.Key}' was not matched to a repository host at startup.");
            }

            var posted = 0;
            string? error = null;
            foreach (var issue in issues)
            {
                var thread = new NewCommentThread(CommentText(issue, review.SourceCommit), issue.File, issue.Line);
                var result = await host.CreateCommentThreadAsync(repository.RemoteUrl, review.PullRequestId, thread, cancellationToken);
                if (!result.Succeeded)
                {
                    error = result.Error;
                    _logger.LogWarning("Posting issue {IssueId} of review {ReviewId} to pull request {PullRequestId} failed: {Error}",
                        issue.Id, reviewId, review.PullRequestId, result.Error);
                    break;
                }

                // Saved one at a time, so an issue that reached the host is recorded even if a later one fails.
                issue.PostedAt = DateTime.UtcNow;
                // TODO (database review): PostedThreadId is still an int column, while hosts give string ids (GitLab's are
                // hex) and the thread's web URL, which has nowhere to go yet. A numeric id (Azure DevOps) is kept; any
                // other is left out rather than mangled.
                issue.PostedThreadId = int.TryParse(result.Value!.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var threadId)
                    ? threadId
                    : null;
                await db.SaveChangesAsync(CancellationToken.None);
                posted++;
            }

            _logger.LogInformation("Posted {Posted} of {Requested} issues of review {ReviewId} to pull request {PullRequestId}",
                posted, issues.Count, reviewId, review.PullRequestId);

            if (posted > 0)
            {
                _events.PublishReviewChanged(new ReviewChangedEventArgs(review.Id, review.PullRequestId, review.RepositoryKey));
            }

            return new IssuePostResult(issues.Count, posted, error);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// The comment an issue is posted as, in markdown: severity and category, the title, the description, the suggested
    /// fix and the location, then a line saying where it came from.
    /// </summary>
    internal static string CommentText(Issue issue, string reviewedCommit)
    {
        ArgumentNullException.ThrowIfNull(issue);

        var text = new StringBuilder();

        var heading = string.IsNullOrWhiteSpace(issue.Category)
            ? $"**{issue.Severity}**"
            : $"**{issue.Severity}** · {issue.Category.Trim()}";
        text.Append(heading).Append("\n\n");

        if (!string.IsNullOrWhiteSpace(issue.Title))
        {
            text.Append("**").Append(issue.Title.Trim()).Append("**\n\n");
        }

        if (!string.IsNullOrWhiteSpace(issue.Description))
        {
            text.Append(issue.Description.Trim()).Append("\n\n");
        }

        if (!string.IsNullOrWhiteSpace(issue.Suggestion))
        {
            text.Append("**Suggested fix:** ").Append(issue.Suggestion.Trim()).Append("\n\n");
        }

        if (!string.IsNullOrWhiteSpace(issue.File))
        {
            text.Append('`').Append(ReportFormat.Location(issue).Replace("`", "'", StringComparison.Ordinal)).Append("`\n\n");
        }

        var commit = string.IsNullOrEmpty(reviewedCommit) ? string.Empty : $" of commit {ReportFormat.ShortCommit(reviewedCommit)}";
        text.Append("_Raised by Codebase Review Tool from its review").Append(commit).Append("._");

        return text.ToString().ReplaceLineEndings("\n");
    }
}
