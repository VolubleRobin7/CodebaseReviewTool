using System.Globalization;
using CodebaseReviewTool.Agents.Claude;
using CodebaseReviewTool.Application.Configuration;
using CodebaseReviewTool.Git;
using CodebaseReviewTool.Persistence;
using CodebaseReviewTool.RepositoryHosts.AzureDevOps;
using CodebaseReviewTool.Web;

namespace CodebaseReviewTool.Host.Settings;

/// <summary>
/// Each project's own options, built from <see cref="AppSettings"/> once those are filled in. A project's options know
/// nothing of appsettings.json; this is where its keys, units and defaults are mapped onto them. Claude Code and Azure
/// DevOps are null when their section is missing, and are then not added.
/// </summary>
public sealed record ProjectOptions(
    DatabaseOptions Database,
    ClaudeOptions? Claude,
    GitOptions Git,
    AzureDevOpsOptions? AzureDevOps,
    ApplicationOptions Application,
    WebOptions Web)
{
    /// <summary>Builds every project's options from settings that passed <see cref="AppSettings.Validate"/>.</summary>
    public static ProjectOptions From(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var claude = settings.Claude is { } claudeSettings ? ClaudeFrom(claudeSettings) : null;

        return new ProjectOptions(
            new DatabaseOptions { Path = settings.Database.Path },
            claude,
            new GitOptions
            {
                ExecutablePath = settings.Git.ExecutablePath,
                WorktreeRoot = settings.Git.WorktreeRoot,
                FetchBeforeReview = settings.Git.FetchBeforeReview,
                CommandTimeout = TimeSpan.FromMinutes(settings.Git.CommandTimeoutMinutes),
            },
            settings.DevOps is { } devOps
                ? new AzureDevOpsOptions
                {
                    OrganizationUrl = devOps.OrganizationUrl,
                    Pat = devOps.Pat,
                    UseDefaultCredentials = devOps.UseDefaultCredentials,
                    ApiVersion = devOps.ApiVersion,
                }
                : null,
            new ApplicationOptions
            {
                MaxConcurrentReviews = settings.Reviews.MaxConcurrent,
                DefaultStepTimeout = TimeSpan.FromMinutes(settings.Reviews.StepTimeoutMinutes),
                Repositories = [.. settings.Repositories.Select(r => new RepositoryOptions(r.Key, r.DisplayName, r.LocalPath))],
            },
            new WebOptions
            {
                EnvironmentRows = EnvironmentRows(settings, claude),
                DefaultStepTimeout = TimeSpan.FromMinutes(settings.Reviews.StepTimeoutMinutes),
            });
    }

    /// <summary>
    /// Runs every project's own check of its options, so that all their failures are reported together. False when
    /// any fails, with each failure under the settings section its options came from, such as
    /// <c>Claude: MaxTurns must be between 1 and 1000.</c>
    /// </summary>
    public bool Validate(out IReadOnlyList<string> failures)
    {
        var found = new List<string>();

        Add("Database", Database.Validate(out var database), database);
        if (Claude is not null)
        {
            Add("Claude", Claude.Validate(out var claude), claude);
        }

        Add("Git", Git.Validate(out var git), git);
        if (AzureDevOps is not null)
        {
            Add("DevOps", AzureDevOps.Validate(out var azureDevOps), azureDevOps);
        }

        Add("Reviews and Repositories", Application.Validate(out var application), application);
        Add("Reviews", Web.Validate(out var web), web);

        failures = found;
        return found.Count == 0;

        void Add(string section, bool valid, IReadOnlyList<string> sectionFailures)
        {
            if (!valid)
            {
                found.AddRange(sectionFailures.Select(failure => $"{section}: {failure}"));
            }
        }
    }

    /// <summary>
    /// <c>Claude:DefaultModel</c> first, then <c>Claude:Models</c> without it, each with its levels from
    /// <c>Claude:ModelEfforts</c>.
    /// </summary>
    private static ClaudeOptions ClaudeFrom(ClaudeSettings settings) => new()
    {
        ExecutablePath = settings.ExecutablePath,
        Models =
        [
            .. settings.Models
                .Prepend(settings.DefaultModel)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(name => new ClaudeModel(name, EffortsFor(settings, name))),
        ],
        MaxTurns = settings.MaxTurns,
        AllowedTools = [.. settings.AllowedTools],
    };

    private static string[] EffortsFor(ClaudeSettings settings, string model) =>
        settings.ModelEfforts.FirstOrDefault(e => e.Key.Equals(model, StringComparison.OrdinalIgnoreCase)).Value ?? [];

    /// <summary>
    /// The Configuration page's Environment rows, in display order: every setting, grouped by section. The Claude and
    /// DevOps rows are left out when their section is missing. Never includes a secret's value: the PAT row only says
    /// whether one is set.
    /// </summary>
    private static OrderedDictionary<string, string> EnvironmentRows(AppSettings settings, ClaudeOptions? claude)
    {
        var rows = new OrderedDictionary<string, string>
        {
            ["Database"] = settings.Database.Path,
        };

        if (settings.Claude is { } claudeSettings && claude is not null)
        {
            rows["Claude executable"] = claudeSettings.ExecutablePath;
            rows["Claude default model"] = claudeSettings.DefaultModel;
            rows["Claude models"] = ModelsText(claude);
            rows["Claude max turns"] = Number(claudeSettings.MaxTurns);
            rows["Claude usage refresh"] = $"every {Count(claudeSettings.UsageRefreshMinutes, "minute")}";
            rows["Claude allowed tools"] = string.Join(" ", claudeSettings.AllowedTools);
        }

        var git = settings.Git;
        rows["Git executable"] = git.ExecutablePath;
        rows["Worktree root"] = git.WorktreeRoot;
        rows["Worktree auto-cleanup (PR open)"] = $"{Count(git.AutoCleanupAfterDays, "day")} after the review finishes";
        rows["Worktree auto-cleanup (PR closed)"] =
            $"{Count(git.AutoCleanupAfterPullRequestClosedDays, "day")} after the PR is completed or abandoned";
        rows["Fetch before review"] = YesNo(git.FetchBeforeReview);

        rows["Repository hosts"] = settings.DevOps is null ? "none" : "Azure DevOps";
        if (settings.DevOps is { } devOps)
        {
            rows["DevOps organisation URL"] = devOps.OrganizationUrl;
            rows["DevOps poll interval"] = Count(devOps.PollIntervalSeconds, "second");
            rows["DevOps auth mode"] = devOps.UseDefaultCredentials ? "Windows" : "PAT";
            rows["DevOps PAT"] = string.IsNullOrEmpty(devOps.Pat) ? "not set" : "set";
            rows["DevOps API version"] = string.IsNullOrWhiteSpace(devOps.ApiVersion)
                ? "auto-detect (run the Azure DevOps check)"
                : devOps.ApiVersion.Trim();
        }

        rows["Max concurrent reviews"] = Number(settings.Reviews.MaxConcurrent);
        rows["Step timeout"] = $"{Count(settings.Reviews.StepTimeoutMinutes, "minute")}, unless the step sets its own";
        rows["Tray enabled"] = YesNo(settings.Tray.Enabled);
        rows["Open browser on start"] = YesNo(settings.Tray.OpenBrowserOnStart);

        return rows;
    }

    // "opus (default; effort low to max), haiku (no effort setting)".
    private static string ModelsText(ClaudeOptions claude) => string.Join(", ", claude.Models.Select((model, index) =>
    {
        var notes = new List<string>();
        if (index == 0)
        {
            notes.Add("default");
        }

        var efforts = ClaudeOptions.EffortLevels.Where(level => model.Efforts.Contains(level, StringComparer.OrdinalIgnoreCase)).ToList();
        notes.Add(efforts.Count == 0 ? "no effort setting" : $"effort {efforts[0]} to {efforts[^1]}");
        return $"{model.Name} ({string.Join("; ", notes)})";
    }));

    // "1 minute", "5 minutes".
    private static string Count(int count, string unit) => count == 1 ? $"1 {unit}" : $"{Number(count)} {unit}s";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string YesNo(bool value) => value ? "Yes" : "No";
}
