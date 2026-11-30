using System.Text.Json;
using System.Text.Json.Serialization;

namespace CodebaseReviewTool.RepositoryHosts.AzureDevOps;

/// <summary>A comment thread to create on a pull request.</summary>
/// <param name="Content">The comment's text, in markdown.</param>
/// <param name="FilePath">
/// The file to anchor the thread to, relative to the repository root (either slash); null or empty for a thread on the
/// pull request as a whole.
/// </param>
/// <param name="Line">The 1-based line in the file's latest version to anchor to; null for the whole file.</param>
public sealed record DevOpsNewThread(string Content, string? FilePath, int? Line)
{
    /// <summary>
    /// <see cref="FilePath"/> as DevOps expects it, with forward slashes and one leading slash (<c>/src/Foo.cs</c>);
    /// null when there is no file.
    /// </summary>
    public string? ServerFilePath
    {
        get
        {
            if (string.IsNullOrWhiteSpace(FilePath))
            {
                return null;
            }

            var path = FilePath.Trim().Replace('\\', '/');
            while (path.StartsWith("./", StringComparison.Ordinal))
            {
                path = path[2..];
            }

            return "/" + path.TrimStart('/');
        }
    }
}

/// <summary>
/// A comment thread as the Azure DevOps REST API returns it (<c>GitPullRequestCommentThread</c>), reduced to the fields
/// the tool uses.
/// </summary>
public sealed class DevOpsCommentThread
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    /// <summary>
    /// <c>CommentThreadStatus</c>, which servers send as a name (<c>"active"</c>) or as its number (<c>1</c>);
    /// <see cref="StatusName"/> reads either.
    /// </summary>
    [JsonPropertyName("status")]
    public JsonElement Status { get; set; }

    /// <summary>The file and line the thread is anchored to; null for a thread on the pull request as a whole.</summary>
    [JsonPropertyName("threadContext")]
    public DevOpsThreadContext? ThreadContext { get; set; }

    [JsonPropertyName("comments")]
    public List<DevOpsComment>? Comments { get; set; }

    [JsonPropertyName("isDeleted")]
    public bool IsDeleted { get; set; }

    /// <summary>
    /// True when the thread is anchored to its file; false when it had no file or the server refused the anchor and
    /// it was posted on the pull request as a whole. Set by the client, not read from the response.
    /// </summary>
    [JsonIgnore]
    public bool IsAnchored { get; set; }

    /// <summary>
    /// The thread on the pull request's page in the DevOps web UI. Set by the client on a thread it creates, because
    /// the API's own <c>url</c> is the REST resource, not the page a person opens.
    /// </summary>
    [JsonIgnore]
    public string WebUrl { get; set; } = string.Empty;

    /// <summary>The status as its camel-case name, such as <c>active</c> or <c>wontFix</c>; null when absent.</summary>
    [JsonIgnore]
    public string? StatusName => Status.ValueKind switch
    {
        JsonValueKind.String => Status.GetString(),
        JsonValueKind.Number when Status.TryGetInt32(out var number) => number switch
        {
            1 => "active",
            2 => "fixed",
            3 => "wontFix",
            4 => "closed",
            5 => "byDesign",
            6 => "pending",
            _ => "unknown",
        },
        _ => null,
    };

    /// <summary>
    /// True once someone has resolved the thread (fixed, won't fix, closed, by design); false while it is active or
    /// pending, and for a thread with no status, such as one the server created to record a vote.
    /// </summary>
    [JsonIgnore]
    public bool IsResolved => StatusName?.ToUpperInvariant() is "FIXED" or "WONTFIX" or "CLOSED" or "BYDESIGN";
}

/// <summary>Where a listed thread is anchored (<c>CommentThreadContext</c>).</summary>
public sealed class DevOpsThreadContext
{
    /// <summary>The file, with a leading slash (<c>/src/Foo.cs</c>).</summary>
    [JsonPropertyName("filePath")]
    public string? FilePath { get; set; }

    /// <summary>The start of the anchor on the right-hand (changed) side of the diff; null when it is on the whole file.</summary>
    [JsonPropertyName("rightFileStart")]
    public DevOpsFilePosition? RightFileStart { get; set; }
}

/// <summary>A position in a file (<c>CommentPosition</c>).</summary>
public sealed class DevOpsFilePosition
{
    [JsonPropertyName("line")]
    public int Line { get; set; }
}

/// <summary>One comment of a thread (<c>Comment</c>).</summary>
public sealed class DevOpsComment
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("content")]
    public string? Content { get; set; }

    [JsonPropertyName("author")]
    public DevOpsIdentityRef? Author { get; set; }

    [JsonPropertyName("publishedDate")]
    public DateTime PublishedDate { get; set; }

    [JsonPropertyName("isDeleted")]
    public bool IsDeleted { get; set; }

    /// <summary>
    /// <c>text</c> for what a person wrote, <c>system</c> for what DevOps records itself (votes, reviewers joining,
    /// policy updates, pushes), and <c>codeChange</c> or <c>unknown</c> otherwise. A string or a number depending on
    /// the server version, as with <see cref="DevOpsCommentThread.Status"/>.
    /// </summary>
    [JsonPropertyName("commentType")]
    public JsonElement CommentType { get; set; }

    /// <summary>True for a comment DevOps wrote itself rather than a person.</summary>
    public bool IsSystem => CommentType.ValueKind switch
    {
        JsonValueKind.String => string.Equals(CommentType.GetString(), "system", StringComparison.OrdinalIgnoreCase),
        JsonValueKind.Number => CommentType.TryGetInt32(out var number) && number == 3,
        _ => false,
    };
}
