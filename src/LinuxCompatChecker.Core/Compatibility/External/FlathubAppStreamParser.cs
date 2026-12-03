using System.Text.RegularExpressions;
using System.Xml;

namespace LinuxCompatChecker.Core.Compatibility.External;

/// <summary>
/// Streaming parser for Flathub's AppStream catalog. Uses a forward-only <see cref="XmlReader"/> (never an in-memory
/// DOM), ignores DTDs and never resolves external entities. Only <c>&lt;component type="desktop-application"&gt;</c>
/// (or legacy <c>desktop</c>) entries whose <c>flathub::verification::verified</c> value is <c>true</c> are returned.
/// </summary>
public static partial class FlathubAppStreamParser
{
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string VerifiedKey = "flathub::verification::verified";
    private const string WebsiteKey = "flathub::verification::website";
    private const int MaxDepth = 64;

    /// <summary>Parses a decompressed AppStream XML stream.</summary>
    /// <exception cref="XmlException">The document is not well-formed.</exception>
    public static IReadOnlyList<FlathubComponent> Parse(Stream xml, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(xml);

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true,
            IgnoreProcessingInstructions = true,
            CloseInput = false,
        };

        var components = new List<FlathubComponent>();
        using var reader = XmlReader.Create(xml, settings);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "component")
            {
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var type = reader.GetAttribute("type");
            using var subtree = reader.ReadSubtree();
            var component = ReadComponent(subtree, type);
            if (component is not null)
            {
                components.Add(component);
            }
        }

        return components;
    }

    /// <summary>Strips a trailing <c>.desktop</c> and validates the Flatpak ID; returns <see langword="null"/> if unsafe.</summary>
    public static string? NormalizeId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var trimmed = id.Trim();
        if (trimmed.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[..^".desktop".Length];
        }

        return IdRegex().IsMatch(trimmed) ? trimmed : null;
    }

    private static FlathubComponent? ReadComponent(XmlReader reader, string? type)
    {
        string? id = null, name = null, developer = null, legacyDeveloper = null, website = null;
        var verified = false;
        var path = new string[MaxDepth];

        reader.Read(); // <component>
        var baseDepth = reader.Depth;

        while (!reader.EOF)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            var depth = reader.Depth - baseDepth;
            var local = reader.LocalName;
            if (depth < MaxDepth)
            {
                path[depth] = local;
            }

            var parent = depth >= 1 && depth - 1 < MaxDepth ? path[depth - 1] : null;
            var localized = !string.IsNullOrEmpty(reader.GetAttribute("lang", XmlNamespace));
            var target = !reader.IsEmptyElement && (
                (depth == 1 && local is "id" or "name" or "developer_name")
                || (depth == 2 && local == "name" && parent == "developer")
                || (depth == 2 && local == "value" && parent is "custom" or "metadata"));

            if (!target)
            {
                reader.Read();
                continue;
            }

            var key = reader.GetAttribute("key");
            var text = reader.ReadElementContentAsString().Trim();

            switch (local)
            {
                case "id" when depth == 1:
                    id ??= text;
                    break;
                case "name" when depth == 1 && !localized:
                    name ??= text;
                    break;
                case "name" when depth == 2 && !localized:
                    developer ??= text;
                    break;
                case "developer_name" when !localized:
                    legacyDeveloper ??= text;
                    break;
                case "value" when key == VerifiedKey:
                    verified = string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
                    break;
                case "value" when key == WebsiteKey:
                    website = text;
                    break;
            }
        }

        if (type is not ("desktop-application" or "desktop") || !verified)
        {
            return null;
        }

        var normalizedId = NormalizeId(id);
        if (normalizedId is null || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        return new FlathubComponent(normalizedId, name, developer ?? legacyDeveloper, string.IsNullOrWhiteSpace(website) ? null : website);
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_.\-]{1,254}$", RegexOptions.CultureInvariant)]
    private static partial Regex IdRegex();
}
