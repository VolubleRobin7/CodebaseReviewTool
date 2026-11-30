using System.Diagnostics.CodeAnalysis;
using CodebaseReviewTool.Application.Common.Interfaces;

namespace CodebaseReviewTool.Application.Repositories;

/// <summary>Every registered <see cref="IRepositoryHost"/>, and which one each configured repository is on.</summary>
public interface IRepositoryHostRegistry
{
    /// <summary>Every host, in registration order.</summary>
    IReadOnlyList<IRepositoryHost> Hosts { get; }

    /// <summary>The host the repository with <paramref name="repositoryKey"/> was matched to at startup.</summary>
    bool TryGetHost(string repositoryKey, [NotNullWhen(true)] out IRepositoryHost? host);
}

/// <summary>
/// Built from every <see cref="IRepositoryHost"/> registration. The repository-to-host map is filled once at startup
/// by <see cref="RepositoryResolver"/> through <see cref="TryMatch"/>, before anything reads it.
/// </summary>
public sealed class RepositoryHostRegistry(IEnumerable<IRepositoryHost> hosts) : IRepositoryHostRegistry
{
    private readonly Dictionary<string, IRepositoryHost> _byRepositoryKey = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<IRepositoryHost> Hosts { get; } = [.. hosts];

    public bool TryGetHost(string repositoryKey, [NotNullWhen(true)] out IRepositoryHost? host) =>
        _byRepositoryKey.TryGetValue(repositoryKey, out host);

    /// <summary>
    /// Asks every host to recognise <paramref name="remoteUrl"/> and remembers the one that does for the repository.
    /// Fails, with <paramref name="error"/> saying what each host said, when none or more than one recognises it.
    /// </summary>
    internal bool TryMatch(string repositoryKey, string remoteUrl, [NotNullWhen(false)] out string? error)
    {
        if (Hosts.Count == 0)
        {
            error = "No repository host is configured. Add a host's section to appsettings.json.";
            return false;
        }

        var reasons = new List<string>();
        var matches = new List<IRepositoryHost>();
        foreach (var host in Hosts)
        {
            if (host.TryRecogniseRepository(remoteUrl, out var reason))
            {
                matches.Add(host);
            }
            else
            {
                reasons.Add($"{host.DisplayName}: {reason}");
            }
        }

        switch (matches.Count)
        {
            case 1:
                _byRepositoryKey[repositoryKey] = matches[0];
                error = null;
                return true;
            case 0:
                error = $"No repository host recognises '{remoteUrl}'. " + string.Join(" ", reasons);
                return false;
            default:
                error = $"More than one repository host recognises '{remoteUrl}': {string.Join(", ", matches.Select(h => h.DisplayName))}.";
                return false;
        }
    }
}
