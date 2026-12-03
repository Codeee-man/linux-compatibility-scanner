using System.Text.RegularExpressions;

namespace LinuxCompatChecker.Core.Compatibility;

/// <summary>
/// Deterministic application-name normalization shared by database matching, deduplication and export.
/// <para>
/// Removes trademark symbols, architecture tags (<c>(64-bit)</c>, <c>x64</c>, <c>x86</c>, including any locale inside
/// them such as <c>(x64 cs)</c>), install-scope tags (<c>(User)</c>), locale tags in trailing or parenthesized
/// positions (<c>- cs-cz</c>, <c>(pt-BR)</c>), installer language markers (<c>- Czech</c>, <c>(Deutsch)</c>),
/// version keywords (<c>version 2.47.1</c>, <c>release 0.81</c>) and trailing version numbers (<c>v1.2.3</c>,
/// <c>10.0.1</c>, <c>2024</c>).
/// </para>
/// <para>
/// Safety rules: locale codes are only recognized from a fixed list of ISO 639-1 language codes and only after
/// <c>" - "</c>, inside parentheses, or alongside an architecture tag, so names such as <c>CS:GO</c>,
/// <c>De-Esser</c>, <c>Wi-Fi</c> or <c>English Tutor</c> are untouched. Plain trailing integers are only removed
/// when at least two words remain and are never removed for single digits (sequels and seasons such as
/// <c>Portal 2</c>, <c>Season 1</c>, <c>Sublime Text 4</c>) unless a version keyword precedes them; release years
/// 1995–2035 are always removed (<c>AutoCAD 2025</c> → <c>AutoCAD</c>); hyphen-attached and semver build versions
/// are removed (<c>Make-3.81</c>, <c>21.0.6+7</c>). No fuzzy matching.
/// </para>
/// </summary>
public static partial class NameNormalizer
{
    private const int MaxVersionStrips = 6;

    // ISO 639-1 codes of common Windows display languages. A fixed list keeps "CS:GO", "Wi-Fi" etc. safe.
    private const string LanguageCodes =
        "en|cs|sk|de|fr|es|it|pl|pt|ru|uk|ja|ko|zh|nl|sv|da|fi|nb|nn|no|tr|hu|ro|bg|hr|sl|sr|el|et|lv|lt|he|ar|th|vi|id|ms|ca|eu|gl";

    // Optional region (US, CZ), script (Hans) or UN M.49 area (419) subtag.
    private const string LocaleTag = "(?:" + LanguageCodes + @")(?:[-_](?:[a-z]{2}|[a-z]{4}|\d{3}))?";

    // Installer language markers, English and native names.
    private const string LanguageNames =
        "Simplified Chinese|Traditional Chinese|Chinese Simplified|Chinese Traditional|Brazilian Portuguese|" +
        "English|Czech|Čeština|Cestina|German|Deutsch|French|Français|Francais|Spanish|Español|Espanol|" +
        "Polish|Polski|Italian|Italiano|Portuguese|Português|Portugues|Russian|Русский|Japanese|日本語|" +
        "Korean|한국어|Chinese|中文|简体中文|繁體中文|Dutch|Nederlands|Swedish|Svenska|Turkish|Türkçe|" +
        "Hungarian|Magyar|Slovak|Slovenčina|Slovencina|Ukrainian|Українська|Danish|Dansk|Finnish|Suomi|" +
        "Norwegian|Norsk|Romanian|Română|Greek|Ελληνικά";

    /// <summary>
    /// Cleans a display name while preserving its casing, e.g. <c>"7-Zip 24.06 (x64)"</c> → <c>"7-Zip"</c>.
    /// Returns an empty string for blank input.
    /// </summary>
    public static string Clean(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return string.Empty;
        }

        var text = TrademarkRegex().Replace(displayName, " ");
        text = ArchitectureGroupRegex().Replace(text, " ");
        text = QualifierGroupRegex().Replace(text, " ");
        text = LocaleGroupRegex().Replace(text, " ");
        text = LanguageGroupRegex().Replace(text, " ");
        text = ArchitectureTokenRegex().Replace(text, " ");
        text = TrimPunctuation(WhitespaceRegex().Replace(text, " "));

        // Suffixes can be stacked ("AutoCAD 2025 - Czech", "Foo 1.2 - en-us"), so strip until stable.
        for (var i = 0; i < MaxVersionStrips; i++)
        {
            var before = text;
            text = LocaleSuffixRegex().Replace(text, " ");
            text = LanguageSuffixRegex().Replace(text, " ");
            text = TrimPunctuation(WhitespaceRegex().Replace(text, " "));
            text = StripTrailingVersions(text);
            if (text == before)
            {
                break;
            }
        }

        return text;
    }

    /// <summary>
    /// Lower-case normalized key, e.g. <c>"Mozilla Firefox 125.0 (x64 en-US)"</c> → <c>"mozilla firefox"</c>.
    /// A colon followed by whitespace is treated as a separator (<c>"GnuWin32: Make"</c> → <c>"gnuwin32 make"</c>);
    /// colons inside words (<c>CS:GO</c>, <c>Re:Zero</c>) are kept.
    /// </summary>
    public static string Normalize(string? displayName) =>
        WhitespaceRegex().Replace(ColonSeparatorRegex().Replace(Clean(displayName), " "), " ").Trim().ToLowerInvariant();

    /// <summary>Exact-comparison key: trimmed, whitespace-collapsed and lower-cased, nothing else removed.</summary>
    public static string NormalizeExact(string? displayName) =>
        string.IsNullOrWhiteSpace(displayName)
            ? string.Empty
            : WhitespaceRegex().Replace(displayName.Trim(), " ").ToLowerInvariant();

    private static string StripTrailingVersions(string text)
    {
        for (var i = 0; i < MaxVersionStrips; i++)
        {
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2)
            {
                break;
            }

            var last = words[^1];
            int keep;
            if (DottedVersionRegex().IsMatch(last) || PrefixedVersionRegex().IsMatch(last))
            {
                keep = words.Length - 1;
            }
            else if (HyphenAttachedVersionRegex().Match(last) is { Success: true } attached)
            {
                // "Make-3.81" → "Make"
                words[^1] = attached.Groups["word"].Value;
                text = TrimPunctuation(string.Join(' ', words));
                continue;
            }
            else if (ReleaseYearRegex().IsMatch(last))
            {
                keep = words.Length - 1;
            }
            else if (IntegerRegex().IsMatch(last))
            {
                // Small numbers are sequels/seasons ("Portal 2", "Season 1", "Sublime Text 4") unless a version
                // keyword precedes them ("Foo version 2"). Larger plain numbers are treated as versions when at
                // least two words remain ("FL Studio 21", "Java 8 Update 511").
                var isSmall = last.Length == 1;
                if (isSmall ? words.Length >= 3 && VersionKeywordRegex().IsMatch(words[^2]) : words.Length - 1 >= 2)
                {
                    keep = words.Length - 1;
                }
                else
                {
                    break;
                }
            }
            else
            {
                break;
            }

            // Drop a dangling keyword such as "version", "release" or "build" that preceded the number.
            if (keep >= 2 && VersionKeywordRegex().IsMatch(words[keep - 1]))
            {
                keep--;
            }

            text = TrimPunctuation(string.Join(' ', words, 0, keep));
        }

        return text;
    }

    private static string TrimPunctuation(string text) => text.Trim(' ', '-', '_', ',', ';', ':', '.', '|', '/');

    [GeneratedRegex(@"[®™©]|\((?:r|tm|c)\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TrademarkRegex();

    // "(x64 en-US)", "(64-bit)", "[x86]"
    [GeneratedRegex(@"[\(\[][^\(\)\[\]]*?(?<![\p{L}\p{N}])(?:x86_64|x64|x86|amd64|arm64|aarch64|64[- ]?bit|32[- ]?bit)(?![\p{L}\p{N}])[^\(\)\[\]]*[\)\]]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ArchitectureGroupRegex();

    // "(User)", "(Machine)", "(1.2.3)"
    [GeneratedRegex(@"\(\s*(?:user|machine|per[- ]user|all users|system|v?\d+(?:\.\d+)*)\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QualifierGroupRegex();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?:x86_64|x64|x86|amd64|arm64|aarch64|64[- ]bit|32[- ]bit)(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ArchitectureTokenRegex();

    // "(en-US)", "(cs-CZ)", "(pt-BR)", "(zh-Hans)", "(de)"
    [GeneratedRegex(@"\(\s*" + LocaleTag + @"\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LocaleGroupRegex();

    // "Microsoft 365 Apps for enterprise - cs-cz", "Foo - de"
    [GeneratedRegex(@"\s+-\s+" + LocaleTag + @"\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LocaleSuffixRegex();

    // "(English)", "(Čeština)", "(English (United States))"
    [GeneratedRegex(@"\(\s*(?:" + LanguageNames + @")(?:\s*\([^()]*\))?\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LanguageGroupRegex();

    // "AutoCAD 2025 - Czech", "Foo - English (United States)"
    [GeneratedRegex(@"\s+-\s+(?:" + LanguageNames + @")(?:\s*\([^()]*\))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LanguageSuffixRegex();

    // Release years used as version suffixes ("Adobe Photoshop 2025", "AutoCAD 2026").
    [GeneratedRegex(@"^(?:199[5-9]|20[0-3]\d)$", RegexOptions.CultureInvariant)]
    private static partial Regex ReleaseYearRegex();

    // "10.0.1", "2.6.10-I001", "105.0.4970.21", "1.312.1-36055", "21.0.6+7"
    [GeneratedRegex(@"^\d+(?:[._-]\d+)+[-+.a-z0-9]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DottedVersionRegex();

    // "Make-3.81", "Tool-v2.0.1": a dotted version glued to the last word with a hyphen
    [GeneratedRegex(@"^(?<word>.*\p{L})-v?\d+(?:[._]\d+)+[-+.a-z0-9]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HyphenAttachedVersionRegex();

    [GeneratedRegex(@":\s+", RegexOptions.CultureInvariant)]
    private static partial Regex ColonSeparatorRegex();

    // "v1.2.3", "V4", "SP1.0"
    [GeneratedRegex(@"^(?:v|sp)\d+(?:[._-]\d+)*[-a-z0-9]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PrefixedVersionRegex();

    [GeneratedRegex(@"^\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex IntegerRegex();

    [GeneratedRegex(@"^(?:version|ver\.?|release|build|update|v)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VersionKeywordRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();
}
