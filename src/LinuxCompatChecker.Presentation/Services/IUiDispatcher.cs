namespace LinuxCompatChecker.Presentation.Services;

/// <summary>Marshals work onto the UI thread. The WPF app wraps its Dispatcher; tests run inline.</summary>
public interface IUiDispatcher
{
    /// <summary>Runs <paramref name="action"/> on the UI thread (inline when already on it).</summary>
    void Post(Action action);
}

/// <summary>Runs actions inline on the calling thread (tests and non-UI hosts).</summary>
public sealed class InlineDispatcher : IUiDispatcher
{
    /// <summary>Shared instance.</summary>
    public static InlineDispatcher Instance { get; } = new();

    /// <inheritdoc />
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        action();
    }
}
