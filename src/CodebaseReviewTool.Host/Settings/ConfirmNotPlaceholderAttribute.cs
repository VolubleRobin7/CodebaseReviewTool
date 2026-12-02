using System.ComponentModel.DataAnnotations;

namespace CodebaseReviewTool.Host.Settings;

/// <summary>
/// Rejects a value that still contains <c>&lt;</c> or <c>&gt;</c>, i.e. one of the placeholders shipped in
/// appsettings.json that should have been replaced. The message names the configuration key but never echoes the
/// value, so it is safe on secret properties.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class ConfirmNotPlaceholderAttribute : ValidationAttribute
{
    /// <summary>
    /// Key in <see cref="ValidationContext.Items"/> that holds the section's configuration key, such as
    /// <c>Repositories:0</c>, which the message puts in front of the property name.
    /// </summary>
    public const string KeyPrefixItem = "ConfigKeyPrefix";

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is not string text || !(text.Contains('<') || text.Contains('>')))
        {
            return ValidationResult.Success;
        }

        return new ValidationResult(
            $"{ConfigKey(validationContext)} contains '<' or '>', so it is still an unreplaced placeholder; set a real value (in appsettings.json beside the exe, or in user-secrets for development).",
            validationContext.MemberName is null ? null : [validationContext.MemberName]);
    }

    private static string ConfigKey(ValidationContext context)
    {
        var member = context.MemberName ?? "?";
        return context.Items.TryGetValue(KeyPrefixItem, out var item) && item is string { Length: > 0 } prefix
            ? $"{prefix}:{member}"
            : member;
    }
}
