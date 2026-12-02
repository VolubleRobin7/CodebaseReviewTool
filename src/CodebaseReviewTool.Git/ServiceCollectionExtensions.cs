using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Infrastructure.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CodebaseReviewTool.Git;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <paramref name="options"/>, <see cref="GitRunner"/>, and <see cref="GitSourceControl"/> as the
    /// <see cref="ISourceControl"/> Application uses. The caller validates the options first
    /// (<see cref="GitOptions.Validate"/>).
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> is not valid; the message lists every failure.
    /// </exception>
    public static IServiceCollection AddGit(this IServiceCollection services, GitOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Validate(out var failures))
        {
            throw new ArgumentException(
                $"{nameof(GitOptions)} is not valid: {string.Join(" ", failures)}", nameof(options));
        }

        services.AddSingleton(options);

        // Agents registers the same runner; whichever is first wins.
        services.TryAddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<GitRunner>();
        services.AddSingleton<ISourceControl, GitSourceControl>();

        return services;
    }
}
