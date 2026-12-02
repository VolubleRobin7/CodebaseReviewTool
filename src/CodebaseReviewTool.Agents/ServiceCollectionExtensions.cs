using CodebaseReviewTool.Agents.Claude;
using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Infrastructure.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CodebaseReviewTool.Agents;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers Claude Code as an <see cref="IAgent"/>, which Application's agent registry collects. The caller
    /// decides whether it is added at all, and validates the options first (<see cref="ClaudeOptions.Validate"/>).
    /// Another AI tool gets a method like this one; the first agent registered is the default for new steps.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> is not valid; the message lists every failure.
    /// </exception>
    public static IServiceCollection AddClaudeCode(this IServiceCollection services, ClaudeOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Validate(out var failures))
        {
            throw new ArgumentException(
                $"{nameof(ClaudeOptions)} is not valid: {string.Join(" ", failures)}", nameof(options));
        }

        services.AddSingleton(options);

        // Git registers the same runner; whichever is first wins.
        services.TryAddSingleton<IProcessRunner, ProcessRunner>();
        services.AddSingleton<IAgent, ClaudeCodeAgent>();

        return services;
    }
}
