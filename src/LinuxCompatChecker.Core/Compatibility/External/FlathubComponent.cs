namespace LinuxCompatChecker.Core.Compatibility.External;

/// <summary>A verified desktop application from the Flathub AppStream catalog (public data only).</summary>
/// <param name="Id">Flatpak application ID without a <c>.desktop</c> suffix, e.g. <c>org.mozilla.firefox</c>.</param>
/// <param name="Name">Default (unlocalized) application name.</param>
/// <param name="Developer">Developer name, if declared.</param>
/// <param name="VerifiedWebsite">Website the publisher verified on Flathub, if declared.</param>
public sealed record FlathubComponent(string Id, string Name, string? Developer, string? VerifiedWebsite)
{
    /// <summary>Public Flathub page.</summary>
    public string AppUrl => $"https://flathub.org/apps/{Id}";
}
