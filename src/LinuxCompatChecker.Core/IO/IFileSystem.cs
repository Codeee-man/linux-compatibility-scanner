namespace LinuxCompatChecker.Core.IO;

/// <summary>Minimal read-only file system abstraction so scanners can be tested with in-memory fixtures.</summary>
public interface IFileSystem
{
    /// <summary>Returns <see langword="true"/> if the directory exists.</summary>
    bool DirectoryExists(string path);

    /// <summary>Returns <see langword="true"/> if the file exists.</summary>
    bool FileExists(string path);

    /// <summary>Enumerates files directly inside <paramref name="directory"/> matching <paramref name="searchPattern"/> (case-insensitive).</summary>
    IEnumerable<string> EnumerateFiles(string directory, string searchPattern);

    /// <summary>Reads a text file.</summary>
    Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken);
}
