using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.Models;
using LinuxCompatChecker.Core.Scanning;

namespace LinuxCompatChecker.Core.Compatibility.External;

/// <summary>
/// In-memory index of verified Flathub desktop applications for one scan, with anti-collision matching:
/// <list type="bullet">
/// <item>exact <see cref="NameNormalizer"/> key match only (no fuzzy matching);</item>
/// <item>keys shared by several verified components are ambiguous and never matched;</item>
/// <item>single-word names (generic or short, e.g. <c>Notes</c>, <c>GIMP</c>) additionally require the scanned
/// publisher to share a meaningful token with the Flathub developer name or verified website domain.</item>
/// </list>
/// </summary>
public sealed partial class FlathubCatalog : IExternalAppCatalog
{
    private static readonly HashSet<string> GenericTokens = new(StringComparer.Ordinal)
    {
        "inc", "llc", "ltd", "limited", "corp", "corporation", "company", "gmbh", "ag", "sa", "sas", "bv", "srl", "sro",
        "oy", "ab", "as", "aps", "kg", "plc", "pty", "the", "and", "software", "foundation", "team", "project",
        "community", "developers", "developer", "contributors", "technologies", "technology", "labs", "studio",
        "studios", "group", "systems", "international", "digital", "media", "open", "source", "org", "com", "net",
        "www", "app", "apps", "games", "entertainment", "interactive",
    };

    private readonly Dictionary<string, List<FlathubComponent>> _byName = new(StringComparer.Ordinal);

    private FlathubCatalog(IReadOnlyList<FlathubComponent> components, bool isAvailable, string? unavailableReason)
    {
        Components = components;
        IsAvailable = isAvailable;
        UnavailableReason = unavailableReason;

        foreach (var component in components)
        {
            var key = NameNormalizer.Normalize(component.Name);
            if (key.Length == 0)
            {
                continue;
            }

            if (!_byName.TryGetValue(key, out var list))
            {
                list = [];
                _byName[key] = list;
            }

            if (!list.Any(c => string.Equals(c.Id, component.Id, StringComparison.OrdinalIgnoreCase)))
            {
                list.Add(component);
            }
        }
    }

    /// <inheritdoc />
    public string SourceName => CompatibilitySources.FlathubVerified;

    /// <inheritdoc />
    public bool IsAvailable { get; }

    /// <inheritdoc />
    public string? UnavailableReason { get; }

    /// <inheritdoc />
    public int EntryCount => Components.Count;

    /// <summary>Indexed verified components.</summary>
    public IReadOnlyList<FlathubComponent> Components { get; }

    /// <summary>Builds a catalog from verified components.</summary>
    public static FlathubCatalog FromComponents(IEnumerable<FlathubComponent> components) =>
        new(components.ToList(), isAvailable: true, null);

    /// <summary>An empty catalog representing a failed download.</summary>
    public static FlathubCatalog Unavailable(string reason) => new([], isAvailable: false, reason);

    /// <summary>Returns the matching verified component, or <see langword="null"/> when there is no safe match.</summary>
    public FlathubComponent? FindMatch(string? displayName, string? publisher)
    {
        var key = NameNormalizer.Normalize(displayName);
        if (key.Length == 0 || !_byName.TryGetValue(key, out var candidates) || candidates.Count != 1)
        {
            return null; // unknown or ambiguous
        }

        var component = candidates[0];
        return RequiresPublisherMatch(key) && !PublisherMatches(publisher, component) ? null : component;
    }

    /// <inheritdoc />
    public CompatibilityResult? TryResolve(ScannedApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var component = FindMatch(app.DisplayName, app.Publisher);
        return component is null
            ? null
            : new CompatibilityResult
            {
                App = app,
                Status = CompatibilityStatus.Full,
                Notes = CompatibilitySources.FlathubVerifiedNote,
                SourceName = CompatibilitySources.FlathubVerified,
                SourceUrl = component.AppUrl,
            };
    }

    /// <summary>Single-word normalized names are generic or short and need a publisher confirmation.</summary>
    public static bool RequiresPublisherMatch(string normalizedName) => !normalizedName.Contains(' ', StringComparison.Ordinal);

    /// <summary>
    /// <see langword="true"/> when the scanned publisher shares a meaningful token with the Flathub developer name or
    /// the verified website domain (e.g. <c>Blender Foundation</c> ↔ <c>blender.org</c>).
    /// </summary>
    public static bool PublisherMatches(string? publisher, FlathubComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        var publisherTokens = Tokens(publisher);
        if (publisherTokens.Count == 0)
        {
            return false;
        }

        var reference = Tokens(component.Developer);
        reference.UnionWith(DomainTokens(component.VerifiedWebsite));
        return publisherTokens.Overlaps(reference);
    }

    private static HashSet<string> Tokens(string? text)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text))
        {
            return tokens;
        }

        foreach (var token in TokenSplitRegex().Split(text.ToLowerInvariant()))
        {
            if (token.Length >= 3 && !GenericTokens.Contains(token))
            {
                tokens.Add(token);
            }
        }

        return tokens;
    }

    private static IEnumerable<string> DomainTokens(string? website)
    {
        if (string.IsNullOrWhiteSpace(website)
            || !Uri.TryCreate(website.Contains("://", StringComparison.Ordinal) ? website : "https://" + website, UriKind.Absolute, out var uri)
            || string.IsNullOrEmpty(uri.Host))
        {
            return [];
        }

        var labels = uri.Host.ToLowerInvariant().Split('.', StringSplitOptions.RemoveEmptyEntries);
        return labels.Take(Math.Max(labels.Length - 1, 0)).SelectMany(label => Tokens(label));
    }

    [GeneratedRegex(@"[^\p{L}\p{N}]+", RegexOptions.CultureInvariant)]
    private static partial Regex TokenSplitRegex();
}
