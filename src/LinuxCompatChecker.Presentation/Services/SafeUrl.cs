namespace LinuxCompatChecker.Presentation.Services;

/// <summary>
/// Guard for opening links in the default browser: only well-formed absolute <c>https://</c> URLs with a host,
/// no embedded credentials and no whitespace, quotes or control characters are accepted. Rejects <c>http://</c>,
/// <c>file://</c>, <c>javascript:</c>, UNC/local paths and shell commands.
/// </summary>
public static class SafeUrl
{
    /// <summary>Maximum accepted URL length.</summary>
    public const int MaxLength = 2048;

    /// <summary>Returns the normalized URI when <paramref name="value"/> is a safe https URL.</summary>
    public static bool TryCreate(string? value, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength)
        {
            return false;
        }

        if (value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '\'' or '<' or '>' or '`' or '\\' or '^' or '|' or '{' or '}'))
        {
            return false;
        }

        if (!value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || !Uri.IsWellFormedUriString(value, UriKind.Absolute)
            || !Uri.TryCreate(value, UriKind.Absolute, out var parsed))
        {
            return false;
        }

        if (parsed.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrEmpty(parsed.Host)
            || !string.IsNullOrEmpty(parsed.UserInfo)
            || parsed.IsUnc
            || parsed.IsFile
            || parsed.HostNameType is UriHostNameType.Unknown or UriHostNameType.Basic)
        {
            return false;
        }

        uri = parsed;
        return true;
    }

    /// <summary>Returns <see langword="true"/> for a safe https URL.</summary>
    public static bool IsSafe(string? value) => TryCreate(value, out _);
}
