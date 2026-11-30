using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.RepositoryHosts.AzureDevOps;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CodebaseReviewTool.RepositoryHosts;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers an <see cref="IRepositoryHost"/> for every host that has a section in configuration; Application's
    /// repository host registry collects them. A host without a section is left out, and one with a section is
    /// validated at startup, so a misconfigured section stops the app.
    /// </summary>
    public static IServiceCollection AddRepositoryHosts(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Another host means another block like this one.
        if (configuration.GetSection(DevOpsOptions.SectionName).Exists())
        {
            services.AddOptions<DevOpsOptions>()
                .Bind(configuration.GetSection(DevOpsOptions.SectionName))
                .ValidateDataAnnotations()
                .ValidateOnStart();

            // Checks that the organisation URL is in a recognised form, beyond the data annotations.
            services.AddSingleton<IValidateOptions<DevOpsOptions>, DevOpsOptionsValidator>();

            services.AddSingleton<DevOpsApiVersionCache>();
            services.AddHttpClient(AzureDevOpsRepositoryHost.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30))
                .ConfigurePrimaryHttpMessageHandler(sp => new HttpClientHandler
                {
                    // On-prem Windows auth (NTLM/Kerberos) with the signed-in account instead of a PAT.
                    UseDefaultCredentials = sp.GetRequiredService<IOptions<DevOpsOptions>>().Value.UseDefaultCredentials,
                });

            services.AddSingleton<IRepositoryHost, AzureDevOpsRepositoryHost>();
        }

        return services;
    }
}
