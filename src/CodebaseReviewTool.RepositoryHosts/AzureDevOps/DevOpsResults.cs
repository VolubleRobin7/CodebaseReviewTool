using System.Net;

namespace CodebaseReviewTool.RepositoryHosts.AzureDevOps;

/// <summary>Outcome of a DevOps call that returns one item.</summary>
/// <param name="Succeeded">True when the call returned the item.</param>
/// <param name="Value">The item on success.</param>
/// <param name="Error">What went wrong on failure, including the HTTP status and request path when there was one.</param>
public sealed record DevOpsResult<T>(bool Succeeded, T? Value, string? Error)
    where T : class
{
    /// <summary>
    /// The HTTP status of the response to a read (GET) call, so a caller can tell, say, a 404 (no such item) from
    /// other failures; null when no response arrived (network failure or timeout) and on results of write calls,
    /// which return their status separately.
    /// </summary>
    public HttpStatusCode? StatusCode { get; init; }

    public static DevOpsResult<T> Success(T value) => new(true, value, null);

    public static DevOpsResult<T> Failure(string error) => new(false, null, error);
}

/// <summary>Outcome of a DevOps call that returns a list.</summary>
/// <param name="Succeeded">True when every page of the list was read.</param>
/// <param name="Items">The items on success; empty on failure.</param>
/// <param name="Error">What went wrong on failure, including the HTTP status and request path when there was one.</param>
public sealed record DevOpsListResult<T>(bool Succeeded, IReadOnlyList<T> Items, string? Error)
{
    public static DevOpsListResult<T> Success(IReadOnlyList<T> items) => new(true, items, null);

    public static DevOpsListResult<T> Failure(string error) => new(false, [], error);
}

/// <summary>Outcome of <see cref="DevOpsClient.GetCurrentUserAsync"/>.</summary>
/// <param name="Succeeded">True when DevOps accepted the credentials and named a user.</param>
/// <param name="DisplayName">The authenticated user's display name (or id) on success.</param>
/// <param name="Error">What went wrong on failure, including the HTTP status code when there was one.</param>
public sealed record DevOpsUserResult(bool Succeeded, string? DisplayName, string? Error)
{
    public static DevOpsUserResult Success(string displayName) => new(true, displayName, null);

    public static DevOpsUserResult Failure(string error) => new(false, null, error);
}

/// <summary>Outcome of <see cref="DevOpsClient.GetApiVersionAsync"/>.</summary>
/// <param name="Succeeded">True when a version is known.</param>
/// <param name="Version">The api-version value, e.g. <c>3.0</c>.</param>
/// <param name="IsDetected">
/// True when probed from the server; false when taken from <see cref="AzureDevOpsOptions.ApiVersion"/>.
/// </param>
/// <param name="Error">What went wrong on failure.</param>
public sealed record DevOpsApiVersionResult(bool Succeeded, string? Version, bool IsDetected, string? Error)
{
    public static DevOpsApiVersionResult Configured(string version) => new(true, version, false, null);

    public static DevOpsApiVersionResult Detected(string version) => new(true, version, true, null);

    public static DevOpsApiVersionResult Failure(string error) => new(false, null, false, error);
}
