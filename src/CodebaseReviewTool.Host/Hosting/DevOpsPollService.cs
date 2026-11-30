using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Application.Common.Models;
using CodebaseReviewTool.Application.Hosting;
using CodebaseReviewTool.Application.PullRequests;
using CodebaseReviewTool.Application.Repositories;
using CodebaseReviewTool.RepositoryHosts.AzureDevOps;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseReviewTool.Host.Hosting;

/// <summary>
/// Keeps the pull request cache current: polls every configured repository once at startup, then every
/// <c>DevOps:PollIntervalSeconds</c> or sooner when <see cref="IPollControl.RequestPoll"/> asks for one. While
/// paused through <see cref="IPollControl"/> the scheduled polls are skipped and only requested ones run. Read-only
/// towards the repository hosts, and skips a repository whose host is misconfigured. A failing repository is logged
/// and recorded on <see cref="IPollControl"/> and the cache keeps its last contents; it never stops the other
/// repositories or the service. Never starts a review.
/// </summary>
public sealed class DevOpsPollService(
    IRepositoryRegistry registry,
    IRepositoryHostRegistry hostRegistry,
    PullRequestCache cache,
    PollControl control,
    IOptions<DevOpsOptions> options,
    ILogger<DevOpsPollService> logger) : BackgroundService
{
    private readonly IRepositoryRegistry _registry = registry;
    private readonly IRepositoryHostRegistry _hostRegistry = hostRegistry;
    private readonly PullRequestCache _cache = cache;
    private readonly PollControl _control = control;
    private readonly DevOpsOptions _options = options.Value;
    private readonly ILogger<DevOpsPollService> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (EF.IsDesignTime)
        {
            return;
        }

        if (!_registry.Repositories.Any(r => _hostRegistry.TryGetHost(r.Key, out var host) && !host.IsMisconfigured))
        {
            _control.Disable();
            _logger.LogInformation(
                "Polling is disabled: no repository is on a configured host (misconfigured: {Hosts})",
                string.Join(", ", _hostRegistry.Hosts.Where(h => h.IsMisconfigured).Select(h => h.DisplayName)));
            return;
        }

        // Let the host finish starting before the first poll's network calls.
        await Task.Yield();

        var interval = TimeSpan.FromSeconds(_options.PollIntervalSeconds);
        var wake = PollWake.Requested;
        while (wake != PollWake.Stopping)
        {
            if (wake == PollWake.Requested || !_control.IsPaused)
            {
                await PollAsync(stoppingToken);
            }
            else
            {
                _logger.LogDebug("Scheduled poll skipped: polling is paused");
            }

            wake = await WaitForNextPollAsync(interval, stoppingToken);
        }
    }

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        _control.PollStarted();
        try
        {
            foreach (var repository in _registry.Repositories)
            {
                // A repository on a host without credentials is left alone rather than failing every poll.
                if (_hostRegistry.TryGetHost(repository.Key, out var host) && !host.IsMisconfigured)
                {
                    await PollRepositoryAsync(host, repository, cancellationToken);
                }
            }
        }
        finally
        {
            _control.PollFinished();
        }
    }

    private async Task PollRepositoryAsync(IRepositoryHost host, ResolvedRepository repository, CancellationToken cancellationToken)
    {
        try
        {
            var result = await host.ListOpenPullRequestsAsync(repository.RemoteUrl, cancellationToken);
            if (!result.Succeeded)
            {
                Fail(repository, result.Error ?? "Unknown error");
                return;
            }

            var merge = await _cache.MergeAsync(repository, result.Value!, cancellationToken);
            _control.RecordSuccess(repository.Key, DateTime.UtcNow);
            _logger.LogInformation(
                "Polled {RepositoryKey}: {Open} open pull requests ({Added} added, {Updated} updated, {Closed} closed)",
                repository.Key, result.Value!.Count, merge.Added, merge.Updated, merge.Closed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Database or unexpected failures: keep polling the other repositories and on the next tick.
            Fail(repository, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private void Fail(ResolvedRepository repository, string error)
    {
        _control.RecordFailure(repository.Key, error);
        _logger.LogWarning("Polling {RepositoryKey} failed; keeping the cached pull requests. {Error}", repository.Key, error);
    }

    /// <summary>Waits for the interval or an earlier request and says which ended the wait.</summary>
    private async Task<PollWake> WaitForNextPollAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        try
        {
            return await _control.WaitAsync(interval, cancellationToken) ? PollWake.Requested : PollWake.Scheduled;
        }
        catch (OperationCanceledException)
        {
            return PollWake.Stopping;
        }
    }

    private enum PollWake
    {
        /// <summary>The interval elapsed.</summary>
        Scheduled,

        /// <summary>A poll was asked for, or it is the first poll; either runs even while paused.</summary>
        Requested,

        /// <summary>The host is stopping.</summary>
        Stopping,
    }
}
