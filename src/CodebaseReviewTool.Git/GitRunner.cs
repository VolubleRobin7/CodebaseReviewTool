using CodebaseReviewTool.Infrastructure.Processes;

namespace CodebaseReviewTool.Git;

/// <summary>Runs <c>git &lt;args&gt;</c> in a directory through <see cref="IProcessRunner"/>, using <see cref="GitOptions.ExecutablePath"/>.</summary>
public sealed class GitRunner(IProcessRunner processRunner, GitOptions options)
{
    /// <summary>Default for short metadata commands. Long-running ones (fetch, worktree add) pass their own.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(2);

    private readonly IProcessRunner _processRunner = processRunner;
    private readonly GitOptions _options = options;

    public string ExecutablePath => _options.ExecutablePath;

    public Task<ProcessResult> RunAsync(
        string? workingDirectory,
        IEnumerable<string> arguments,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var request = new ProcessRequest(_options.ExecutablePath, [.. arguments], workingDirectory, Timeout: timeout ?? DefaultTimeout);
        return _processRunner.RunAsync(request, cancellationToken);
    }
}
