namespace CodebaseReviewTool.Application.Common.Models;

/// <summary>A worktree created for one review.</summary>
/// <param name="Path">Full path of the worktree directory.</param>
/// <param name="MergeBaseCommit">The merge base of the source commit and the remote-tracking target branch.</param>
public sealed record WorktreeInfo(string Path, string MergeBaseCommit);
