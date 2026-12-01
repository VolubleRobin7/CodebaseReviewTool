using CodebaseReviewTool.Domain.Entities;

namespace CodebaseReviewTool.Application.Reviews;

/// <summary>The name of a review's worktree folder, which source control files under the repository's key.</summary>
public static class ReviewWorktreeName
{
    /// <summary>
    /// <c>pr-&lt;pull request id&gt;-r&lt;review id&gt;</c>: the pull request makes it readable on disk and the review id
    /// makes it unique, since a pull request can be reviewed more than once.
    /// </summary>
    public static string For(Review review)
    {
        ArgumentNullException.ThrowIfNull(review);
        return $"pr-{review.PullRequestId}-r{review.Id}";
    }
}
