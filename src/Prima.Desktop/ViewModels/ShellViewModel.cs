using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;
using Microsoft.Extensions.DependencyInjection;
using Prima.Desktop.Data;
using Prima.Desktop.Models;
using Prima.Desktop.Services;
using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace Prima.Desktop.ViewModels;

public partial class ShellViewModel : ViewModelBase
{
    private readonly INavigationService _navigationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly ISettingsRepository _settingsRepository;
    private AppSettings? _settings;

    [ObservableProperty] private WorkspaceViewModel? _currentWorkspace;
    [ObservableProperty] private string _currentTitle = "Prima";
    [ObservableProperty] private NavigationItem? _selectedNavItem;

    public ObservableCollection<NavigationItem> NavigationItems { get; } = new();
    public GpuMonitorViewModel GpuMonitor { get; }

    public ShellViewModel(
        INavigationService navigationService,
        IServiceProvider serviceProvider,
        GpuMonitorViewModel gpuMonitorViewModel,
        ISettingsRepository settingsRepository)
    {
        _navigationService = navigationService;
        _serviceProvider = serviceProvider;
        GpuMonitor = gpuMonitorViewModel;
        _settingsRepository = settingsRepository;

        _navigationService.NavigationChanged += OnNavigationChanged;

        InitializeNavigation();

        // Load settings and navigate to last workspace or training by default
        _ = InitializeWorkspaceAsync();
    }

    private async Task InitializeWorkspaceAsync()
    {
        _settings = await _settingsRepository.LoadAsync();

        // Always start on Home tab
        _navigationService.NavigateTo("home");
    }

    private void InitializeNavigation()
    {
        // Home
        AddNavigationItem("Home", MaterialIconKind.Home, "home", typeof(HomeViewModel));

        NavigationItems.Add(new NavigationItem { IsSeparator = true });

        // Main workspaces
        AddNavigationItem("Training", MaterialIconKind.School, "training", typeof(TrainingViewModel));
        AddNavigationItem("Fine-Tuning", MaterialIconKind.Tune, "finetuning", typeof(FineTuningViewModel));
        AddNavigationItem("Inference", MaterialIconKind.Chat, "inference", typeof(InferenceViewModel));

        NavigationItems.Add(new NavigationItem { IsSeparator = true });

        // Libraries
        AddNavigationItem("Models", MaterialIconKind.Database, "models", typeof(ModelLibraryViewModel));
        AddNavigationItem("Data", MaterialIconKind.Folder, "data", typeof(DataLibraryViewModel));
        AddNavigationItem("Convert", MaterialIconKind.SwapHorizontal, "conversion", typeof(ConversionViewModel));

        NavigationItems.Add(new NavigationItem { IsSeparator = true });

        // Settings
        AddNavigationItem("Settings", MaterialIconKind.Cog, "settings", typeof(SettingsViewModel));
    }

    private void AddNavigationItem(string label, MaterialIconKind icon, string key, Type viewModelType)
    {
        var workspace = (WorkspaceViewModel)_serviceProvider.GetRequiredService(viewModelType);
        _navigationService.RegisterWorkspace(workspace);

        NavigationItems.Add(new NavigationItem
        {
            Label = label,
            Icon = icon,
            NavigationKey = key,
            Workspace = workspace
        });
    }

    [RelayCommand]
    private void NavigateTo(NavigationItem? item)
    {
        if (item?.NavigationKey != null)
        {
            _navigationService.NavigateTo(item.NavigationKey);
        }
    }

    // Keyboard shortcut commands
    [RelayCommand]
    private void NavigateToHome() => _navigationService.NavigateTo("home");

    [RelayCommand]
    private void NavigateToTraining() => _navigationService.NavigateTo("training");

    [RelayCommand]
    private void NavigateToFineTuning() => _navigationService.NavigateTo("finetuning");

    [RelayCommand]
    private void NavigateToInference() => _navigationService.NavigateTo("inference");

    [RelayCommand]
    private void NavigateToModels() => _navigationService.NavigateTo("models");

    [RelayCommand]
    private void NavigateToData() => _navigationService.NavigateTo("data");

    [RelayCommand]
    private void NavigateToConversion() => _navigationService.NavigateTo("conversion");

    [RelayCommand]
    private void NavigateToSettings() => _navigationService.NavigateTo("settings");

    private void OnNavigationChanged(WorkspaceViewModel? workspace)
    {
        CurrentWorkspace = workspace;
        CurrentTitle = workspace?.Title ?? "Prima";

        // Update selected nav item and IsSelected state for all items
        foreach (var item in NavigationItems)
        {
            var isMatch = item.NavigationKey == workspace?.NavigationKey;
            item.IsSelected = isMatch;
            if (isMatch)
            {
                SelectedNavItem = item;
            }
        }

        // Save last workspace to settings (fire and forget)
        if (_settings != null && workspace?.NavigationKey != null)
        {
            _settings.LastWorkspace = workspace.NavigationKey;
            _ = _settingsRepository.SaveAsync(_settings);
        }
    }

    protected override void OnDispose()
    {
        _navigationService.NavigationChanged -= OnNavigationChanged;
        GpuMonitor.Dispose();
    }
}

public partial class NavigationItem : ObservableObject
{
    [ObservableProperty] private string _label = string.Empty;
    [ObservableProperty] private MaterialIconKind _icon;
    [ObservableProperty] private string? _navigationKey;
    [ObservableProperty] private bool _isSeparator;
    [ObservableProperty] private bool _isSelected;
    public WorkspaceViewModel? Workspace { get; set; }
}
