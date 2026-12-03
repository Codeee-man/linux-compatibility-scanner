using System.Runtime.Versioning;
using Microsoft.Win32;

namespace LinuxCompatChecker.Core.Scanning.Registry;

/// <summary>
/// Windows registry reader. Every key is opened with <c>OpenSubKey(path, writable: false)</c>; this type has no
/// code path that creates, writes or deletes keys or values. HKLM is read through the 64-bit view so that
/// <c>WOW6432Node</c> paths address the 32-bit hive explicitly. Missing keys read as empty; access failures
/// (<see cref="UnauthorizedAccessException"/>, <see cref="System.Security.SecurityException"/>,
/// <see cref="IOException"/>) propagate so scanners can skip exactly that entry and log a sanitized warning.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsRegistryReader : IRegistryReader
{
    /// <inheritdoc />
    public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string keyPath)
    {
        using var baseKey = OpenBaseKey(root);
        using var key = baseKey.OpenSubKey(keyPath, writable: false);
        return key?.GetSubKeyNames() ?? [];
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, object> GetValues(RegistryRoot root, string keyPath, IReadOnlyCollection<string> valueNames)
    {
        var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        using var baseKey = OpenBaseKey(root);
        using var key = baseKey.OpenSubKey(keyPath, writable: false);
        if (key is null)
        {
            return values;
        }

        foreach (var name in valueNames)
        {
            if (key.GetValue(name) is { } value)
            {
                values[name] = value;
            }
        }

        return values;
    }

    private static RegistryKey OpenBaseKey(RegistryRoot root) => RegistryKey.OpenBaseKey(
        root == RegistryRoot.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser,
        RegistryView.Registry64);
}
