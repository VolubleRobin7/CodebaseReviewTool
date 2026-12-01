namespace CodebaseReviewTool.Application.Common.Models;

/// <summary>One configured local clone, as configuration describes it, before anything has been read from it.</summary>
/// <param name="Key">
/// The repository's stable id from configuration, unique across the clones; see <see cref="ResolvedRepository.Key"/>.
/// Error messages name the clone by it.
/// </param>
/// <param name="DisplayName">Name shown in the UI.</param>
/// <param name="LocalPath">Expanded path of the local clone.</param>
public sealed record ConfiguredClone(
    string Key,
    string DisplayName,
    string LocalPath)
{
    /// <summary>How error messages refer to the clone, such as <c>Repository 'my-repo' ('My Repo')</c>.</summary>
    public string Description => $"Repository '{Key}' ('{DisplayName}')";
}

/// <summary>One remote of a clone, as source control lists it.</summary>
/// <param name="RemoteName">The remote's name, such as <c>origin</c>.</param>
/// <param name="RemoteUrl">The remote's URL, with any embedded password removed.</param>
public sealed record CloneRemote(string RemoteName, string RemoteUrl);
