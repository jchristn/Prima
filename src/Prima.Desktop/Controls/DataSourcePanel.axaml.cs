using Avalonia;
using Avalonia.Controls;
using Prima.Workbench.Data;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace Prima.Desktop.Controls;

public partial class DataSourcePanel : UserControl
{
    public static readonly StyledProperty<ObservableCollection<DatasetEntry>?> AvailableDatasetsProperty =
        AvaloniaProperty.Register<DataSourcePanel, ObservableCollection<DatasetEntry>?>(nameof(AvailableDatasets));

    public static readonly StyledProperty<DatasetEntry?> SelectedDatasetProperty =
        AvaloniaProperty.Register<DataSourcePanel, DatasetEntry?>(nameof(SelectedDataset));

    public static readonly StyledProperty<string?> SelectedPathProperty =
        AvaloniaProperty.Register<DataSourcePanel, string?>(nameof(SelectedPath));

    public static readonly StyledProperty<int> FileCountProperty =
        AvaloniaProperty.Register<DataSourcePanel, int>(nameof(FileCount));

    public static readonly StyledProperty<string?> TotalSizeFormattedProperty =
        AvaloniaProperty.Register<DataSourcePanel, string?>(nameof(TotalSizeFormatted));

    public static readonly StyledProperty<string?> DataFormatProperty =
        AvaloniaProperty.Register<DataSourcePanel, string?>(nameof(DataFormat));

    public static readonly StyledProperty<string?> ErrorMessageProperty =
        AvaloniaProperty.Register<DataSourcePanel, string?>(nameof(ErrorMessage));

    public static readonly StyledProperty<bool> HasErrorProperty =
        AvaloniaProperty.Register<DataSourcePanel, bool>(nameof(HasError));

    public static readonly StyledProperty<ICommand?> BrowseCommandProperty =
        AvaloniaProperty.Register<DataSourcePanel, ICommand?>(nameof(BrowseCommand));

    public ObservableCollection<DatasetEntry>? AvailableDatasets
    {
        get => GetValue(AvailableDatasetsProperty);
        set => SetValue(AvailableDatasetsProperty, value);
    }

    public DatasetEntry? SelectedDataset
    {
        get => GetValue(SelectedDatasetProperty);
        set => SetValue(SelectedDatasetProperty, value);
    }

    public string? SelectedPath
    {
        get => GetValue(SelectedPathProperty);
        set => SetValue(SelectedPathProperty, value);
    }

    public int FileCount
    {
        get => GetValue(FileCountProperty);
        set => SetValue(FileCountProperty, value);
    }

    public string? TotalSizeFormatted
    {
        get => GetValue(TotalSizeFormattedProperty);
        set => SetValue(TotalSizeFormattedProperty, value);
    }

    public string? DataFormat
    {
        get => GetValue(DataFormatProperty);
        set => SetValue(DataFormatProperty, value);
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

    public DataSourcePanel()
    {
        InitializeComponent();
    }
}
