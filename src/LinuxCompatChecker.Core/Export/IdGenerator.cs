using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LinuxCompatChecker.Core.Export;

/// <summary>Derives schema-compliant kebab-case identifiers (<c>^[a-z0-9]+(-[a-z0-9]+)*$</c>).</summary>
public static class IdGenerator
{
    /// <summary>
    /// Converts a display name into a kebab-case id, e.g. <c>"Notepad++ (64-bit)"</c> → <c>"notepad-plus-plus-64-bit"</c>.
    /// Names with no ASCII letters or digits fall back to <c>unknown-app-&lt;hash&gt;</c>, a hash of the name only.
    /// </summary>
    public static string ToKebabCaseId(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var expanded = name
            .Replace("++", " plus plus ", StringComparison.Ordinal)
            .Replace("+", " plus ", StringComparison.Ordinal)
            .Replace("#", " sharp ", StringComparison.Ordinal)
            .Replace("&", " and ", StringComparison.Ordinal)
            .Normalize(NormalizationForm.FormD);

        var builder = new StringBuilder(expanded.Length);
        var pendingDash = false;
        foreach (var c in expanded)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue; // drop diacritics: "é" -> "e"
            }

            var lower = char.ToLowerInvariant(c);
            if (lower is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (pendingDash && builder.Length > 0)
                {
                    builder.Append('-');
                }

                builder.Append(lower);
                pendingDash = false;
            }
            else
            {
                pendingDash = true;
            }
        }

        if (builder.Length > 0)
        {
            return builder.ToString();
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
        return "unknown-app-" + Convert.ToHexString(hash, 0, 4).ToLowerInvariant();
    }
}
