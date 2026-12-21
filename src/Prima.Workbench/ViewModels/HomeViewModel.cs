using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prima.Workbench.Data;
using Prima.Workbench.Services;
using Prima.Workbench.Utilities;

namespace Prima.Workbench.ViewModels;

public partial class HomeViewModel : WorkspaceViewModel
{
    public override string Title => "Home";
    public override string NavigationKey => "home";

    private readonly INavigationService? _navigationService;
    private readonly IModelRepository? _modelRepository;
    private readonly IDatasetRepository? _datasetRepository;

    /// <summary>Models in the library, as of the last visit to this screen.</summary>
    [ObservableProperty] private int _modelCount;

    /// <summary>Datasets in the library, as of the last visit to this screen.</summary>
    [ObservableProperty] private int _datasetCount;

    /// <summary>Design-time / test constructor.</summary>
    public HomeViewModel()
    {
    }

    public HomeViewModel(INavigationService navigationService, IModelRepository modelRepository, IDatasetRepository datasetRepository)
    {
        _navigationService = navigationService;
        _modelRepository = modelRepository;
        _datasetRepository = datasetRepository;
    }

    public override async void OnNavigatedTo()
    {
        try
        {
            base.OnNavigatedTo();
            if (_modelRepository == null || _datasetRepository == null)
            {
                return;
            }

            int models = 0;
            await foreach (ModelEntry _ in _modelRepository.GetAllAsync())
            {
                models++;
            }

            int datasets = 0;
            await foreach (DatasetEntry _ in _datasetRepository.GetAllAsync())
            {
                datasets++;
            }

            ModelCount = models;
            DatasetCount = datasets;
        }
        catch (Exception ex)
        {
            AppLog.Problem("Could not count the library", ex);
        }
    }

    public string AppVersion => ProductVersion.Display;
    public string Copyright => "(c)2026 Joel Christner";
    public string RepositoryUrl => WebLinks.Repository;
    public string LicenseUrl => WebLinks.License;

    public string AppDescription =>
        "Prima is a desktop application for training, fine-tuning, and running small GPT-style language models " +
        "on your own hardware. Create a model from scratch with your own text, adapt an existing model to a new task, " +
        "chat with it, and export it to GGUF or ONNX. Prima watches your GPU temperature while it works and pauses " +
        "training before your hardware overheats.";

    [RelayCommand]
    private void GoTo(string? navigationKey)
    {
        if (!string.IsNullOrEmpty(navigationKey))
        {
            _navigationService?.NavigateTo(navigationKey);
        }
    }

    [RelayCommand]
    private void OpenRepository()
    {
        WebLinks.Open(RepositoryUrl);
    }

    [RelayCommand]
    private void OpenLicense()
    {
        WebLinks.Open(LicenseUrl);
    }
}
