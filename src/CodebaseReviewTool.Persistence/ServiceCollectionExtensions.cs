using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseReviewTool.Persistence;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the database options and the <see cref="IReviewDbContextFactory"/> Application uses. EF Core's
    /// <see cref="ReviewDbContext"/> factory is registered by the presentation layer (Host), which also migrates the
    /// database at startup.
    /// </summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .PostConfigure(o => o.Path = PathExpansion.Expand(o.Path))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IReviewDbContextFactory, ReviewDbContextFactory>();

        return services;
    }
}
