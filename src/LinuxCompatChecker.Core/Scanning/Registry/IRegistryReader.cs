namespace LinuxCompatChecker.Core.Scanning.Registry;

/// <summary>Strictly read-only registry access, abstracted so scanner logic is testable on any OS.</summary>
/// <remarks>
/// Missing keys and values read as empty. Unreadable keys throw <see cref="UnauthorizedAccessException"/>,
/// <see cref="System.Security.SecurityException"/> or <see cref="IOException"/>; callers isolate such failures per entry
/// (see <see cref="RegistryAccess"/>).
/// </remarks>
public interface IRegistryReader
{
    /// <summary>Sub-key names of <paramref name="keyPath"/>, or an empty list if the key is missing.</summary>
    IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string keyPath);

    /// <summary>
    /// Reads only the requested values of <paramref name="keyPath"/>. Missing values are omitted; a missing key yields
    /// an empty dictionary. Keys are case-insensitive.
    /// </summary>
    IReadOnlyDictionary<string, object> GetValues(RegistryRoot root, string keyPath, IReadOnlyCollection<string> valueNames);
}

/// <summary>Helpers for per-entry isolation of registry access failures.</summary>
public static class RegistryAccess
{
    /// <summary>
    /// <see langword="true"/> for failures caused by a single unreadable key (permissions, policy or a corrupted
    /// hive entry). These skip only that entry; they never abort a scan.
    /// </summary>
    public static bool IsAccessFailure(Exception exception) =>
        exception is UnauthorizedAccessException or System.Security.SecurityException or IOException;
}
