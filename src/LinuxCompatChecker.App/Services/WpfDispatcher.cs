using System.Windows.Threading;
using LinuxCompatChecker.Presentation.Services;

namespace LinuxCompatChecker.App.Services;

/// <summary><see cref="IUiDispatcher"/> backed by the WPF UI-thread dispatcher.</summary>
public sealed class WpfDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    /// <inheritdoc />
    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }
}
