using Avalonia;
using Avalonia.Controls;
using Prima.Workbench.Data;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace Prima.Desktop.Controls;

public partial class OutputPanel : UserControl
{
    public static readonly StyledProperty<bool> ShowModelSelectorProperty =
        AvaloniaProperty.Register<OutputPanel, bool>(nameof(ShowModelSelector), true);

    public static readonly StyledProperty<ObservableCollection<ModelEntry>?> AvailableModelsProperty =
        AvaloniaProperty.Register<OutputPanel, ObservableCollection<ModelEntry>?>(nameof(AvailableModels));

    public static readonly StyledProperty<ModelEntry?> SelectedModelProperty =
        AvaloniaProperty.Register<OutputPanel, ModelEntry?>(nameof(SelectedModel));

    public static readonly StyledProperty<bool> ShowOverwriteWarningProperty =
        AvaloniaProperty.Register<OutputPanel, bool>(nameof(ShowOverwriteWarning));

    public static readonly StyledProperty<string?> OutputPathProperty =
        AvaloniaProperty.Register<OutputPanel, string?>(nameof(OutputPath));

    public static readonly StyledProperty<bool> AutoGeneratePathProperty =
        AvaloniaProperty.Register<OutputPanel, bool>(nameof(AutoGeneratePath), true);

    public static readonly StyledProperty<bool> AddToLibraryProperty =
        AvaloniaProperty.Register<OutputPanel, bool>(nameof(AddToLibrary), true);

    public static readonly StyledProperty<bool> SaveMetadataProperty =
        AvaloniaProperty.Register<OutputPanel, bool>(nameof(SaveMetadata), true);

    public static readonly StyledProperty<string?> ErrorMessageProperty =
        AvaloniaProperty.Register<OutputPanel, string?>(nameof(ErrorMessage));

    public static readonly StyledProperty<bool> HasErrorProperty =
        AvaloniaProperty.Register<OutputPanel, bool>(nameof(HasError));

    public static readonly StyledProperty<ICommand?> BrowseCommandProperty =
        AvaloniaProperty.Register<OutputPanel, ICommand?>(nameof(BrowseCommand));

    public static readonly StyledProperty<ICommand?> RegenerateCommandProperty =
        AvaloniaProperty.Register<OutputPanel, ICommand?>(nameof(RegenerateCommand));

    public bool ShowModelSelector
    {
        get => GetValue(ShowModelSelectorProperty);
        set => SetValue(ShowModelSelectorProperty, value);
    }

    public ObservableCollection<ModelEntry>? AvailableModels
    {
        get => GetValue(AvailableModelsProperty);
        set => SetValue(AvailableModelsProperty, value);
    }

    public ModelEntry? SelectedModel
    {
        get => GetValue(SelectedModelProperty);
        set => SetValue(SelectedModelProperty, value);
    }

    public bool ShowOverwriteWarning
    {
        get => GetValue(ShowOverwriteWarningProperty);
        set => SetValue(ShowOverwriteWarningProperty, value);
    }

    public string? OutputPath
    {
        get => GetValue(OutputPathProperty);
        set => SetValue(OutputPathProperty, value);
    }

    public bool AutoGeneratePath
    {
        get => GetValue(AutoGeneratePathProperty);
        set => SetValue(AutoGeneratePathProperty, value);
    }

    public bool AddToLibrary
    {
        get => GetValue(AddToLibraryProperty);
        set => SetValue(AddToLibraryProperty, value);
    }

    public bool SaveMetadata
    {
        get => GetValue(SaveMetadataProperty);
        set => SetValue(SaveMetadataProperty, value);
    }

    public string? ErrorMessage
    {
        get => GetValue(ErrorMessageProperty);
        set => SetValue(ErrorMessageProperty, value);
    }

    public bool HasError
    {
        get => GetValue(HasErrorProperty);
        set => SetValue(HasErrorProperty, value);
    }

    public ICommand? BrowseCommand
    {
        get => GetValue(BrowseCommandProperty);
        set => SetValue(BrowseCommandProperty, value);
    }

    public ICommand? RegenerateCommand
    {
        get => GetValue(RegenerateCommandProperty);
        set => SetValue(RegenerateCommandProperty, value);
    }

    public OutputPanel()
    {
        InitializeComponent();
    }
}
