using Avalonia;
using Avalonia.Controls;
using Prima.Workbench.Data;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace Prima.Desktop.Controls;

public partial class ModelLineageView : UserControl
{
    public static readonly StyledProperty<string?> CurrentModelNameProperty =
        AvaloniaProperty.Register<ModelLineageView, string?>(nameof(CurrentModelName));

    public static readonly StyledProperty<string?> CurrentModelArchitectureProperty =
        AvaloniaProperty.Register<ModelLineageView, string?>(nameof(CurrentModelArchitecture));

    public static readonly StyledProperty<bool> HasBaseModelProperty =
        AvaloniaProperty.Register<ModelLineageView, bool>(nameof(HasBaseModel));

    public static readonly StyledProperty<string?> BaseModelNameProperty =
        AvaloniaProperty.Register<ModelLineageView, string?>(nameof(BaseModelName));

    public static readonly StyledProperty<string?> BaseModelArchitectureProperty =
        AvaloniaProperty.Register<ModelLineageView, string?>(nameof(BaseModelArchitecture));

    public static readonly StyledProperty<bool> HasDerivedModelsProperty =
        AvaloniaProperty.Register<ModelLineageView, bool>(nameof(HasDerivedModels));

    public static readonly StyledProperty<int> DerivedModelCountProperty =
        AvaloniaProperty.Register<ModelLineageView, int>(nameof(DerivedModelCount));

    public static readonly StyledProperty<ObservableCollection<ModelEntry>?> DerivedModelsProperty =
        AvaloniaProperty.Register<ModelLineageView, ObservableCollection<ModelEntry>?>(nameof(DerivedModels));

    public static readonly StyledProperty<bool> HasNoLineageProperty =
        AvaloniaProperty.Register<ModelLineageView, bool>(nameof(HasNoLineage), true);

    public static readonly StyledProperty<ICommand?> NavigateToBaseModelCommandProperty =
        AvaloniaProperty.Register<ModelLineageView, ICommand?>(nameof(NavigateToBaseModelCommand));

    public static readonly StyledProperty<ICommand?> NavigateToDerivedModelCommandProperty =
        AvaloniaProperty.Register<ModelLineageView, ICommand?>(nameof(NavigateToDerivedModelCommand));

    public string? CurrentModelName
    {
        get => GetValue(CurrentModelNameProperty);
        set => SetValue(CurrentModelNameProperty, value);
    }

    public string? CurrentModelArchitecture
    {
        get => GetValue(CurrentModelArchitectureProperty);
        set => SetValue(CurrentModelArchitectureProperty, value);
    }

    public bool HasBaseModel
    {
        get => GetValue(HasBaseModelProperty);
        set => SetValue(HasBaseModelProperty, value);
    }

    public string? BaseModelName
    {
        get => GetValue(BaseModelNameProperty);
        set => SetValue(BaseModelNameProperty, value);
    }

    public string? BaseModelArchitecture
    {
        get => GetValue(BaseModelArchitectureProperty);
        set => SetValue(BaseModelArchitectureProperty, value);
    }

    public bool HasDerivedModels
    {
        get => GetValue(HasDerivedModelsProperty);
        set => SetValue(HasDerivedModelsProperty, value);
    }

    public int DerivedModelCount
    {
        get => GetValue(DerivedModelCountProperty);
        set => SetValue(DerivedModelCountProperty, value);
    }

    public ObservableCollection<ModelEntry>? DerivedModels
    {
        get => GetValue(DerivedModelsProperty);
        set => SetValue(DerivedModelsProperty, value);
    }

    public bool HasNoLineage
    {
        get => GetValue(HasNoLineageProperty);
        set => SetValue(HasNoLineageProperty, value);
    }

    public ICommand? NavigateToBaseModelCommand
    {
        get => GetValue(NavigateToBaseModelCommandProperty);
        set => SetValue(NavigateToBaseModelCommandProperty, value);
    }

    public ICommand? NavigateToDerivedModelCommand
    {
        get => GetValue(NavigateToDerivedModelCommandProperty);
        set => SetValue(NavigateToDerivedModelCommandProperty, value);
    }

    public ModelLineageView()
    {
        InitializeComponent();
        DerivedModels = new ObservableCollection<ModelEntry>();
    }
}
