namespace LinuxCompatChecker.Tests.Fakes;

/// <summary>Synchronous, thread-safe <see cref="IProgress{T}"/> that records every report.</summary>
internal sealed class CollectingProgress<T> : IProgress<T>
{
    private readonly List<T> _items = [];

    public IReadOnlyList<T> Items
    {
        get
        {
            lock (_items)
            {
                return _items.ToList();
            }
        }
    }

    public void Report(T value)
    {
        lock (_items)
        {
            _items.Add(value);
        }
    }
}
