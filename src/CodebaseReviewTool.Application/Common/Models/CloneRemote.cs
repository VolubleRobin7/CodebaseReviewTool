namespace CodebaseReviewTool.Application.Common.Models;

/// <summary>One remote of a clone, as source control lists it.</summary>
/// <param name="RemoteName">The remote's name, such as <c>origin</c>.</param>
/// <param name="RemoteUrl">The remote's URL, with any embedded password removed.</param>
public sealed record CloneRemote(string RemoteName, string RemoteUrl);
