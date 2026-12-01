namespace CodebaseReviewTool.Application.Common.Models;

/// <summary>
/// A configured repository after its remote has been read and matched to its host at startup (see
/// <see cref="Repositories.IRepositoryHostRegistry"/>). The host is told which of its repositories this is by
/// <paramref name="RemoteUrl"/>.
/// </summary>
/// <param name="DisplayName">Name shown in the UI (from configuration).</param>
/// <param name="Key">
/// The stable id from configuration: what the database stores it under, what its worktrees are filed under and what
/// the API takes.
/// </param>
/// <param name="LocalPath">Expanded path of the local clone.</param>
/// <param name="RemoteName">The git remote that was read.</param>
/// <param name="RemoteUrl">URL of <paramref name="RemoteName"/>, with any embedded password removed.</param>
public sealed record ResolvedRepository(
    string DisplayName,
    string Key,
    string LocalPath,
    string RemoteName,
    string RemoteUrl);
