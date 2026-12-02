using CodebaseReviewTool.Agents;
using CodebaseReviewTool.Api;
using CodebaseReviewTool.Application;
using CodebaseReviewTool.Application.Configuration;
using CodebaseReviewTool.Git;
using CodebaseReviewTool.Host.Hosting;
using CodebaseReviewTool.Host.Settings;
using CodebaseReviewTool.Host.Tray;
using CodebaseReviewTool.Persistence;
using CodebaseReviewTool.RepositoryHosts;
using CodebaseReviewTool.Web;
using CodebaseReviewTool.Web.Components;
using Microsoft.EntityFrameworkCore;

namespace CodebaseReviewTool.Host;

/// <summary>
/// The entry point: reads configuration, makes sure only one instance runs, builds the application and hands it to
/// <see cref="AppRunner"/> in tray mode (the default) or console mode (<c>Tray:Enabled=false</c> or
/// <c>--console</c>, which is how it runs during development).
/// </summary>
public sealed class Program
{
    private const string ConsoleSwitch = "--console";

    private Program()
    {
    }

    [STAThread]
    public static int Main(string[] args)
    {
        var useConsole = args.Any(a => string.Equals(a, ConsoleSwitch, StringComparison.OrdinalIgnoreCase));
        var hostArgs = args.Where(a => !string.Equals(a, ConsoleSwitch, StringComparison.OrdinalIgnoreCase)).ToArray();

        // The content root is the exe's folder, not the current directory, so appsettings.json is found however the
        // exe is started (from the Startup folder, Explorer or another directory).
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = hostArgs,
            ContentRootPath = AppContext.BaseDirectory,
        });

        // Configuration is appsettings.json beside the exe, environment variables and the command line. In the
        // Development environment (Visual Studio, dotnet run) user-secrets are layered in as well, so a development
        // copy can run beside an installed one with its own values. Only Host reads it.
        var settings = AppSettings.Load(builder.Configuration, out var failures);
        var useTray = settings.Tray.Enabled && !useConsole;
        if (!useTray)
        {
            ConsoleWindow.Ensure();
        }

        var url = AppUrl.FromConfiguration(builder.Configuration);
        using var instance = SingleInstance.TryAcquire(url);
        if (instance is null)
        {
            // Another instance owns this port and its database; show its UI instead of starting a second host.
            Console.WriteLine($"Codebase Review Tool is already running; opening {url}");
            Browser.TryOpen(url);
            return 0;
        }

        // Each project's options are built only from settings that are filled in, and each project then checks its
        // own. Every failure found is reported together.
        var options = failures.Count == 0 ? ProjectOptions.From(settings) : null;
        if (options is null || !options.Validate(out failures))
        {
            return AppRunner.ReportStartupFailures(failures, useTray);
        }

        var app = Build(builder, settings, options);
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            if (settings.Tray.OpenBrowserOnStart)
            {
                Browser.TryOpen(AppUrl.FromServer(app));
            }
        });

        return useTray ? AppRunner.RunWithTray(app) : AppRunner.RunWithConsole(app);
    }

    private static WebApplication Build(WebApplicationBuilder builder, AppSettings settings, ProjectOptions options)
    {
        // Serve static web assets (blazor.web.js, scoped CSS) from the build output in every environment, not only
        // Development, so the exe works when started from bin as Production. No effect on published output.
        builder.WebHost.UseStaticWebAssets();

        // Host's own services read the settings directly; every other project gets only its own options.
        builder.Services.AddSingleton(settings);

        builder.Services.AddPersistence(options.Database);
        builder.Services.AddDbContextFactory<ReviewDbContext>(
            dbOptions => dbOptions.UseSqlite(ReviewDatabase.ConnectionString(options.Database.Path)));

        // A tool or host whose section is missing is not added; the registries report it if none is.
        if (options.Claude is not null)
        {
            builder.Services.AddClaudeCode(options.Claude);
        }

        builder.Services.AddGit(options.Git);

        if (options.AzureDevOps is not null)
        {
            builder.Services.AddAzureDevOps(options.AzureDevOps);
        }

        builder.Services.AddApplication(options.Application);
        builder.Services.AddWeb(options.Web);
        builder.Services.AddSingleton<IStartupShortcut, StartupShortcut>();

        // Hosted services start in registration order. The initializer runs before Kestrel listens (resolves
        // repositories, migrates and seeds), so the services registered after it always find the registry filled and
        // the schema current. The queue recovers the previous run's reviews in its own start, also before Kestrel
        // listens.
        builder.Services.AddHostedService<StartupInitializer>();
        builder.Services.AddHostedService<DevOpsPollService>();
        builder.Services.AddHostedService<ReviewQueueService>();
        builder.Services.AddHostedService<WorktreeCleanupService>();
        builder.Services.AddHostedService<AgentUsageRefreshService>();

        var app = builder.Build();

        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Error", createScopeForErrors: true);
        }
        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        app.UseAntiforgery();

        app.MapStaticAssets();
        app.MapHealthApi();
        app.MapReportApi();
        app.MapReviewApi();
        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode();

        return app;
    }
}
