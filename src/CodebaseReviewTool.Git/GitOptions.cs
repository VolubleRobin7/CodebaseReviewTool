namespace CodebaseReviewTool.Git;

/// <summary>
/// What git needs to run.
/// Built by the caller, which checks it with <see cref="Validate"/> first; <c>AddGit</c> checks it again
/// and throws an <see cref="ArgumentException"/> when it is not valid.
/// </summary>
public sealed class GitOptions
{
    /// <summary>The git executable: a full path, or a bare name such as <c>git</c> that is found through PATH.</summary>
    public required string ExecutablePath { get; init; }

    /// <summary>
    /// Full path of the folder review worktrees are created under, as <c>&lt;repositoryKey&gt;/&lt;worktreeName&gt;</c>.
    /// The folder is created when the first worktree is.
    /// </summary>
    public required string WorktreeRoot { get; init; }

    /// <summary>Whether a review fetches its remote before adding the worktree.</summary>
    public required bool FetchBeforeReview { get; init; }

    /// <summary>How long each git command a review runs (fetch, worktree add and remove, merge-base) may take.</summary>
    public required TimeSpan CommandTimeout { get; init; }

    /// <summary>
    /// Checks that the values make sense together. False when they do not, with each of <paramref name="failures"/>
    /// naming the property it is about; true, with none, when they do.
    /// </summary>
    public bool Validate(out IReadOnlyList<string> failures)
    {
        var found = new List<string>();

        if (string.IsNullOrWhiteSpace(ExecutablePath))
        {
            found.Add("ExecutablePath must be set.");
        }

        if (!Path.IsPathFullyQualified(WorktreeRoot))
        {
            found.Add($"WorktreeRoot must be a full path: '{WorktreeRoot}'.");
        }

        if (CommandTimeout < TimeSpan.FromMinutes(1) || CommandTimeout > TimeSpan.FromHours(24))
        {
            found.Add("CommandTimeout must be between 1 minute and 24 hours.");
        }

        failures = found;
        return found.Count == 0;
    }
}
