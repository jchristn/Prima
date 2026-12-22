using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Input;

namespace Prima.Desktop.Views;

/// <summary>
/// The Inference screen: prompt and output use the full width; generation settings open in their own window
/// and the history in a drop-down.
/// </summary>
public partial class InferenceView : UserControl
{
    private GenerationSettingsWindow? _SettingsWindow;

    /// <summary>
    /// Initializes a new instance of the <see cref="InferenceView"/> class.
    /// </summary>
    public InferenceView()
    {
        InitializeComponent();
        KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.G, KeyModifiers.Control),
            Command = new RelayCommand(OpenSettings)
        });
        DetachedFromVisualTree += (sender, args) => _SettingsWindow?.Close();
    }

    /// <summary>
    /// Opens the generation settings window, or brings it to the front when it is open already.
    /// </summary>
    public void OpenSettings()
    {
        if (_SettingsWindow != null)
        {
            _SettingsWindow.Activate();
            return;
        }

        _SettingsWindow = new GenerationSettingsWindow { DataContext = DataContext };
        _SettingsWindow.Closed += (sender, args) => _SettingsWindow = null;
        App.Instance?.AttachMenu(_SettingsWindow);
        if (TopLevel.GetTopLevel(this) is Window owner)
        {
            _SettingsWindow.Show(owner);
        }
        else
        {
            _SettingsWindow.Show();
        }
    }

    private void OnOpenSettings(object? sender, RoutedEventArgs e)
    {
        OpenSettings();
    }

    private void OnReusePrompt(object? sender, RoutedEventArgs e)
    {
        HistoryButton.Flyout?.Hide();
    }
}
