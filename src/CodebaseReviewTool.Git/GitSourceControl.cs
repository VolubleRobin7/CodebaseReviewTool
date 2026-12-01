using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using CodebaseReviewTool.Application.Common.Interfaces;
using CodebaseReviewTool.Application.Common.Models;
using CodebaseReviewTool.Infrastructure.Processes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseReviewTool.Git;

/// <summary>
/// <see cref="ISourceControl"/> on git. Lists the configured clones and their remotes, checks that git and the clones
/// are usable, and creates and removes the worktree each review runs in. Each call is given everything it acts on.
/// Worktrees live under <c>Git:WorktreeRoot</c> as <c>&lt;repositoryKey&gt;/&lt;worktreeName&gt;</c>.
/// Every review git command runs with <c>Git:CommandTimeoutMinutes</c> and is logged with its elapsed time.
/// </summary>
public sealed class GitSourceControl(
    GitRunner gitRunner,
    IOptions<GitOptions> options,
    IOptions<RepositoriesOptions> repositories,
    ILogger<GitSourceControl> logger) : ISourceControl
{
    private const string _headsPrefix = "refs/heads/";

    // Health checks are quick metadata commands; a minute is generous and keeps the Configuration page responsive.
    private static readonly TimeSpan _healthCheckTimeout = TimeSpan.FromSeconds(60);

    private readonly GitRunner _gitRunner = gitRunner;
    private readonly GitOptions _options = options.Value;
    private readonly ILogger<GitSourceControl> _logger = logger;

    // TODO (options rework): the Repositories section belongs to Application, which should read it itself and only ask
    // git to check each clone and list its remotes. Until it moves, git reads it and hands the clones over here.
    private readonly IReadOnlyList<ConfiguredClone> _clones = [.. repositories.Value.Items.Select(item => new ConfiguredClone(
        item.Key,
        item.DisplayName,
        item.LocalPath))];

    private TimeSpan CommandTimeout => TimeSpan.FromMinutes(_options.CommandTimeoutMinutes);

    IReadOnlyList<ConfiguredClone> ISourceControl.ConfiguredClones => _clones;

    async Task<ServiceResult<IReadOnlyList<CloneRemote>>> ISourceControl.ListRemotesAsync(string localPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);

        var result = await _gitRunner.RunAsync(localPath, ["remote", "-v"], cancellationToken: cancellationToken);
        if (!result.Succeeded)
        {
            return ServiceResult<IReadOnlyList<CloneRemote>>.Failure(
                $"'{localPath}' is not a git repository ({FirstLine(result.StandardError)}).");
        }

        // Two lines per remote, "<name>\t<url> (fetch)" and the same with "(push)"; the fetch URL is the one read from.
        const string fetchSuffix = " (fetch)";
        var remotes = new List<CloneRemote>();
        foreach (var line in result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tab = line.IndexOf('\t', StringComparison.Ordinal);
            if (tab <= 0 || !line.EndsWith(fetchSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            // Redacted so a token embedded in an https remote never reaches the UI or a startup message.
            var url = line[(tab + 1)..^fetchSuffix.Length].Trim();
            remotes.Add(new CloneRemote(line[..tab], RemoveCredentials(url)));
        }

        return ServiceResult<IReadOnlyList<CloneRemote>>.Success(remotes);
    }

    bool ISourceControl.TryGetWorktreePath(string repositoryKey, string worktreeName, [NotNullWhen(true)] out string? worktreePath)
    {
        var path = GetWorktreePath(repositoryKey, worktreeName);
        worktreePath = Directory.Exists(path) ? path : null;
        return worktreePath is not null;
    }

    bool ISourceControl.WorktreeExists(string worktreePath) =>
        !string.IsNullOrWhiteSpace(worktreePath) && Directory.Exists(worktreePath);

    async Task<ServiceResult<WorktreeInfo>> ISourceControl.CreateWorktreeAsync(
        string repositoryKey,
        string localPath,
        string remoteName,
        string worktreeName,
        string sourceCommit,
        string targetBranch,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(remoteName);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceCommit);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetBranch);

        // Worked out (and the names checked) before git runs, so a bad name fails without touching the clone.
        var path = GetWorktreePath(repositoryKey, worktreeName);

        if (_options.FetchBeforeReview)
        {
            var fetch = await RunAsync(localPath, ["fetch", remoteName], cancellationToken);
            if (!fetch.Succeeded)
            {
                return ServiceResult<WorktreeInfo>.Failure($"git fetch {remoteName} failed: {Describe(fetch)}");
            }
        }

        var exists = await RunAsync(localPath, ["cat-file", "-e", $"{sourceCommit}^{{commit}}"], cancellationToken);
        if (!exists.Succeeded)
        {
            return ServiceResult<WorktreeInfo>.Failure(_options.FetchBeforeReview
                ? $"The source commit {sourceCommit} is not in the clone at '{localPath}' after fetching {remoteName}."
                : $"The source commit {sourceCommit} is not in the clone at '{localPath}' (Git:FetchBeforeReview is off).");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        if (Directory.Exists(path))
        {
            // Left behind by a run that stopped part-way; clear it so the add below can reuse the name.
            _logger.LogWarning("Worktree path {Path} already exists; removing it before adding the worktree", path);
            await RemoveWorktreeAsync(localPath, path, cancellationToken);
        }

        string[] add = ["worktree", "add", "--detach", path, sourceCommit];
        var added = await RunAsync(localPath, add, cancellationToken);
        if (!added.Succeeded)
        {
            // A stale registration (directory deleted by hand, worktree still registered) also blocks the add.
            await RemoveWorktreeAsync(localPath, path, cancellationToken);
            added = await RunAsync(localPath, add, cancellationToken);
            if (!added.Succeeded)
            {
                return ServiceResult<WorktreeInfo>.Failure($"git worktree add failed for '{path}': {Describe(added)}");
            }
        }

        try
        {
            var branch = targetBranch.StartsWith(_headsPrefix, StringComparison.Ordinal) ? targetBranch[_headsPrefix.Length..] : targetBranch;
            var trackingBranch = $"{remoteName}/{branch}";

            var tracking = await RunAsync(
                localPath, ["rev-parse", "--verify", "--quiet", $"refs/remotes/{trackingBranch}^{{commit}}"], cancellationToken);
            if (!tracking.Succeeded)
            {
                return await RemoveIncompleteAsync(
                    localPath,
                    path,
                    $"The remote-tracking branch {trackingBranch} (the pull request's target) does not exist in '{localPath}'.");
            }

            var mergeBase = await RunAsync(localPath, ["merge-base", trackingBranch, sourceCommit], cancellationToken);
            if (!mergeBase.Succeeded)
            {
                return await RemoveIncompleteAsync(
                    localPath, path, $"git merge-base {trackingBranch} {sourceCommit} failed: {Describe(mergeBase)}");
            }

            return ServiceResult<WorktreeInfo>.Success(new WorktreeInfo(path, mergeBase.StandardOutput.Trim()));
        }
        catch (Exception)
        {
            // Stopped part-way (cancelled, say): removed for the same reason as in RemoveIncompleteAsync.
            await RemoveWorktreeAsync(localPath, path, CancellationToken.None);
            throw;
        }
    }

    async Task<ServiceResult<string>> ISourceControl.HealthCheckAsync(CancellationToken cancellationToken)
    {
        var result = await RunCheckAsync(null, ["--version"], cancellationToken);
        return result switch
        {
            { Error: { } error } => ServiceResult<string>.Failure(error),
            { Process.Succeeded: true } => ServiceResult<string>.Success(result.Process.StandardOutput.Trim()),
            _ => ServiceResult<string>.Failure($"{_gitRunner.ExecutablePath} --version failed: {Describe(result.Process!)}"),
        };
    }

    async Task<ServiceResult<string>> ISourceControl.RepositoryHealthCheckAsync(string localPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);

        var result = await RunCheckAsync(localPath, ["rev-parse", "--is-inside-work-tree"], cancellationToken);
        return result switch
        {
            { Error: { } error } => ServiceResult<string>.Failure(error),
            { Process: { Succeeded: true } process } when process.StandardOutput.Trim() == "true" =>
                ServiceResult<string>.Success("Git work tree"),
            _ => ServiceResult<string>.Failure($"'{localPath}' is not a git work tree: {Describe(result.Process!)}"),
        };
    }

    Task<ServiceResult<string>> ISourceControl.RemoveWorktreeAsync(
        string localPath,
        string worktreePath,
        CancellationToken cancellationToken) =>
        RemoveWorktreeAsync(localPath, worktreePath, cancellationToken);

    /// <summary>
    /// Removes a password or token embedded in an http(s) URL (<c>https://user:secret@host/...</c> becomes
    /// <c>https://user@host/...</c>) so the URL is safe to display or log.
    /// </summary>
    private static string RemoveCredentials(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.UserInfo.Contains(':'))
        {
            return url;
        }

        var builder = new UriBuilder(uri) { Password = string.Empty };
        return builder.Uri.GetComponents(UriComponents.AbsoluteUri, UriFormat.UriEscaped);
    }

    /// <summary>
    /// Removes a worktree that was added but could not be finished and returns <paramref name="error"/> as the failure.
    /// The caller only records a worktree that is complete, so one left behind would never be cleaned up.
    /// </summary>
    private async Task<ServiceResult<WorktreeInfo>> RemoveIncompleteAsync(string localPath, string path, string error)
    {
        await RemoveWorktreeAsync(localPath, path, CancellationToken.None);
        return ServiceResult<WorktreeInfo>.Failure(error);
    }

    /// <summary>
    /// Runs one health-check command with <see cref="_healthCheckTimeout"/>. Returns the process result, or the reason
    /// git could not be started at all (a wrong <c>Git:ExecutablePath</c>, say), so a check never throws.
    /// </summary>
    private async Task<(ProcessResult? Process, string? Error)> RunCheckAsync(
        string? workingDirectory,
        string[] arguments,
        CancellationToken cancellationToken)
    {
        try
        {
            return (await _gitRunner.RunAsync(workingDirectory, arguments, _healthCheckTimeout, cancellationToken), null);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return (null, $"Could not run '{_gitRunner.ExecutablePath}': {ex.Message}");
        }
    }

    /// <summary>
    /// <c>&lt;Git:WorktreeRoot&gt;/&lt;repositoryKey&gt;/&lt;worktreeName&gt;</c>. Both names must be single folder names,
    /// so a worktree can never land outside its repository's folder.
    /// </summary>
    private string GetWorktreePath(string repositoryKey, string worktreeName)
    {
        ThrowIfNotFolderName(repositoryKey);
        ThrowIfNotFolderName(worktreeName);
        return Path.GetFullPath(Path.Combine(_options.WorktreeRoot, repositoryKey, worktreeName));
    }

    private static void ThrowIfNotFolderName(string name, [CallerArgumentExpression(nameof(name))] string? parameterName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, parameterName);
        if (name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException($"'{name}' is not a single folder name.", parameterName);
        }
    }

    /// <summary>
    /// Removes the worktree and prunes the clone's worktree list. When git cannot remove the directory (locked files,
    /// paths too long for git) it is deleted directly, provided it lies under <c>Git:WorktreeRoot</c>.
    /// </summary>
    /// <remarks>
    /// git locks a worktree while <c>worktree add</c> runs, and the lock stays if the add is killed part-way. A locked
    /// worktree needs <c>--force</c> twice to be removed, and prune skips it, so a missing one is unlocked first.
    /// </remarks>
    private async Task<ServiceResult<string>> RemoveWorktreeAsync(
        string localPath,
        string worktreePath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(worktreePath);

        string[] prune = ["worktree", "prune"];

        if (!Directory.Exists(worktreePath))
        {
            await RunAsync(localPath, ["worktree", "unlock", worktreePath], cancellationToken);
            await RunAsync(localPath, prune, cancellationToken);
            return ServiceResult<string>.Success("The folder was already gone; pruned the worktree list.");
        }

        var removed = await RunAsync(
            localPath, ["worktree", "remove", "--force", "--force", worktreePath], cancellationToken);
        await RunAsync(localPath, prune, cancellationToken);

        if (!Directory.Exists(worktreePath))
        {
            return ServiceResult<string>.Success("Removed with git worktree remove.");
        }

        var gitError = removed.Succeeded ? "git reported success but the folder remains" : Describe(removed);
        if (!IsUnderWorktreeRoot(worktreePath))
        {
            return ServiceResult<string>.Failure(
                $"git worktree remove failed ({gitError}) and '{worktreePath}' is outside Git:WorktreeRoot, so it is not deleted directly.");
        }

        try
        {
            DeleteDirectory(worktreePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Deleting {Path} after git worktree remove failed also failed: {Error}", worktreePath, ex.Message);
            return ServiceResult<string>.Failure($"git worktree remove failed ({gitError}); deleting the folder failed: {ex.Message}");
        }

        await RunAsync(localPath, ["worktree", "unlock", worktreePath], cancellationToken);
        await RunAsync(localPath, prune, cancellationToken);
        return ServiceResult<string>.Success($"git worktree remove failed ({gitError}); deleted the folder and pruned instead.");
    }

    private async Task<ProcessResult> RunAsync(string workingDirectory, string[] arguments, CancellationToken cancellationToken)
    {
        var result = await _gitRunner.RunAsync(workingDirectory, arguments, CommandTimeout, cancellationToken);
        var command = string.Join(' ', arguments);

        _logger.LogInformation(
            "git {Command} in {WorkingDirectory}: exit code {ExitCode} in {ElapsedMs} ms",
            command, workingDirectory, result.ExitCode, (long)result.Duration.TotalMilliseconds);

        if (!result.Succeeded)
        {
            _logger.LogWarning("git {Command} in {WorkingDirectory} failed: {Error}", command, workingDirectory, Describe(result));
        }

        return result;
    }

    private bool IsUnderWorktreeRoot(string path)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(_options.WorktreeRoot)) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Deletes a directory tree, first clearing the read-only attribute git sets on pack and object files.</summary>
    private static void DeleteDirectory(string path)
    {
        var directory = new DirectoryInfo(path);
        var entries = directory.EnumerateFileSystemInfos("*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = true,
        });

        foreach (var entry in entries.Append(directory))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
            {
                entry.Attributes &= ~FileAttributes.ReadOnly;
            }
        }

        directory.Delete(recursive: true);
    }

    private static string Describe(ProcessResult result)
    {
        if (result.TimedOut)
        {
            return $"timed out after {result.Duration.TotalMinutes:0.#} minutes";
        }

        var error = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
        return string.IsNullOrWhiteSpace(error) ? $"exit code {result.ExitCode}" : $"exit code {result.ExitCode}: {error.Trim()}";
    }

    private static string FirstLine(string text)
    {
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return string.IsNullOrEmpty(line) ? "no error output" : line;
    }
}
