namespace LinuxCompatChecker.Core.Scanning.Registry;

/// <summary>
/// The subset of an Uninstall registry entry needed for filtering. Install locations and uninstall strings
/// are intentionally never read.
/// </summary>
public sealed record RegistryUninstallEntry
{
    /// <summary>Name of the uninstall sub-key (e.g. a product GUID or <c>Steam App 570</c>).</summary>
    public required string KeyName { get; init; }

    /// <summary><c>DisplayName</c> value.</summary>
    public string? DisplayName { get; init; }

    /// <summary><c>Publisher</c> value.</summary>
    public string? Publisher { get; init; }

    /// <summary><c>DisplayVersion</c> value.</summary>
    public string? DisplayVersion { get; init; }

    /// <summary><c>SystemComponent</c> == 1.</summary>
    public bool SystemComponent { get; init; }

    /// <summary><c>ParentKeyName</c> value (set for updates/patches of another product).</summary>
    public string? ParentKeyName { get; init; }

    /// <summary><c>ReleaseType</c> value (e.g. <c>Update</c>, <c>Security Update</c>, <c>Hotfix</c>).</summary>
    public string? ReleaseType { get; init; }
}
