namespace CodebaseReviewTool.Application.Common.Models;

/// <summary>A pull request as a repository host reports it, in the host-neutral shape the cache stores.</summary>
/// <param name="Id">The host's pull request id.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description; null when there is none.</param>
/// <param name="AuthorName">Who created it; null when the host does not say.</param>
/// <param name="SourceBranch">The source branch, without <c>refs/heads/</c>.</param>
/// <param name="TargetBranch">The target branch, without <c>refs/heads/</c>.</param>
/// <param name="SourceCommit">The head commit of the source branch.</param>
/// <param name="Status">
/// The host's own word for the pull request's state, such as <c>active</c>, <c>completed</c> or <c>abandoned</c>, for
/// display only; null when the host does not give one. Decisions use <paramref name="IsActive"/>.
/// </param>
/// <param name="IsActive">True while the pull request is open (not completed or abandoned).</param>
/// <param name="IsDraft">True while it is a draft, not yet ready for review.</param>
/// <param name="HasConflicts">
/// True when the host says the pull request cannot merge cleanly into its target; false when it merges cleanly or the
/// host does not know yet.
/// </param>
/// <param name="CreatedAt">When it was created (UTC).</param>
/// <param name="WebUrl">The page a person opens to see it.</param>
public sealed record RemotePullRequest(
    int Id,
    string Title,
    string? Description,
    string? AuthorName,
    string SourceBranch,
    string TargetBranch,
    string SourceCommit,
    string? Status,
    bool IsActive,
    bool IsDraft,
    bool HasConflicts,
    DateTime CreatedAt,
    string WebUrl);
