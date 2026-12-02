namespace CodebaseReviewTool.Web;

/// <summary>
/// What the pages need to show.
/// Built by the caller, which checks it with <see cref="Validate"/> first; <c>AddWeb</c> checks it again
/// and throws an <see cref="ArgumentException"/> when it is not valid.
/// </summary>
public sealed class WebOptions
{
    /// <summary>
    /// The rows of the Configuration page's Environment section, in display order: each label with its value as plain
    /// text. Null or empty shows "Nothing to show".
    /// </summary>
    public required OrderedDictionary<string, string>? EnvironmentRows { get; init; }

    /// <summary>The timeout a flow step uses when it sets none of its own, shown in the step editor.</summary>
    public required TimeSpan DefaultStepTimeout { get; init; }

    /// <summary>
    /// Checks that the values make sense together. False when they do not, with each of <paramref name="failures"/>
    /// naming the property it is about; true, with none, when they do.
    /// </summary>
    public bool Validate(out IReadOnlyList<string> failures)
    {
        var found = new List<string>();

        if (DefaultStepTimeout <= TimeSpan.Zero)
        {
            found.Add("DefaultStepTimeout must be greater than zero.");
        }

        failures = found;
        return found.Count == 0;
    }
}
