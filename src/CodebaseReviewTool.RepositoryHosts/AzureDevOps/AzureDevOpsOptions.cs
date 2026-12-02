using System.Text.RegularExpressions;

namespace CodebaseReviewTool.RepositoryHosts.AzureDevOps;

/// <summary>
/// What the Azure DevOps host needs to run.
/// Built by the caller, which checks it with <see cref="Validate"/> first; <c>AddAzureDevOps</c> checks it again
/// and throws an <see cref="ArgumentException"/> when it is not valid.
/// </summary>
public sealed partial class AzureDevOpsOptions
{
    /// <summary>
    /// e.g. <c>https://dev.azure.com/contoso</c>, <c>https://contoso.visualstudio.com</c>, or for Azure DevOps Server the
    /// collection URL <c>http://server:8080/tfs/Contoso</c> (the collection plays the part of the organisation).
    /// </summary>
    public required string OrganizationUrl { get; init; }

    /// <summary>
    /// Personal access token with the Code (Read) scope, plus Pull Request Threads (Read &amp; write) to post issues to
    /// a pull request. Never displayed or logged. A missing one does not stop startup: the health check reports it, and
    /// it is not used when <see cref="UseDefaultCredentials"/> is true.
    /// </summary>
    public required string? Pat { get; init; }

    /// <summary>On-prem only: authenticate with the signed-in Windows account (NTLM/Kerberos) instead of the PAT.</summary>
    public required bool UseDefaultCredentials { get; init; }

    /// <summary>
    /// REST <c>api-version</c> sent with every versioned call (e.g. <c>3.0</c> for TFS 2017, <c>7.1</c> for cloud).
    /// Null or empty means detect it once by probing the server.
    /// </summary>
    public required string? ApiVersion { get; init; }

    /// <summary>True when there is something to authenticate with (Windows credentials or a PAT).</summary>
    public bool HasCredentials => UseDefaultCredentials || !string.IsNullOrEmpty(Pat);

    /// <summary>"Windows" or "PAT"; for display.</summary>
    public string AuthMode => UseDefaultCredentials ? "Windows" : "PAT";

    /// <summary>Organisation name taken from <see cref="OrganizationUrl"/>, or null when it is not a recognised form.</summary>
    public string? OrganizationName => AzureDevOpsUrl.TryParseOrganizationUrl(OrganizationUrl, out var name) ? name : null;

    /// <summary>
    /// Checks that the values make sense together. False when they do not, with each of <paramref name="failures"/>
    /// naming the property it is about; true, with none, when they do.
    /// </summary>
    public bool Validate(out IReadOnlyList<string> failures)
    {
        var found = new List<string>();

        if (OrganizationName is null)
        {
            found.Add(
                $"OrganizationUrl: '{OrganizationUrl}' is not of the form https://dev.azure.com/<organisation>, https://<organisation>.visualstudio.com or an Azure DevOps Server collection URL (http://server[:port]/[tfs/]<collection>).");
        }

        if (!string.IsNullOrWhiteSpace(ApiVersion) && !ApiVersionPattern().IsMatch(ApiVersion.Trim()))
        {
            found.Add($"ApiVersion must look like 3.0, 7.1 or 7.1-preview.1, not '{ApiVersion}'.");
        }

        failures = found;
        return found.Count == 0;
    }

    [GeneratedRegex(@"^\d+\.\d+(-preview(\.\d+)?)?$")]
    private static partial Regex ApiVersionPattern();
}
