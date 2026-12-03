namespace LinuxCompatChecker.Presentation.Services;

/// <summary>Opens a validated https URL in the default browser.</summary>
public interface IUrlLauncher
{
    /// <summary>Opens <paramref name="url"/> if <see cref="SafeUrl"/> accepts it; returns whether it was opened.</summary>
    bool TryOpen(string? url);
}
