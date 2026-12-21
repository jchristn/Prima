using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Prima.Workbench.Data;
using Prima.Workbench.Models;
using Prima.Workbench.Services;
using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace Prima.Workbench.ViewModels;

public partial class ShellViewModel : ViewModelBase
{
    private readonly INavigationService _navigationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly ISettingsRepository _settingsRepository;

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

        // Always start on Home
        _navigationService.NavigateTo("home");
    }

    private void InitializeNavigation()
    {
        AddNavigationItem("Home", "home", typeof(HomeViewModel), "Ctrl+H");

        NavigationItems.Add(new NavigationItem { IsSeparator = true, Label = "WORKSPACES" });
        AddNavigationItem("Training", "training", typeof(TrainingViewModel), "Ctrl+1");
        AddNavigationItem("Fine-Tuning", "finetuning", typeof(FineTuningViewModel), "Ctrl+2");
        AddNavigationItem("Inference", "inference", typeof(InferenceViewModel), "Ctrl+3");

        NavigationItems.Add(new NavigationItem { IsSeparator = true, Label = "LIBRARY" });
        AddNavigationItem("Models", "models", typeof(ModelLibraryViewModel), "Ctrl+4");
        AddNavigationItem("Data", "data", typeof(DataLibraryViewModel), "Ctrl+5");
        AddNavigationItem("Convert", "conversion", typeof(ConversionViewModel), "Ctrl+6");

        NavigationItems.Add(new NavigationItem { IsSeparator = true });
        AddNavigationItem("Settings", "settings", typeof(SettingsViewModel), "Ctrl+,");
    }

    private void AddNavigationItem(string label, string key, Type viewModelType, string? shortcut = null)
    {
        var workspace = (WorkspaceViewModel)_serviceProvider.GetRequiredService(viewModelType);
        _navigationService.RegisterWorkspace(workspace);

        NavigationItems.Add(new NavigationItem
        {
            Label = label,
            NavigationKey = key,
            Shortcut = shortcut,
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
        if (workspace?.NavigationKey != null)
        {
            _ = SaveLastWorkspaceAsync(workspace.NavigationKey);
        }
    }

    private async Task SaveLastWorkspaceAsync(string navigationKey)
    {
        try
        {
            await _settingsRepository.UpdateAsync(s => s.LastWorkspace = navigationKey);
        }
        catch (IOException ex)
        {
            Utilities.AppLog.Detail($"Could not save the last workspace: {ex.Message}");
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
    [ObservableProperty] private string? _navigationKey;
    [ObservableProperty] private bool _isSeparator;
    [ObservableProperty] private bool _isSelected;
    public WorkspaceViewModel? Workspace { get; set; }

    /// <summary>Keyboard shortcut shown in the navigation tooltip (e.g. "Ctrl+1").</summary>
    public string? Shortcut { get; set; }

    /// <summary>Tooltip text for the navigation rail: label plus shortcut.</summary>
    public string ToolTipText => string.IsNullOrEmpty(Shortcut) ? Label : $"{Label}  ({Shortcut})";
}
