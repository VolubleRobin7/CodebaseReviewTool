namespace CodebaseReviewTool.Agents.Claude;

/// <summary>
/// What Claude Code needs to run.
/// Built by the caller, which checks it with <see cref="Validate"/> first; <c>AddClaudeCode</c> checks it again
/// and throws an <see cref="ArgumentException"/> when it is not valid.
/// </summary>
public sealed class ClaudeOptions
{
    /// <summary>The levels <c>claude --effort</c> accepts, lowest first.</summary>
    public static IReadOnlyList<string> EffortLevels { get; } = ["low", "medium", "high", "xhigh", "max"];

    /// <summary>Full path of claude.exe.</summary>
    public required string ExecutablePath { get; init; }

    /// <summary>
    /// The models a step can run on, each with the effort levels it accepts. The first is the default, used by a step
    /// that sets no model of its own.
    /// </summary>
    public required IReadOnlyList<ClaudeModel> Models { get; init; }

    /// <summary>Passed to <c>--max-turns</c> on every run.</summary>
    public required int MaxTurns { get; init; }

    /// <summary>Passed to <c>--allowedTools</c> on every run.</summary>
    public required IReadOnlyList<string> AllowedTools { get; init; }

    /// <summary>
    /// Checks that the values make sense together. False when they do not, with each of <paramref name="failures"/>
    /// naming the property it is about; true, with none, when they do.
    /// </summary>
    public bool Validate(out IReadOnlyList<string> failures)
    {
        var found = new List<string>();

        if (!File.Exists(ExecutablePath))
        {
            found.Add($"ExecutablePath: file not found: '{ExecutablePath}'.");
        }

        if (Models.Count == 0)
        {
            found.Add("Models must list at least one model.");
        }

        foreach (var model in Models)
        {
            if (string.IsNullOrWhiteSpace(model.Name))
            {
                found.Add("Models: every model needs a name.");
                continue;
            }

            foreach (var effort in model.Efforts.Where(e => !EffortLevels.Contains(e, StringComparer.OrdinalIgnoreCase)))
            {
                found.Add($"Models: '{model.Name}' has the effort '{effort}', which is not one of {string.Join(", ", EffortLevels)}.");
            }

            foreach (var repeated in model.Efforts.GroupBy(e => e, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                found.Add($"Models: '{model.Name}' lists the effort '{repeated.Key}' more than once.");
            }
        }

        foreach (var repeated in Models
            .Where(m => !string.IsNullOrWhiteSpace(m.Name))
            .GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1))
        {
            found.Add($"Models lists '{repeated.Key}' more than once.");
        }

        if (MaxTurns is < 1 or > 1000)
        {
            found.Add("MaxTurns must be between 1 and 1000.");
        }

        if (AllowedTools.Count == 0)
        {
            found.Add("AllowedTools must list at least one tool.");
        }
        else if (AllowedTools.Any(string.IsNullOrWhiteSpace))
        {
            found.Add("AllowedTools must not contain an empty entry.");
        }

        failures = found;
        return found.Count == 0;
    }
}

/// <summary>One model a step can run on.</summary>
/// <param name="Name">The name passed to <c>--model</c>, such as <c>opus</c>.</param>
/// <param name="Efforts">
/// The levels <c>--effort</c> takes for this model, from <see cref="ClaudeOptions.EffortLevels"/>; empty when the model
/// takes no effort setting.
/// </param>
public sealed record ClaudeModel(string Name, IReadOnlyList<string> Efforts);
