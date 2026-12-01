using System.ComponentModel.DataAnnotations;
using CodebaseReviewTool.Infrastructure.Configuration;

namespace CodebaseReviewTool.Git;

/// <summary>One entry of the <c>Repositories</c> array. Validated by <see cref="RepositoriesOptionsValidator"/>.</summary>
public sealed class RepositoryOptions
{
    /// <summary>
    /// The repository's stable id: cached pull requests and reviews are stored under it, its worktrees are filed under
    /// it and the API takes it. Lowercase letters and digits with single hyphens between them, unique across the
    /// entries. Changing it later leaves the existing reviews and worktrees under the old key.
    /// </summary>
    [Required(ErrorMessage = "Key is required.")]
    [ConfirmNotPlaceholder]
    [RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$", ErrorMessage = "Key must be lowercase letters and digits, with single hyphens between them (such as 'my-repo').")]
    public string Key { get; set; } = string.Empty;

    [Required(ErrorMessage = "DisplayName is required.")]
    [ConfirmNotPlaceholder]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Existing local clone. Environment variables are expanded at startup; the directory must exist.</summary>
    [Required(ErrorMessage = "LocalPath is required.")]
    [ConfirmNotPlaceholder]
    public string LocalPath { get; set; } = string.Empty;
}

/// <summary>
/// The root <c>Repositories</c> array. A wrapper class (rather than <c>IOptions&lt;List&lt;T&gt;&gt;</c>) so it carries
/// validation and a post-configure step like every other section.
/// </summary>
public sealed class RepositoriesOptions
{
    public const string SectionName = "Repositories";

    [MinLength(1, ErrorMessage = "Repositories must contain at least one entry.")]
    public List<RepositoryOptions> Items { get; set; } = [];
}
