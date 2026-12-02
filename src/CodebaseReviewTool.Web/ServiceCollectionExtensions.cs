namespace CodebaseReviewTool.Web;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <paramref name="options"/> and the Razor components with interactive server rendering. The caller
    /// validates the options first (<see cref="WebOptions.Validate"/>) and maps the components.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> is not valid; the message lists every failure.
    /// </exception>
    public static IServiceCollection AddWeb(this IServiceCollection services, WebOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Validate(out var failures))
        {
            throw new ArgumentException(
                $"{nameof(WebOptions)} is not valid: {string.Join(" ", failures)}", nameof(options));
        }

        services.AddSingleton(options);
        services.AddRazorComponents()
            .AddInteractiveServerComponents();

        return services;
    }
}
