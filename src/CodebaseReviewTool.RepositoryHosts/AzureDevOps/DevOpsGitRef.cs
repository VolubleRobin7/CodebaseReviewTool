using System.Text.Json.Serialization;

namespace CodebaseReviewTool.RepositoryHosts.AzureDevOps;

/// <summary>A git ref as the Azure DevOps refs endpoint returns it (<c>GitRef</c>), reduced to its name and commit.</summary>
internal sealed class DevOpsGitRef
{
    /// <summary>Full ref name, e.g. <c>refs/heads/feature/x</c>.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>The commit the ref points at.</summary>
    [JsonPropertyName("objectId")]
    public string? ObjectId { get; set; }
}
