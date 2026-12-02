using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Application.Common.Models;
using CodebaseReviewTool.Application.Configuration;

namespace CodebaseReviewTool.Application.Repositories;

/// <summary>
/// Turns each of <see cref="ApplicationOptions.Repositories"/> into a <see cref="ResolvedRepository"/>: source control
/// lists the clone's remotes, the one it is reviewed through is chosen (<c>origin</c>, else the only remote), and
/// <see cref="RepositoryHostRegistry"/> matches that remote to the one host it is on.
/// </summary>
public sealed class RepositoryResolver(ISourceControl sourceControl, RepositoryHostRegistry hostRegistry, ApplicationOptions options)
{
    private readonly ISourceControl _sourceControl = sourceControl;
    private readonly RepositoryHostRegistry _hostRegistry = hostRegistry;
    private readonly ApplicationOptions _options = options;

    /// <summary>Resolves every repository, or throws <see cref="StartupValidationException"/> listing every failure.</summary>
    public async Task<IReadOnlyList<ResolvedRepository>> ResolveAllAsync(CancellationToken cancellationToken)
    {
        var failures = new List<string>();
        var resolved = new List<ResolvedRepository>();

        foreach (var repository in _options.Repositories)
        {
            var result = await ResolveAsync(repository, cancellationToken);
            if (result.Succeeded)
            {
                resolved.Add(result.Value!);
            }
            else
            {
                failures.Add(result.Error!);
            }
        }

        if (failures.Count > 0)
        {
            throw new StartupValidationException(failures);
        }

        return resolved;
    }

    private async Task<ServiceResult<ResolvedRepository>> ResolveAsync(RepositoryOptions repository, CancellationToken cancellationToken)
    {
        var remotes = await _sourceControl.ListRemotesAsync(repository.LocalPath, cancellationToken);
        if (!remotes.Succeeded)
        {
            return ServiceResult<ResolvedRepository>.Failure($"{repository.Description}: {remotes.Error}");
        }

        if (ChooseRemote(remotes.Value!) is not { } chosen)
        {
            var names = remotes.Value!.Count == 0 ? "none" : string.Join(", ", remotes.Value!.Select(r => r.RemoteName));
            return ServiceResult<ResolvedRepository>.Failure(
                $"{repository.Description}: cannot choose a remote in '{repository.LocalPath}' (remotes: {names}); it needs one named 'origin', or exactly one.");
        }

        var (remoteName, remoteUrl) = chosen;

        if (!_hostRegistry.TryMatch(repository.Key, remoteUrl, out var error))
        {
            return ServiceResult<ResolvedRepository>.Failure($"{repository.Description}, remote '{remoteName}': {error}");
        }

        return ServiceResult<ResolvedRepository>.Success(new ResolvedRepository(repository.DisplayName, repository.Key, repository.LocalPath, remoteName, remoteUrl));
    }

    /// <summary>The remote a clone is reviewed through: <c>origin</c>, else its only remote; null when neither applies.</summary>
    private static CloneRemote? ChooseRemote(IReadOnlyList<CloneRemote> remotes) =>
        remotes.FirstOrDefault(r => r.RemoteName == "origin") ?? (remotes.Count == 1 ? remotes[0] : null);
}
