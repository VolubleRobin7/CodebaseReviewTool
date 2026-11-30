using System.Diagnostics.CodeAnalysis;
using CodebaseReviewTool.Application.Common.Models;

namespace CodebaseReviewTool.Application.Common.Interfaces;

/// <summary>
/// One service that hosts repositories (Azure DevOps today). Every implementation is registered against this interface
/// and collected by <see cref="Repositories.IRepositoryHostRegistry"/>. A host serves every repository on it, so each
/// per-repository call names the repository by its git remote URL. Calls never throw for HTTP, network or
/// authentication failures; those come back as a failed <see cref="ServiceResult{T}"/>.
/// </summary>
public interface IRepositoryHost
{
    /// <summary>The host's name as the UI shows it, e.g. "Azure DevOps".</summary>
    string DisplayName { get; }

    /// <summary>
    /// True when the host lacks what it needs to connect (credentials, say). A misconfigured host is left alone rather
    /// than reported as failing; polling skips it.
    /// </summary>
    bool IsMisconfigured { get; }

    /// <summary>
    /// Checks the host is reachable and the credentials are accepted. Returns what it found (the signed-in user, say)
    /// on success and why it is not usable on failure.
    /// </summary>
    Task<ServiceResult<string>> HealthCheckAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Whether <paramref name="remoteUrl"/> is a repository on this host, from the URL alone (no network call). When it
    /// is not, <paramref name="reason"/> says why, for the startup error.
    /// </summary>
    bool TryRecogniseRepository(string remoteUrl, [NotNullWhen(false)] out string? reason);

    /// <summary>
    /// The pull request id when <paramref name="pullRequestUrl"/> is a pull request in the repository at
    /// <paramref name="remoteUrl"/>; false when it is not. Needs no network call.
    /// </summary>
    bool TryGetPullRequestId(string remoteUrl, string pullRequestUrl, out int pullRequestId);

    /// <summary>Lists every open pull request in the repository at <paramref name="remoteUrl"/>.</summary>
    Task<ServiceResult<IReadOnlyList<RemotePullRequest>>> ListOpenPullRequestsAsync(string remoteUrl, CancellationToken cancellationToken);

    /// <summary>
    /// Reads one pull request by id, whatever its state. One that does not exist comes back with
    /// <see cref="ServiceResult{T}.IsNotFound"/> set.
    /// </summary>
    Task<ServiceResult<RemotePullRequest>> GetPullRequestAsync(string remoteUrl, int pullRequestId, CancellationToken cancellationToken);

    /// <summary>Lists the comment threads on a pull request, with their comments.</summary>
    Task<ServiceResult<IReadOnlyList<CommentThread>>> ListCommentThreadsAsync(string remoteUrl, int pullRequestId, CancellationToken cancellationToken);

    /// <summary>
    /// Creates a comment thread on a pull request, anchored to the thread's file and line when it has them. When the
    /// host refuses the anchor, the thread is posted on the pull request as a whole instead.
    /// </summary>
    Task<ServiceResult<PostedCommentThreadResult>> CreateCommentThreadAsync(
        string remoteUrl,
        int pullRequestId,
        NewCommentThread thread,
        CancellationToken cancellationToken);
}
