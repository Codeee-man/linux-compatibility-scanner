namespace LinuxCompatChecker.Presentation.Services;

/// <summary>Window and dialog interactions requested by view models (implemented by the WPF app).</summary>
public interface IDialogService
{
    /// <summary>Shows a save dialog for a JSON file; returns the chosen path or <see langword="null"/> when cancelled.</summary>
    string? ShowSaveJsonDialog(string defaultFileName);

    /// <summary>Shows the modal <c>[ SETTINGS ]</c> dialog.</summary>
    void ShowSettings();
}
