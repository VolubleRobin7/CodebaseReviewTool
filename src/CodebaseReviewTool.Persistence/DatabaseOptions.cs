namespace CodebaseReviewTool.Persistence;

/// <summary>
/// What the database needs to run.
/// Built by the caller, which checks it with <see cref="Validate"/> first; <c>AddPersistence</c> checks it again
/// and throws an <see cref="ArgumentException"/> when it is not valid.
/// </summary>
public sealed class DatabaseOptions
{
    /// <summary>Full path of the SQLite file. The file is created when it does not exist.</summary>
    public required string Path { get; init; }

    /// <summary>
    /// Checks that the values make sense together. False when they do not, with each of <paramref name="failures"/>
    /// naming the property it is about; true, with none, when they do.
    /// </summary>
    public bool Validate(out IReadOnlyList<string> failures)
    {
        var found = new List<string>();

        if (!System.IO.Path.IsPathFullyQualified(Path) || string.IsNullOrEmpty(System.IO.Path.GetFileName(Path)))
        {
            found.Add($"Path must be a full path that ends in a file name: '{Path}'.");
        }

        failures = found;
        return found.Count == 0;
    }
}
