using System.ComponentModel.DataAnnotations;
using CodebaseReviewTool.Infrastructure.Configuration;

namespace CodebaseReviewTool.Host.Settings;

/// <summary>
/// The app's own sections of appsettings.json, with user-secrets, environment variables and the command line layered
/// over it, exactly as the file lays them out. Only Host reads configuration: it checks these settings are filled in,
/// then builds each project's own options from them (<see cref="ProjectOptions"/>). The defaults live here and nowhere
/// else. <c>Kestrel</c>, <c>Logging</c> and <c>AllowedHosts</c> stay framework configuration.
/// </summary>
public sealed class AppSettings
{
    public DatabaseSettings Database { get; set; } = new();

    /// <summary>Null when the section is missing, in which case Claude Code is not added.</summary>
    public ClaudeSettings? Claude { get; set; }

    public GitSettings Git { get; set; } = new();

    /// <summary>Null when the section is missing, in which case Azure DevOps is not added.</summary>
    public DevOpsSettings? DevOps { get; set; }

    public List<RepositorySettings> Repositories { get; set; } = [];

    public ReviewsSettings Reviews { get; set; } = new();

    public TraySettings Tray { get; set; } = new();

    /// <summary>
    /// Binds the settings, expands <c>%ENV%</c> references in the paths and checks they are filled in. A value of the
    /// wrong type (text for a number, say) is reported as a failure with the defaults left in its place.
    /// </summary>
    public static AppSettings Load(IConfiguration configuration, out IReadOnlyList<string> failures)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        AppSettings settings;
        try
        {
            settings = configuration.Get<AppSettings>() ?? new AppSettings();
        }
        catch (InvalidOperationException ex)
        {
            failures = [ex.Message];
            return new AppSettings();
        }

        settings.ExpandPaths();
        _ = settings.Validate(out failures);
        return settings;
    }

    /// <summary>
    /// Checks the settings are filled in: required values are set, nothing is still a placeholder, Host's own timings
    /// are in range, and the parts Host maps across sections agree. False when they are not, with each failure under
    /// its configuration key. Whether the values make sense is each project's own check, once its options are built.
    /// </summary>
    public bool Validate(out IReadOnlyList<string> failures)
    {
        var found = new List<string>();

        AddFailures(Database, "Database", found);
        AddFailures(Git, "Git", found);
        AddFailures(Reviews, "Reviews", found);
        AddFailures(Tray, "Tray", found);

        if (Claude is not null)
        {
            AddFailures(Claude, "Claude", found);

            var models = Claude.Models.Append(Claude.DefaultModel).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var model in Claude.ModelEfforts.Keys.Where(model => !models.Contains(model)))
            {
                found.Add($"Claude:ModelEfforts: '{model}' is not Claude:DefaultModel or one of Claude:Models.");
            }
        }

        if (DevOps is not null)
        {
            AddFailures(DevOps, "DevOps", found);
        }

        if (Repositories.Count == 0)
        {
            found.Add("Repositories must contain at least one entry.");
        }

        for (var i = 0; i < Repositories.Count; i++)
        {
            AddFailures(Repositories[i], $"Repositories:{i}", found);
        }

        failures = found;
        return found.Count == 0;
    }

    private void ExpandPaths()
    {
        Database.Path = PathExpansion.Expand(Database.Path);
        Git.WorktreeRoot = PathExpansion.Expand(Git.WorktreeRoot);

        if (Claude is not null)
        {
            Claude.ExecutablePath = PathExpansion.Expand(Claude.ExecutablePath);
        }

        foreach (var repository in Repositories)
        {
            repository.LocalPath = PathExpansion.Expand(repository.LocalPath);
        }
    }

    /// <summary>
    /// Runs the data annotations of one section (the validator does not descend into nested objects or list items) and
    /// adds each failure under the section's configuration key, such as <c>Repositories:0:LocalPath</c>.
    /// </summary>
    private static void AddFailures(object section, string keyPrefix, List<string> failures)
    {
        var context = new ValidationContext(section, new Dictionary<object, object?> { [ConfirmNotPlaceholderAttribute.KeyPrefixItem] = keyPrefix });
        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(section, context, results, validateAllProperties: true))
        {
            return;
        }

        foreach (var result in results)
        {
            var message = result.ErrorMessage ?? "is invalid.";
            failures.Add(message.StartsWith(keyPrefix + ":", StringComparison.Ordinal) ? message : $"{keyPrefix}:{message}");
        }
    }
}

public sealed class DatabaseSettings
{
    /// <summary>Path of the SQLite file. Environment variables are expanded.</summary>
    [Required(ErrorMessage = "{0} is required.")]
    [ConfirmNotPlaceholder]
    public string Path { get; set; } = string.Empty;
}

public sealed class ClaudeSettings
{
    /// <summary>Used when the section does not set <see cref="UsageRefreshMinutes"/>, or is missing.</summary>
    public const int DefaultUsageRefreshMinutes = 5;

    /// <summary>Full path of claude.exe. Environment variables are expanded.</summary>
    [Required(ErrorMessage = "{0} is required.")]
    [ConfirmNotPlaceholder]
    public string ExecutablePath { get; set; } = string.Empty;

    /// <summary>The model a step uses when it sets none; listed first, ahead of <see cref="Models"/>.</summary>
    [Required(ErrorMessage = "{0} is required.")]
    [ConfirmNotPlaceholder]
    public string DefaultModel { get; set; } = "opus";

    /// <summary>The other models offered per step.</summary>
    public string[] Models { get; set; } = [];

    /// <summary>The effort levels each model accepts, keyed by model name; a model left out takes no effort setting.</summary>
    public Dictionary<string, string[]> ModelEfforts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public int MaxTurns { get; set; } = 50;

    /// <summary>How often the home page's usage bar is refreshed; Host's own setting.</summary>
    [Range(1, 60, ErrorMessage = "{0} must be between {1} and {2}.")]
    public int UsageRefreshMinutes { get; set; } = DefaultUsageRefreshMinutes;

    /// <summary>No default list here: list binding appends to existing items.</summary>
    public List<string> AllowedTools { get; set; } = [];
}

public sealed class GitSettings
{
    /// <summary>git executable; a bare name is resolved through PATH.</summary>
    [Required(ErrorMessage = "{0} is required.")]
    [ConfirmNotPlaceholder]
    public string ExecutablePath { get; set; } = "git";

    /// <summary>Folder under which review worktrees are created. Environment variables are expanded.</summary>
    [Required(ErrorMessage = "{0} is required.")]
    [ConfirmNotPlaceholder]
    public string WorktreeRoot { get; set; } = string.Empty;

    /// <summary>
    /// Days a finished review keeps its worktree while its pull request is still open; Host's own setting. Reviews
    /// still queued or running are never cleaned up.
    /// </summary>
    [Range(0, 3650, ErrorMessage = "{0} must be between {1} and {2}.")]
    public int AutoCleanupAfterDays { get; set; } = 14;

    /// <summary>
    /// Days a finished review keeps its worktree once its pull request has been completed or abandoned; Host's own
    /// setting. 0 removes it on the next clean-up run.
    /// </summary>
    [Range(0, 3650, ErrorMessage = "{0} must be between {1} and {2}.")]
    public int AutoCleanupAfterPullRequestClosedDays { get; set; } = 1;

    public bool FetchBeforeReview { get; set; } = true;

    public int CommandTimeoutMinutes { get; set; } = 10;
}

public sealed class DevOpsSettings
{
    /// <summary>Used when the section does not set <see cref="PollIntervalSeconds"/>, or is missing.</summary>
    public const int DefaultPollIntervalSeconds = 120;

    [Required(ErrorMessage = "{0} is required.")]
    [ConfirmNotPlaceholder]
    public string OrganizationUrl { get; set; } = string.Empty;

    /// <summary>Lives in user-secrets only, and is never displayed or logged.</summary>
    [ConfirmNotPlaceholder]
    public string? Pat { get; set; }

    [ConfirmNotPlaceholder]
    public string? ApiVersion { get; set; }

    public bool UseDefaultCredentials { get; set; }

    /// <summary>How often the open pull requests are polled; Host's own setting.</summary>
    [Range(10, 86400, ErrorMessage = "{0} must be between {1} and {2}.")]
    public int PollIntervalSeconds { get; set; } = DefaultPollIntervalSeconds;
}

/// <summary>One entry of the <c>Repositories</c> array.</summary>
public sealed class RepositorySettings
{
    [Required(ErrorMessage = "{0} is required.")]
    [ConfirmNotPlaceholder]
    public string Key { get; set; } = string.Empty;

    [Required(ErrorMessage = "{0} is required.")]
    [ConfirmNotPlaceholder]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Existing local clone. Environment variables are expanded.</summary>
    [Required(ErrorMessage = "{0} is required.")]
    [ConfirmNotPlaceholder]
    public string LocalPath { get; set; } = string.Empty;
}

public sealed class ReviewsSettings
{
    public int MaxConcurrent { get; set; } = 1;

    public int StepTimeoutMinutes { get; set; } = 20;
}

public sealed class TraySettings
{
    public bool Enabled { get; set; } = true;

    public bool OpenBrowserOnStart { get; set; }
}
