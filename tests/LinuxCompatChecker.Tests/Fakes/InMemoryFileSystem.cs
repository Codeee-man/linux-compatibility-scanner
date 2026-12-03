using System.Text.RegularExpressions;
using LinuxCompatChecker.Core.IO;

namespace LinuxCompatChecker.Tests.Fakes;

/// <summary>
/// In-memory file system using Windows-style paths on any OS ('/' and '\' are equivalent, case-insensitive).
/// </summary>
internal sealed class InMemoryFileSystem : IFileSystem
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _directories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _originalPaths = new(StringComparer.Ordinal);

    public InMemoryFileSystem AddFile(string path, string content)
    {
        var key = Normalize(path);
        _files[key] = content;
        _originalPaths[key] = path;
        for (var dir = ParentOf(key); dir is not null; dir = ParentOf(dir))
        {
            _directories.Add(dir);
        }

        return this;
    }

    public InMemoryFileSystem AddDirectory(string path)
    {
        for (var dir = Normalize(path); dir is not null; dir = ParentOf(dir))
        {
            _directories.Add(dir);
        }

        return this;
    }

    public bool DirectoryExists(string path) => _directories.Contains(Normalize(path));

    public bool FileExists(string path) => _files.ContainsKey(Normalize(path));

    public IEnumerable<string> EnumerateFiles(string directory, string searchPattern)
    {
        var dir = Normalize(directory);
        var regex = new Regex("^" + Regex.Escape(searchPattern.ToLowerInvariant()).Replace("\\*", ".*").Replace("\\?", ".") + "$");
        return _files.Keys
            .Where(f => ParentOf(f) == dir && regex.IsMatch(f[(f.LastIndexOf('\\') + 1)..]))
            .Select(f => _originalPaths[f])
            .ToList();
    }

    public Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken) =>
        _files.TryGetValue(Normalize(path), out var content)
            ? Task.FromResult(content)
            : Task.FromException<string>(new FileNotFoundException("Not found in fake file system."));

    private static string Normalize(string path) => path.Replace('/', '\\').TrimEnd('\\').ToLowerInvariant();

    private static string? ParentOf(string normalized)
    {
        var index = normalized.LastIndexOf('\\');
        return index <= 0 ? null : normalized[..index];
    }
}
