using System.Text.RegularExpressions;

namespace CodebaseReviewTool.Application.Configuration;

/// <summary>
/// What the review services need to run.
/// Built by the caller, which checks it with <see cref="Validate"/> first; <c>AddApplication</c> checks it again
/// and throws an <see cref="ArgumentException"/> when it is not valid.
/// </summary>
public sealed partial class ApplicationOptions
{
    /// <summary>The most reviews that run at once; the rest wait in the queue.</summary>
    public required int MaxConcurrentReviews { get; init; }

    /// <summary>How long a flow step may run before its agent is stopped, when the step sets no timeout of its own.</summary>
    public required TimeSpan DefaultStepTimeout { get; init; }

    /// <summary>The repositories reviews are run on, in the order they are listed.</summary>
    public required IReadOnlyList<RepositoryOptions> Repositories { get; init; }

    /// <summary>
    /// Checks that the values make sense together. False when they do not, with each of <paramref name="failures"/>
    /// naming the property it is about; true, with none, when they do.
    /// </summary>
    public bool Validate(out IReadOnlyList<string> failures)
    {
        var found = new List<string>();

        if (MaxConcurrentReviews is < 1 or > 8)
        {
            found.Add("MaxConcurrentReviews must be between 1 and 8.");
        }

        if (DefaultStepTimeout < TimeSpan.FromMinutes(1) || DefaultStepTimeout > TimeSpan.FromHours(24))
        {
            found.Add("DefaultStepTimeout must be between 1 minute and 24 hours.");
        }

        if (Repositories.Count == 0)
        {
            found.Add("Repositories must list at least one repository.");
        }

        for (var i = 0; i < Repositories.Count; i++)
        {
            var repository = Repositories[i];
            var entry = $"Repositories[{i}]";

            if (!KeyPattern().IsMatch(repository.Key))
            {
                found.Add($"{entry}.Key must be lowercase letters and digits, with single hyphens between them (such as 'my-repo'), not '{repository.Key}'.");
            }

            if (string.IsNullOrWhiteSpace(repository.DisplayName))
            {
                found.Add($"{entry}.DisplayName must be set.");
            }

            if (!Path.IsPathFullyQualified(repository.LocalPath))
            {
                found.Add($"{entry}.LocalPath must be a full path: '{repository.LocalPath}'.");
            }
            else if (!Directory.Exists(repository.LocalPath))
            {
                found.Add($"{entry}.LocalPath: folder not found: '{repository.LocalPath}'.");
            }
        }

        foreach (var repeated in Repositories
            .Select((repository, index) => (repository.Key, Entry: $"Repositories[{index}]"))
            .Where(e => !string.IsNullOrWhiteSpace(e.Key))
            .GroupBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1))
        {
            found.Add($"{string.Join(", ", repeated.Select(e => e.Entry))} all have the Key '{repeated.Key}'; keys must be unique.");
        }

        failures = found;
        return found.Count == 0;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex KeyPattern();
}

/// <summary>One repository reviews are run on: a local clone, before anything has been read from it.</summary>
/// <param name="Key">
/// The repository's stable id: cached pull requests and reviews are stored under it, its worktrees are filed under it
/// and the API takes it. Lowercase letters and digits with single hyphens between them, unique across the repositories.
/// Changing it later leaves the existing reviews and worktrees under the old key.
/// </param>
/// <param name="DisplayName">Name shown in the UI.</param>
/// <param name="LocalPath">Full path of an existing local clone.</param>
public sealed record RepositoryOptions(string Key, string DisplayName, string LocalPath)
{
    /// <summary>How error messages refer to the repository, such as <c>Repository 'my-repo' ('My Repo')</c>.</summary>
    public string Description => $"Repository '{Key}' ('{DisplayName}')";
}
