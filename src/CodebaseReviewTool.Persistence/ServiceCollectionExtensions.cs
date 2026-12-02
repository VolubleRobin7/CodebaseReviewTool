using CodebaseReviewTool.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseReviewTool.Persistence;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <paramref name="options"/> and the <see cref="IReviewDbContextFactory"/> Application uses. EF Core's
    /// <see cref="ReviewDbContext"/> factory is registered by the presentation layer (Host) from the same options, and
    /// Host also migrates the database at startup. The caller validates the options first
    /// (<see cref="DatabaseOptions.Validate"/>).
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> is not valid; the message lists every failure.
    /// </exception>
    public static IServiceCollection AddPersistence(this IServiceCollection services, DatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Validate(out var failures))
        {
            throw new ArgumentException(
                $"{nameof(DatabaseOptions)} is not valid: {string.Join(" ", failures)}", nameof(options));
        }

        services.AddSingleton(options);
        services.AddSingleton<IReviewDbContextFactory, ReviewDbContextFactory>();

        return services;
    }
}
