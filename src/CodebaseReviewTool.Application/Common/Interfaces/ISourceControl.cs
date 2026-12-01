using System.Diagnostics.CodeAnalysis;
using CodebaseReviewTool.Application.Common.Models;

namespace CodebaseReviewTool.Application.Common.Interfaces;

/// <summary>
/// The configured local clones, checks that the source control tool and each clone are usable, and the worktree each
/// review runs in. Worktrees are detached at the pull request's source commit, so a branch checked out elsewhere never
/// blocks one.
/// </summary>
public interface ISourceControl
{
    /// <summary>The clones in configuration, in configured order.</summary>
    /// <remarks>
    /// TODO (options rework): this should not stay on source control. Application should read the Repositories section
    /// itself and pass each clone's details to the calls below, like every other call here.
    /// </remarks>
    IReadOnlyList<ConfiguredClone> ConfiguredClones { get; }

    /// <summary>
    /// Checks that the source control tool can be run. Returns what it found (its version, say) on success and why it
    /// is not usable on failure.
    /// </summary>
    Task<ServiceResult<string>> HealthCheckAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Checks that the clone at <paramref name="localPath"/> is still a working copy the tool can use. Returns what it
    /// found on success and why it is not usable on failure.
    /// </summary>
    /// <param name="localPath">The clone's folder; the check runs there.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    Task<ServiceResult<string>> RepositoryHealthCheckAsync(string localPath, CancellationToken cancellationToken);

    /// <summary>
    /// Lists every remote of the clone at <paramref name="localPath"/> with its URL, in the order the tool reports them;
    /// empty when it has none. Which one a repository is reviewed through is the caller's choice. Fails when the folder
    /// is not a working copy the tool can read.
    /// </summary>
    /// <param name="localPath">The clone's folder; the tool runs there.</param>
    /// <param name="cancellationToken">Stops the tool.</param>
    Task<ServiceResult<IReadOnlyList<CloneRemote>>> ListRemotesAsync(string localPath, CancellationToken cancellationToken);

    /// <summary>
    /// Finds a worktree whose path was never recorded, such as one added just before the app stopped or the review was
    /// cancelled. True, with its path, when the worktree <see cref="CreateWorktreeAsync"/> would have made for
    /// <paramref name="repositoryKey"/> and <paramref name="worktreeName"/> exists.
    /// </summary>
    bool TryGetWorktreePath(string repositoryKey, string worktreeName, [NotNullWhen(true)] out string? worktreePath);

    /// <summary>Whether the worktree at <paramref name="worktreePath"/> still exists (it may have been deleted by hand).</summary>
    bool WorktreeExists(string worktreePath);

    /// <summary>
    /// Fetches when configured to, adds a detached worktree at <paramref name="sourceCommit"/> and works out the merge
    /// base with the remote-tracking <paramref name="targetBranch"/>. When any of that fails the result says why, and a
    /// worktree added before the failure is removed again. Cancellation still throws.
    /// </summary>
    /// <param name="repositoryKey">The repository's key; its worktrees are filed in a folder of that name.</param>
    /// <param name="localPath">The clone's folder; git runs there.</param>
    /// <param name="remoteName">The remote to fetch, whose copy of the target branch the merge base is taken from.</param>
    /// <param name="worktreeName">
    /// The worktree's folder name, unique within the repository; a single folder name, not a path.
    /// </param>
    /// <param name="sourceCommit">The commit the worktree is checked out at.</param>
    /// <param name="targetBranch">The branch the pull request merges into, with or without <c>refs/heads/</c>.</param>
    /// <param name="cancellationToken">Stops git; a worktree already added is removed.</param>
    Task<ServiceResult<WorktreeInfo>> CreateWorktreeAsync(
        string repositoryKey,
        string localPath,
        string remoteName,
        string worktreeName,
        string sourceCommit,
        string targetBranch,
        CancellationToken cancellationToken);

    /// <summary>
    /// Removes a review's worktree. A path that is already gone counts as removed. Returns what was done on success
    /// and why it could not be removed on failure.
    /// </summary>
    /// <param name="localPath">The clone the worktree belongs to; git runs there.</param>
    /// <param name="worktreePath">The worktree's folder.</param>
    /// <param name="cancellationToken">Stops git.</param>
    Task<ServiceResult<string>> RemoveWorktreeAsync(string localPath, string worktreePath, CancellationToken cancellationToken);
}
