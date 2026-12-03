namespace LinuxCompatChecker.Core.Scanning.Steam;

/// <summary>A node of a Valve KeyValues (VDF/ACF) document: either a string value or a block of children.</summary>
public sealed class VdfNode
{
    private readonly List<VdfNode> _children = [];

    /// <summary>Creates a node.</summary>
    public VdfNode(string key, string? value = null)
    {
        Key = key;
        Value = value;
    }

    /// <summary>Key of this node.</summary>
    public string Key { get; }

    /// <summary>String value, or <see langword="null"/> for a block node.</summary>
    public string? Value { get; }

    /// <summary>Child nodes in document order (empty for value nodes).</summary>
    public IReadOnlyList<VdfNode> Children => _children;

    /// <summary>First child with the given key (case-insensitive), or <see langword="null"/>.</summary>
    public VdfNode? this[string key] => _children.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>String value of the first child with the given key, or <see langword="null"/>.</summary>
    public string? GetString(string key) => this[key]?.Value;

    internal void Add(VdfNode child) => _children.Add(child);
}
