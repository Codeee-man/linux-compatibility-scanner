using System.Windows.Input;
using LinuxCompatChecker.Presentation.Mvvm;

namespace LinuxCompatChecker.Presentation.ViewModels;

/// <summary>A selectable accent or font preset in the settings dialog.</summary>
public sealed class PresetOptionViewModel : ObservableObject
{
    private bool _isSelected;

    /// <summary>Creates an option.</summary>
    public PresetOptionViewModel(object value, string label, string? description, string? swatchHex, Action select)
    {
        ArgumentNullException.ThrowIfNull(select);
        Value = value;
        Label = label;
        Description = description;
        SwatchHex = swatchHex;
        SelectCommand = new RelayCommand(select);
    }

    /// <summary>Underlying preset value (<c>AccentPreset</c> or <c>FontPreset</c>).</summary>
    public object Value { get; }

    /// <summary>UPPERCASE label.</summary>
    public string Label { get; }

    /// <summary>Optional muted description.</summary>
    public string? Description { get; }

    /// <summary>Swatch color for accent presets (from <c>ThemePalette</c>); <see langword="null"/> for fonts.</summary>
    public string? SwatchHex { get; }

    /// <summary>Whether this preset is active.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>Applies this preset.</summary>
    public ICommand SelectCommand { get; }
}
