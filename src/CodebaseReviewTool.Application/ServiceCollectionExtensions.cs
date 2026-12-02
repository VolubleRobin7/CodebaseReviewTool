using CodebaseReviewTool.Application.Agents;
using CodebaseReviewTool.Application.Configuration;
using CodebaseReviewTool.Application.Hosting;
using CodebaseReviewTool.Application.PullRequests;
using CodebaseReviewTool.Application.Reporting;
using CodebaseReviewTool.Application.Repositories;
using CodebaseReviewTool.Application.Reviews;
using CodebaseReviewTool.Application.Usage;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseReviewTool.Application;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <paramref name="options"/> and the review services. The caller validates the options first
    /// (<see cref="ApplicationOptions.Validate"/>). The hosted services that drive the review services are registered
    /// by Host, so the start order stays in one place. The interfaces in <c>Common\Interfaces</c> are registered by the
    /// service projects that implement them.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> is not valid; the message lists every failure.
    /// </exception>
    public static IServiceCollection AddApplication(this IServiceCollection services, ApplicationOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Validate(out var failures))
        {
            throw new ArgumentException(
                $"{nameof(ApplicationOptions)} is not valid: {string.Join(" ", failures)}", nameof(options));
        }

        services.AddSingleton(options);

        services.AddSingleton<IAgentRegistry, AgentRegistry>();

        services.AddSingleton<RepositoryResolver>();
        services.AddSingleton<RepositoryRegistry>();
        services.AddSingleton<IRepositoryRegistry>(sp => sp.GetRequiredService<RepositoryRegistry>());
        services.AddSingleton<RepositoryHostRegistry>();
        services.AddSingleton<IRepositoryHostRegistry>(sp => sp.GetRequiredService<RepositoryHostRegistry>());

        services.AddSingleton<ReviewEvents>();
        services.AddSingleton<PullRequestCache>();
        services.AddSingleton<PollControl>();
        services.AddSingleton<IPollControl>(sp => sp.GetRequiredService<PollControl>());
        services.AddSingleton<ReviewQueue>();
        services.AddSingleton<ReviewRuns>();
        services.AddSingleton<ReviewService>();
        services.AddSingleton<ReviewStatusReader>();
        services.AddSingleton<IssuePostingService>();
        services.AddSingleton<ReviewOrchestrator>();
        services.AddSingleton<ReportDataLoader>();
        services.AddSingleton<AgentUsageService>();

        return services;
    }
}
