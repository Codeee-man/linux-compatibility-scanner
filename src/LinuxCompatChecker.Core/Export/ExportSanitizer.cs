using System.Text.RegularExpressions;

namespace LinuxCompatChecker.Core.Export;

/// <summary>
/// Removes personal and machine-identifying data from text before it is written to an export file.
/// <para>
/// Stripped: absolute drive, UNC, <c>file://</c>, <c>~</c> and environment-variable paths, user-profile paths
/// (also without a drive letter), bare drive letters such as <c>(D:)</c>, Windows SIDs, GUIDs, e-mail addresses,
/// and caller-supplied sensitive tokens (by default the current Windows user name, machine name and domain name;
/// tokens shorter than 3 characters are ignored to avoid corrupting ordinary names). Whitespace is collapsed and
/// leftover empty brackets/quotes are removed. Ordinary names such as <c>AC/DC</c>, <c>Re:Zero</c> or
/// <c>Fallout: New Vegas</c> are left intact.
/// </para>
/// </summary>
public sealed partial class ExportSanitizer
{
    /// <summary>Maximum length of any sanitized text field.</summary>
    public const int MaxLength = 200;

    /// <summary>Sensitive tokens shorter than this are ignored.</summary>
    public const int MinSensitiveTokenLength = 3;

    // Path tail: runs through spaces (e.g. "Program Files") and balanced groups such as "(x86)",
    // stopping at quotes, pipes, angle brackets, a closing bracket or a lone opening parenthesis.
    // Over-stripping trailing text is preferred to leaking part of a path.
    private const string PathTail = @"(?:\([^()""<>|\r\n]*\)|[^()""<>|\r\n\]])*";

    private readonly Regex? _sensitiveTokens;

    /// <summary>Creates a sanitizer that additionally removes the given sensitive tokens (whole-word, case-insensitive).</summary>
    public ExportSanitizer(IEnumerable<string>? sensitiveTokens = null)
    {
        var tokens = (sensitiveTokens ?? [])
            .Where(t => !string.IsNullOrWhiteSpace(t) && t.Trim().Length >= MinSensitiveTokenLength)
            .Select(t => Regex.Escape(t.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(t => t.Length)
            .ToList();

        if (tokens.Count > 0)
        {
            _sensitiveTokens = new Regex(
                $@"(?<![\p{{L}}\p{{N}}])(?:{string.Join('|', tokens)})(?![\p{{L}}\p{{N}}])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>Sanitizer that also strips the current user, machine and domain names.</summary>
    public static ExportSanitizer ForCurrentEnvironment() =>
        new([SafeGet(() => Environment.UserName), SafeGet(() => Environment.MachineName), SafeGet(() => Environment.UserDomainName)]);

    /// <summary>Returns the sanitized text, or an empty string when nothing usable remains.</summary>
    public string SanitizeText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var text = input;
        text = FileUriRegex().Replace(text, " ");
        text = UserProfilePathRegex().Replace(text, " ");
        text = RelativeProfilePathRegex().Replace(text, " ");
        text = HomePathRegex().Replace(text, " ");
        text = EnvVarPathRegex().Replace(text, " ");
        text = UncPathRegex().Replace(text, " ");
        text = DrivePathRegex().Replace(text, " ");
        text = BareDriveRegex().Replace(text, " ");
        text = SidRegex().Replace(text, " ");
        text = GuidRegex().Replace(text, " ");
        text = EmailRegex().Replace(text, " ");
        if (_sensitiveTokens is not null)
        {
            text = _sensitiveTokens.Replace(text, " ");
        }

        // Clean up artifacts left behind by removals.
        text = ControlCharRegex().Replace(text, " ");
        text = EmptyBracketsRegex().Replace(text, " ");
        text = WhitespaceRegex().Replace(text, " ").Trim(' ', '-', '_', ',', ';', ':', '|', '/', '\\');

        if (text.Length > MaxLength)
        {
            text = text[..MaxLength].TrimEnd();
        }

        return text.Any(char.IsLetterOrDigit) ? text : string.Empty;
    }

    private static string SafeGet(Func<string> getter)
    {
        try
        {
            return getter();
        }
        catch (InvalidOperationException)
        {
            return string.Empty;
        }
        catch (PlatformNotSupportedException)
        {
            return string.Empty;
        }
    }

    // file:///C:/..., file://server/share
    [GeneratedRegex(@"file:/{2,3}" + PathTail, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileUriRegex();

    // C:\Users\name\..., /home/name/..., /Users/name/..., /mnt/c/...
    [GeneratedRegex(@"(?:[A-Za-z]:[\\/](?:Users|Documents and Settings)|/(?:home|Users|mnt|media|root|var/home))[\\/]" + PathTail, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UserProfilePathRegex();

    // Users\name\..., Documents and Settings\name (no drive letter)
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:Users|Documents and Settings)\\[^\\\s""'<>|]+" + PathTail, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RelativeProfilePathRegex();

    // ~/..., ~\...
    [GeneratedRegex(@"(?<![\p{L}\p{N}])~[\\/]" + PathTail, RegexOptions.CultureInvariant)]
    private static partial Regex HomePathRegex();

    // "(D:)", "on E:" at the end — a lone drive letter, never "X: Beyond" or "Re:Zero"
    [GeneratedRegex(@"(?<![\p{L}\p{N}])[A-Za-z]:(?=\s*(?:$|[\)\]}]))", RegexOptions.CultureInvariant)]
    private static partial Regex BareDriveRegex();

    // %APPDATA%\..., %USERPROFILE%
    [GeneratedRegex(@"%[A-Za-z_][A-Za-z0-9_]*%" + PathTail, RegexOptions.CultureInvariant)]
    private static partial Regex EnvVarPathRegex();

    // \\server\share\...
    [GeneratedRegex(@"\\\\[^\s""'<>|\\]+" + PathTail, RegexOptions.CultureInvariant)]
    private static partial Regex UncPathRegex();

    // C:\..., D:/...
    [GeneratedRegex(@"(?<![A-Za-z])[A-Za-z]:[\\/]" + PathTail, RegexOptions.CultureInvariant)]
    private static partial Regex DrivePathRegex();

    // S-1-5-21-...
    [GeneratedRegex(@"\bS-1-\d+(?:-\d+)+\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SidRegex();

    // {xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx}
    [GeneratedRegex(@"\{?\b[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\b\}?", RegexOptions.CultureInvariant)]
    private static partial Regex GuidRegex();

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"[\p{Cc}\p{Cf}]", RegexOptions.CultureInvariant)]
    private static partial Regex ControlCharRegex();

    [GeneratedRegex(@"\(\s*\)|\[\s*\]|\{\s*\}|<\s*>|""\s*""|'\s*'", RegexOptions.CultureInvariant)]
    private static partial Regex EmptyBracketsRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();
}
