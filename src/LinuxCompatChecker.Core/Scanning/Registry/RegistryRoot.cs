namespace LinuxCompatChecker.Core.Scanning.Registry;

/// <summary>Registry hive roots the scanners may read.</summary>
public enum RegistryRoot
{
    /// <summary><c>HKEY_LOCAL_MACHINE</c> (64-bit view).</summary>
    LocalMachine = 0,

    /// <summary><c>HKEY_CURRENT_USER</c>.</summary>
    CurrentUser = 1,
}
