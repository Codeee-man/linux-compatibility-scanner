using LinuxCompatChecker.Core.Scanning.Registry;

namespace LinuxCompatChecker.Tests.Fakes;

/// <summary>In-memory registry: keys are "root|path" (case-insensitive), values are name → object.</summary>
internal sealed class FakeRegistryReader : IRegistryReader
{
    private readonly Dictionary<string, Dictionary<string, object>> _keys = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, Func<Exception>> _failures = new(StringComparer.OrdinalIgnoreCase);

    public List<string> ReadValueNames { get; } = [];

    /// <summary>Makes every read of the key at <paramref name="path"/> throw (simulates ACL-denied or corrupt keys).</summary>
    public FakeRegistryReader FailOn(RegistryRoot root, string path, Func<Exception> failure)
    {
        _failures[Key(root, path)] = failure;
        return this;
    }

    public FakeRegistryReader AddKey(RegistryRoot root, string path, Dictionary<string, object>? values = null)
    {
        _keys[Key(root, path)] = new Dictionary<string, object>(values ?? [], StringComparer.OrdinalIgnoreCase);
        return this;
    }

    public FakeRegistryReader AddUninstallEntry(RegistryRoot root, string uninstallPath, string keyName, Dictionary<string, object> values) =>
        AddKey(root, uninstallPath + "\\" + keyName, values);

    public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string keyPath)
    {
        ThrowIfFailing(root, keyPath);
        var prefix = Key(root, keyPath) + "\\";
        return _keys.Keys
            .Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(k => k[prefix.Length..])
            .Where(rest => !rest.Contains('\\'))
            .ToList();
    }

    public IReadOnlyDictionary<string, object> GetValues(RegistryRoot root, string keyPath, IReadOnlyCollection<string> valueNames)
    {
        ThrowIfFailing(root, keyPath);
        ReadValueNames.AddRange(valueNames);
        var result = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        if (_keys.TryGetValue(Key(root, keyPath), out var values))
        {
            foreach (var name in valueNames)
            {
                if (values.TryGetValue(name, out var value))
                {
                    result[name] = value;
                }
            }
        }

        return result;
    }

    private void ThrowIfFailing(RegistryRoot root, string keyPath)
    {
        if (_failures.TryGetValue(Key(root, keyPath), out var failure))
        {
            throw failure();
        }
    }

    private static string Key(RegistryRoot root, string path) => $"{root}|{path.TrimEnd('\\')}";
}
