namespace CodebaseReviewTool.Application.Common.Models;

/// <summary>A comment thread to create on a pull request.</summary>
/// <param name="Content">The comment's text, in markdown.</param>
/// <param name="FilePath">
/// The file to anchor the thread to, relative to the repository root (either slash); null or empty for a thread on the
/// pull request as a whole.
/// </param>
/// <param name="Line">The 1-based line in the file's latest version to anchor to; null for the whole file.</param>
public sealed record NewCommentThread(string Content, string? FilePath, int? Line);

/// <summary>A comment thread the host created.</summary>
/// <param name="Id">
/// The host's id for the thread, as text because hosts differ: a number on Azure DevOps and GitHub, a hex string on
/// GitLab.
/// </param>
/// <param name="IsAnchored">
/// True when the thread is anchored to its file; false when it had no file, or the host refused the anchor and it was
/// posted on the pull request as a whole.
/// </param>
/// <param name="WebUrl">The page a person opens to see the thread, in the host's own URL form.</param>
public sealed record PostedCommentThreadResult(string Id, bool IsAnchored, string WebUrl);

/// <summary>A comment thread on a pull request, as the host lists it.</summary>
/// <param name="Id">The host's id for the thread, as text (see <see cref="PostedCommentThreadResult.Id"/>).</param>
/// <param name="FilePath">The file the thread is anchored to, relative to the repository root; null for the pull request as a whole.</param>
/// <param name="Line">The 1-based line the thread is anchored to; null when it is not on a line.</param>
/// <param name="IsResolved">True once the thread has been resolved (fixed, closed, won't fix and so on); false while it is open.</param>
/// <param name="Comments">The thread's comments, oldest first; the first is the one that started it.</param>
public sealed record CommentThread(string Id, string? FilePath, int? Line, bool IsResolved, IReadOnlyList<ThreadComment> Comments);

/// <summary>One comment in a <see cref="CommentThread"/>.</summary>
/// <param name="Id">The host's id for the comment, as text; unique within its thread at least.</param>
/// <param name="Content">The comment's text, in markdown.</param>
/// <param name="AuthorName">Who wrote it; empty when the host does not say.</param>
/// <param name="CreatedAt">When it was written (UTC).</param>
public sealed record ThreadComment(string Id, string Content, string AuthorName, DateTime CreatedAt);
