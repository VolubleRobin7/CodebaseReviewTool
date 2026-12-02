using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.RepositoryHosts.AzureDevOps;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseReviewTool.RepositoryHosts;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers Azure DevOps as an <see cref="IRepositoryHost"/>, which Application's repository host registry
    /// collects. The caller decides whether it is added at all, and validates the options first
    /// (<see cref="AzureDevOpsOptions.Validate"/>). Another host gets a method like this one.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> is not valid; the message lists every failure.
    /// </exception>
    public static IServiceCollection AddAzureDevOps(this IServiceCollection services, AzureDevOpsOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Validate(out var failures))
        {
            throw new ArgumentException(
                $"{nameof(AzureDevOpsOptions)} is not valid: {string.Join(" ", failures)}", nameof(options));
        }

        services.AddSingleton(options);
        services.AddSingleton<DevOpsApiVersionCache>();
        services.AddHttpClient(AzureDevOpsRepositoryHost.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                // On-prem Windows auth (NTLM/Kerberos) with the signed-in account instead of a PAT.
                UseDefaultCredentials = options.UseDefaultCredentials,
            });

        services.AddSingleton<IRepositoryHost, AzureDevOpsRepositoryHost>();

        return services;
    }
}
