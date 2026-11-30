using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Application.Common.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseReviewTool.RepositoryHosts.AzureDevOps;

/// <summary>
/// <see cref="IRepositoryHost"/> on Azure DevOps Services or Server. A repository is one of its own when its remote URL
/// is under <c>DevOps:OrganizationUrl</c>; the organisation, project and repository names are read from that URL on
/// every call. A singleton: each call creates a <see cref="DevOpsClient"/> over a fresh <see cref="HttpClient"/> from
/// the factory, and maps its results to the host-neutral types.
/// </summary>
internal sealed class AzureDevOpsRepositoryHost(
    IHttpClientFactory httpClientFactory,
    IOptions<DevOpsOptions> options,
    DevOpsApiVersionCache versionCache,
    ILogger<DevOpsClient> clientLogger) : IRepositoryHost
{
    /// <summary>The name the DevOps <see cref="HttpClient"/> is registered under.</summary>
    internal const string HttpClientName = "AzureDevOps";

    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;
    private readonly IOptions<DevOpsOptions> _options = options;
    private readonly DevOpsApiVersionCache _versionCache = versionCache;
    private readonly ILogger<DevOpsClient> _clientLogger = clientLogger;

    private DevOpsOptions Options => _options.Value;

    string IRepositoryHost.DisplayName => "Azure DevOps";

    bool IRepositoryHost.IsMisconfigured => !Options.HasCredentials;

    async Task<ServiceResult<string>> IRepositoryHost.HealthCheckAsync(CancellationToken cancellationToken)
    {
        var client = CreateClient();

        var version = await client.GetApiVersionAsync(cancellationToken);
        if (!version.Succeeded)
        {
            return ServiceResult<string>.Failure(version.Error ?? "Unknown error");
        }

        var user = await client.GetCurrentUserAsync(cancellationToken);
        return user.Succeeded
            ? ServiceResult<string>.Success(
                $"Authenticated as {user.DisplayName} ({Options.AuthMode}); API version {version.Version} ({(version.IsDetected ? "detected" : "configured")})")
            : ServiceResult<string>.Failure(user.Error ?? "Unknown error");
    }

    bool IRepositoryHost.TryRecogniseRepository(string remoteUrl, [NotNullWhen(false)] out string? reason) =>
        TryParseRepository(remoteUrl, out _, out reason);

    bool IRepositoryHost.TryGetPullRequestId(string remoteUrl, string pullRequestUrl, out int pullRequestId)
    {
        pullRequestId = 0;
        return TryParseRepository(remoteUrl, out var repository, out _)
            && AzureDevOpsUrl.TryParsePullRequestUrl(pullRequestUrl, Options.OrganizationUrl, out var parts, out pullRequestId)
            && SameRepository(repository, parts);
    }

    async Task<ServiceResult<IReadOnlyList<RemotePullRequest>>> IRepositoryHost.ListOpenPullRequestsAsync(
        string remoteUrl,
        CancellationToken cancellationToken)
    {
        if (!TryParseRepository(remoteUrl, out var repository, out var reason))
        {
            return ServiceResult<IReadOnlyList<RemotePullRequest>>.Failure(reason);
        }

        var client = CreateClient();
        var result = await client.ListActivePullRequestsAsync(repository, cancellationToken);
        if (!result.Succeeded)
        {
            return ServiceResult<IReadOnlyList<RemotePullRequest>>.Failure(result.Error ?? "Unknown error");
        }

        var pullRequests = new List<RemotePullRequest>(result.Items.Count);
        foreach (var pullRequest in result.Items)
        {
            // One whose source commit cannot be found even from its branch (deleted since, say) is left out until a
            // later poll rather than failing the whole list.
            var sourceCommit = await GetSourceCommitAsync(client, repository, pullRequest, cancellationToken);
            if (sourceCommit.Succeeded)
            {
                pullRequests.Add(ToRemote(pullRequest, sourceCommit.Value!));
            }
        }

        return ServiceResult<IReadOnlyList<RemotePullRequest>>.Success(pullRequests);
    }

    async Task<ServiceResult<RemotePullRequest>> IRepositoryHost.GetPullRequestAsync(
        string remoteUrl,
        int pullRequestId,
        CancellationToken cancellationToken)
    {
        if (!TryParseRepository(remoteUrl, out var repository, out var reason))
        {
            return ServiceResult<RemotePullRequest>.Failure(reason);
        }

        var client = CreateClient();
        var result = await client.GetPullRequestAsync(repository, pullRequestId, cancellationToken);
        if (result.Succeeded)
        {
            var pullRequest = result.Value!;
            var sourceCommit = await GetSourceCommitAsync(client, repository, pullRequest, cancellationToken);
            return sourceCommit.Succeeded
                ? ServiceResult<RemotePullRequest>.Success(ToRemote(pullRequest, sourceCommit.Value!))
                : ServiceResult<RemotePullRequest>.Failure(
                    $"The source commit of pull request #{pullRequestId} could not be found: {sourceCommit.Error}");
        }

        var error = result.Error ?? "Unknown error";
        return result.StatusCode == HttpStatusCode.NotFound
            ? ServiceResult<RemotePullRequest>.NotFound(error)
            : ServiceResult<RemotePullRequest>.Failure(error);
    }

    async Task<ServiceResult<IReadOnlyList<CommentThread>>> IRepositoryHost.ListCommentThreadsAsync(
        string remoteUrl,
        int pullRequestId,
        CancellationToken cancellationToken)
    {
        if (!TryParseRepository(remoteUrl, out var repository, out var reason))
        {
            return ServiceResult<IReadOnlyList<CommentThread>>.Failure(reason);
        }

        var result = await CreateClient().ListPullRequestThreadsAsync(repository, pullRequestId, cancellationToken);

        // DevOps keeps its own notices (votes, reviewers joining, policy updates) as threads too; with their system
        // comments dropped they are empty, and left out with the deleted ones.
        return result.Succeeded
            ? ServiceResult<IReadOnlyList<CommentThread>>.Success(
                [.. result.Items.Where(t => !t.IsDeleted).Select(ToCommentThread).Where(t => t.Comments.Count > 0)])
            : ServiceResult<IReadOnlyList<CommentThread>>.Failure(result.Error ?? "Unknown error");
    }

    async Task<ServiceResult<PostedCommentThreadResult>> IRepositoryHost.CreateCommentThreadAsync(
        string remoteUrl,
        int pullRequestId,
        NewCommentThread thread,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(thread);

        if (!TryParseRepository(remoteUrl, out var repository, out var reason))
        {
            return ServiceResult<PostedCommentThreadResult>.Failure(reason);
        }

        var result = await CreateClient().CreatePullRequestThreadAsync(
            repository, pullRequestId, new DevOpsNewThread(thread.Content, thread.FilePath, thread.Line), cancellationToken);
        return result.Succeeded
            ? ServiceResult<PostedCommentThreadResult>.Success(new PostedCommentThreadResult(
                Id(result.Value!.Id), result.Value.IsAnchored, result.Value.WebUrl))
            : ServiceResult<PostedCommentThreadResult>.Failure(result.Error ?? "Unknown error");
    }

    private DevOpsClient CreateClient() =>
        new(_httpClientFactory.CreateClient(HttpClientName), _options, _versionCache, _clientLogger);

    /// <summary>
    /// Reads the organisation, project and repository from a remote URL under <c>DevOps:OrganizationUrl</c>; when it is
    /// not one, <paramref name="reason"/> says why.
    /// </summary>
    private bool TryParseRepository(
        string remoteUrl,
        [NotNullWhen(true)] out AzureDevOpsUrl.RemoteParts? repository,
        [NotNullWhen(false)] out string? reason)
    {
        if (!AzureDevOpsUrl.TryParseRemoteUrl(remoteUrl, Options.OrganizationUrl, out repository))
        {
            reason = $"'{remoteUrl}' is not an Azure DevOps repository URL.";
            return false;
        }

        if (Options.OrganizationName is { } organization && !repository.Organization.Equals(organization, StringComparison.OrdinalIgnoreCase))
        {
            reason = $"'{remoteUrl}' belongs to organisation '{repository.Organization}', but DevOps:OrganizationUrl names organisation '{organization}'.";
            repository = null;
            return false;
        }

        reason = null;
        return true;
    }

    private static bool SameRepository(AzureDevOpsUrl.RemoteParts first, AzureDevOpsUrl.RemoteParts second) =>
        first.Organization.Equals(second.Organization, StringComparison.OrdinalIgnoreCase)
        && first.Project.Equals(second.Project, StringComparison.OrdinalIgnoreCase)
        && first.Repository.Equals(second.Repository, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The pull request's source commit. DevOps records it only once its background merge job has run, normally
    /// seconds after the pull request is created or pushed to; until then the tip of the source branch stands in,
    /// which is the commit DevOps will record.
    /// </summary>
    private static async Task<DevOpsResult<string>> GetSourceCommitAsync(
        DevOpsClient client,
        AzureDevOpsUrl.RemoteParts repository,
        DevOpsPullRequest pullRequest,
        CancellationToken cancellationToken) =>
        pullRequest.LastMergeSourceCommit?.CommitId is { Length: > 0 } commit
            ? DevOpsResult<string>.Success(commit)
            : await client.GetBranchHeadAsync(repository, pullRequest.SourceBranch, cancellationToken);

    /// <summary>
    /// The host-neutral form of a pull request, with the commit <see cref="GetSourceCommitAsync"/> found. DevOps calls
    /// an open pull request <c>active</c>, and one that cannot merge cleanly has the merge status <c>conflicts</c>.
    /// </summary>
    private static RemotePullRequest ToRemote(DevOpsPullRequest source, string sourceCommit) => new(
        Id: source.PullRequestId,
        Title: source.Title,
        Description: source.Description,
        AuthorName: source.CreatedBy?.DisplayName,
        SourceBranch: source.SourceBranch,
        TargetBranch: source.TargetBranch,
        SourceCommit: sourceCommit,
        Status: source.Status,
        IsActive: string.Equals(source.Status, "active", StringComparison.OrdinalIgnoreCase),
        IsDraft: source.IsDraft,
        HasConflicts: string.Equals(source.MergeStatus, "conflicts", StringComparison.OrdinalIgnoreCase),
        CreatedAt: source.CreationDate,
        WebUrl: source.WebUrl);

    /// <summary>
    /// A thread without its deleted comments or the ones DevOps wrote itself; the file path loses the leading slash
    /// DevOps puts on it.
    /// </summary>
    private static CommentThread ToCommentThread(DevOpsCommentThread source) => new(
        Id: Id(source.Id),
        FilePath: source.ThreadContext?.FilePath?.TrimStart('/') is { Length: > 0 } path ? path : null,
        Line: source.ThreadContext?.RightFileStart?.Line is > 0 and var line ? line : null,
        IsResolved: source.IsResolved,
        Comments:
        [
            .. (source.Comments ?? [])
                .Where(c => !c.IsDeleted && !c.IsSystem)
                .OrderBy(c => c.PublishedDate)
                .Select(c => new ThreadComment(Id(c.Id), c.Content ?? string.Empty, c.Author?.DisplayName ?? string.Empty, c.PublishedDate)),
        ]);

    /// <summary>A DevOps id (a number) as the host-neutral text form.</summary>
    private static string Id(int id) => id.ToString(CultureInfo.InvariantCulture);
}
