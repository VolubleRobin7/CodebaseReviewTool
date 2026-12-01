using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Application.Common.Models;
using CodebaseReviewTool.Application.Configuration;

namespace CodebaseReviewTool.Application.Repositories;

/// <summary>
/// Turns each configured clone into a <see cref="ResolvedRepository"/>: source control lists the clone's remotes, the
/// one it is reviewed through is chosen (<c>origin</c>, else the only remote), and <see cref="RepositoryHostRegistry"/>
/// matches that remote to the one host it is on.
/// </summary>
public sealed class RepositoryResolver(ISourceControl sourceControl, RepositoryHostRegistry hostRegistry)
{
    private readonly ISourceControl _sourceControl = sourceControl;
    private readonly RepositoryHostRegistry _hostRegistry = hostRegistry;

    /// <summary>Resolves every repository, or throws <see cref="StartupValidationException"/> listing every failure.</summary>
    public async Task<IReadOnlyList<ResolvedRepository>> ResolveAllAsync(CancellationToken cancellationToken)
    {
        var failures = new List<string>();
        var resolved = new List<ResolvedRepository>();

        foreach (var clone in _sourceControl.ConfiguredClones)
        {
            var result = await ResolveAsync(clone, cancellationToken);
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

    private async Task<ServiceResult<ResolvedRepository>> ResolveAsync(ConfiguredClone clone, CancellationToken cancellationToken)
    {
        var remotes = await _sourceControl.ListRemotesAsync(clone.LocalPath, cancellationToken);
        if (!remotes.Succeeded)
        {
            return ServiceResult<ResolvedRepository>.Failure($"{clone.Description}: {remotes.Error}");
        }

        if (ChooseRemote(remotes.Value!) is not { } chosen)
        {
            var names = remotes.Value!.Count == 0 ? "none" : string.Join(", ", remotes.Value!.Select(r => r.RemoteName));
            return ServiceResult<ResolvedRepository>.Failure(
                $"{clone.Description}: cannot choose a remote in '{clone.LocalPath}' (remotes: {names}); it needs one named 'origin', or exactly one.");
        }

        var (remoteName, remoteUrl) = chosen;

        if (!_hostRegistry.TryMatch(clone.Key, remoteUrl, out var error))
        {
            return ServiceResult<ResolvedRepository>.Failure($"{clone.Description}, remote '{remoteName}': {error}");
        }

        return ServiceResult<ResolvedRepository>.Success(new ResolvedRepository(clone.DisplayName, clone.Key, clone.LocalPath, remoteName, remoteUrl));
    }

    /// <summary>The remote a clone is reviewed through: <c>origin</c>, else its only remote; null when neither applies.</summary>
    private static CloneRemote? ChooseRemote(IReadOnlyList<CloneRemote> remotes) =>
        remotes.FirstOrDefault(r => r.RemoteName == "origin") ?? (remotes.Count == 1 ? remotes[0] : null);
}
