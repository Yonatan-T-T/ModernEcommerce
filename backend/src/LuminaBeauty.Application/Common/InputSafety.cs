using System.Text.RegularExpressions;

namespace LuminaBeauty.Application.Common;

public static partial class InputSafety
{
    [GeneratedRegex(@"<[^>]*>|javascript\s*:|on\w+\s*=", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DangerousMarkupRegex();

    public static bool ContainsDangerousMarkup(string? value)
    {
        return !string.IsNullOrWhiteSpace(value) && DangerousMarkupRegex().IsMatch(value);
    }
}
