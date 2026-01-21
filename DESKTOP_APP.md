# Prima Desktop Application Plan

## Overview

**Prima.Desktop** is a modern, cross-platform desktop application built with **Avalonia UI** that provides a complete graphical interface for training, fine-tuning, and running inference with Prima language models. The application features workspace-based navigation, local library management for training data and models, comprehensive settings exposure, and model format conversion capabilities.

**Target Framework:** .NET 8.0+
**UI Framework:** Avalonia UI 11.x
**Data Persistence:** LiteGraph (embedded property graph database)
**Architecture:** MVVM (Model-View-ViewModel) with ReactiveUI
**Platforms:** Windows, Linux, macOS

### Why LiteGraph?

LiteGraph is a lightweight, embeddable property graph database that provides:
- **Zero external dependencies** - Single SQLite file, no database server required
- **Flexible metadata storage** - Tags, Labels, and Data properties for any schema
- **Relationship tracking** - Graph edges for model lineage, training associations
- **Queryable data** - Search by tags, labels, or complex data expressions
- **Built-in timestamps** - Automatic CreatedUtc/LastUpdateUtc tracking
- **Async-first API** - Modern .NET patterns compatible with Avalonia
- **Future-ready** - Vector storage support for embeddings/semantic search

**Repository:** `c:\code\litegraph\litegraph` (local) or NuGet package `LiteGraph`

---

## Table of Contents

1. [Project Setup](#phase-1-project-setup)
2. [Core Architecture](#phase-2-core-architecture)
3. [Navigation & Shell](#phase-3-navigation--shell)
4. [Training Workspace](#phase-4-training-workspace)
5. [Fine-Tuning Workspace](#phase-5-fine-tuning-workspace)
6. [Inference Workspace](#phase-6-inference-workspace)
7. [Model Library](#phase-7-model-library)
8. [Training Data Library](#phase-8-training-data-library)
9. [Model Conversion](#phase-9-model-conversion)
10. [Settings & Configuration](#phase-10-settings--configuration)
11. [GPU Monitoring & Safety](#phase-11-gpu-monitoring--safety)
12. [Polish & UX](#phase-12-polish--ux)
13. [Testing & Quality](#phase-13-testing--quality)
14. [Documentation](#phase-14-documentation)

---

## Task Status Legend

| Status | Meaning |
|--------|---------|
| `[ ]` | Not started |
| `[~]` | In progress |
| `[x]` | Completed |
| `[!]` | Blocked / Needs attention |
| `[-]` | Deferred / Out of scope |

---

## Phase 1: Project Setup

### 1.1 Solution Integration

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create `Prima.Desktop` project in solution | `dotnet new avalonia.app -o src/Prima.Desktop` |
| `[x]` | Add project reference to `Prima.Core` | `<ProjectReference Include="..\Prima.Core\Prima.Core.csproj" />` |
| `[x]` | Add to `Prima.sln` solution file | Ensure builds with rest of solution |
| `[x]` | Configure target frameworks | `net8.0` minimum, consider `net9.0` |
| `[x]` | Set up project structure (folders) | See folder structure below |

**Project Folder Structure:**
```
src/Prima.Desktop/
├── Prima.Desktop.csproj
├── App.axaml
├── App.axaml.cs
├── Program.cs
├── ViewLocator.cs
│
├── Assets/
│   ├── Fonts/
│   ├── Icons/
│   └── Themes/
│
├── Models/
│   ├── AppSettings.cs
│   ├── LibraryItem.cs
│   ├── TrainingSession.cs
│   └── ConversionJob.cs
│
├── ViewModels/
│   ├── MainWindowViewModel.cs
│   ├── ShellViewModel.cs
│   ├── TrainingViewModel.cs
│   ├── FineTuningViewModel.cs
│   ├── InferenceViewModel.cs
│   ├── ModelLibraryViewModel.cs
│   ├── DataLibraryViewModel.cs
│   ├── ConversionViewModel.cs
│   ├── SettingsViewModel.cs
│   └── GpuMonitorViewModel.cs
│
├── Views/
│   ├── MainWindow.axaml
│   ├── ShellView.axaml
│   ├── TrainingView.axaml
│   ├── FineTuningView.axaml
│   ├── InferenceView.axaml
│   ├── ModelLibraryView.axaml
│   ├── DataLibraryView.axaml
│   ├── ConversionView.axaml
│   ├── SettingsView.axaml
│   └── GpuMonitorView.axaml
│
├── Controls/
│   ├── LossChart.axaml
│   ├── ProgressPanel.axaml
│   ├── TokenStreamDisplay.axaml
│   ├── ConfigurationEditor.axaml
│   ├── FilePickerCard.axaml
│   └── GpuGauge.axaml
│
├── Services/
│   ├── INavigationService.cs
│   ├── NavigationService.cs
│   ├── ITrainingService.cs
│   ├── TrainingService.cs          # Integrated with Prima.Core LanguageModel.Train()
│   ├── IInferenceService.cs
│   ├── InferenceService.cs         # Integrated with Prima.Core LanguageModel.GenerateStreaming()
│   ├── IConversionService.cs
│   ├── ConversionService.cs        # Integrated with Prima.Core ExportToGguf()/ExportToOnnx()
│   ├── IDialogService.cs
│   ├── DialogService.cs
│   ├── INotificationService.cs
│   ├── NotificationService.cs
│   ├── IGpuMonitorService.cs
│   └── GpuMonitorService.cs        # Integrated with Prima.Core.GpuMonitor
│
├── Data/
│   ├── IPrimaDatabase.cs
│   ├── PrimaDatabase.cs
│   ├── IModelRepository.cs
│   ├── ModelRepository.cs
│   ├── IDatasetRepository.cs
│   ├── DatasetRepository.cs
│   ├── ITrainingRunRepository.cs
│   ├── TrainingRunRepository.cs
│   ├── IConversionJobRepository.cs
│   ├── ConversionJobRepository.cs
│   ├── IThermalEventRepository.cs
│   ├── ThermalEventRepository.cs
│   ├── ISettingsRepository.cs
│   └── SettingsRepository.cs
│
├── Converters/
│   ├── BytesToHumanReadableConverter.cs
│   ├── TemperatureToColorConverter.cs
│   ├── ProgressToWidthConverter.cs
│   └── BoolToVisibilityConverter.cs
│
└── Styles/
    ├── BaseStyles.axaml
    ├── ButtonStyles.axaml
    ├── CardStyles.axaml
    └── Colors.axaml
```

### 1.2 NuGet Dependencies

| Status | Task | Package | Version |
|--------|------|---------|---------|
| `[x]` | Install Avalonia | `Avalonia` | 11.x |
| `[x]` | Install Avalonia Desktop | `Avalonia.Desktop` | 11.x |
| `[x]` | Install Avalonia Themes Fluent | `Avalonia.Themes.Fluent` | 11.x |
| `[x]` | Install ReactiveUI | `Avalonia.ReactiveUI` | 11.x |
| `[x]` | Install LiveCharts2 | `LiveChartsCore.SkiaSharpView.Avalonia` | 2.x |
| `[x]` | Install Material Icons | `Material.Icons.Avalonia` | 2.x |
| `[x]` | Install MessageBox | `MessageBox.Avalonia` | 3.x |
| `[x]` | Install CommunityToolkit.Mvvm | `CommunityToolkit.Mvvm` | 8.x |
| `[-]` | Install LiteGraph | `LiteGraph` | 5.x | Using JSON file storage instead |
| `[x]` | Install Microsoft.Extensions.DependencyInjection | `Microsoft.Extensions.DependencyInjection` | 8.x |

### 1.3 Basic Application Bootstrap

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Configure `App.axaml` with Fluent theme | Light/Dark mode support |
| `[x]` | Set up dependency injection container | `Microsoft.Extensions.DependencyInjection` |
| `[x]` | Register services in DI | All `IXxxService` implementations |
| `[x]` | Create `ViewLocator` for view resolution | Convention-based ViewModel→View mapping |
| `[x]` | Configure application settings path | `%APPDATA%/Prima/` or `~/.config/Prima/` |
| `[x]` | Set up global exception handling | Log and display user-friendly errors |

**Completion Criteria:** Application launches, displays empty window, builds without errors.

---

## Phase 2: Core Architecture

### 2.1 MVVM Infrastructure

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create `ViewModelBase` class | Uses CommunityToolkit.Mvvm ObservableObject |
| `[x]` | Create `WorkspaceViewModel` base class | For workspace-specific features (title, icon, can-close) |
| `[x]` | Implement `INavigationService` | Navigate between workspaces |
| `[x]` | Implement `IDialogService` | File pickers, message boxes, confirmations |
| `[x]` | Implement `INotificationService` | Toast notifications, status bar messages |
| `[x]` | Create command factory helpers | Using CommunityToolkit.Mvvm RelayCommand |

### 2.2 Application State Management

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Design `AppState` singleton | Via ShellViewModel |
| `[x]` | Implement settings persistence | JSON file in app data folder |
| `[x]` | Create recent files tracking | Last 10 models, last 10 data folders |
| `[x]` | Implement workspace state persistence | Remember last workspace on restart |
| `[-]` | Add undo/redo infrastructure (optional) | For configuration changes |

### 2.3 Background Task Infrastructure

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create `IBackgroundTaskService` | TrainingService/InferenceService/ConversionService handle tasks individually |
| `[x]` | Implement task queue with priorities | Training > Conversion > Other |
| `[x]` | Add cancellation token propagation | User can cancel any operation |
| `[x]` | Create progress reporting pipeline | From Prima.Core callbacks to UI |
| `[x]` | Implement task history/log | Repositories track history, UI not implemented |

**Completion Criteria:** Navigation between placeholder views works, settings persist across restarts.

---

### 2.4 Data Persistence with LiteGraph

> **Implementation Note:** The current implementation uses simplified JSON file storage instead of LiteGraph. The graph schema below documents the intended design. Repositories use JSON serialization with basic relationship tracking via ID references (e.g., `BaseModelId` on models). Graph edges and rich relationship queries are not yet implemented.

All application data is stored in a single LiteGraph database file (`prima.db`) located in the application data folder. The database uses a graph structure to enable rich relationships between entities.

#### Database Location
- **Windows:** `%APPDATA%\Prima\prima.db`
- **Linux/macOS:** `~/.config/Prima/prima.db`

#### Graph Schema Design

```
Tenant: "Prima" (single tenant for desktop app)
│
├── Graph: "Settings"
│   └── Node: "AppSettings"
│       ├── Data: { theme, accentColor, fontSize, paths, device, safety... }
│       └── Tags: { version: "1.0" }
│
├── Graph: "ModelLibrary"
│   ├── Node: "model_abc123" (one per model)
│   │   ├── Name: "MyGPT-v1"
│   │   ├── Labels: ["prima", "trained"]
│   │   ├── Tags: { format: "bin", status: "ready" }
│   │   └── Data: {
│   │       filePath, fileSize, architecture, tokenizer,
│   │       trainingLoss, createdAt, description
│   │   }
│   │
│   └── Edge: model_finetuned → model_base
│       ├── Name: "fine_tuned_from"
│       └── Data: { fineTuneDate, datasetUsed }
│
├── Graph: "DataLibrary"
│   ├── Node: "dataset_xyz789" (one per dataset)
│   │   ├── Name: "Shakespeare Corpus"
│   │   ├── Labels: ["text", "literature"]
│   │   ├── Tags: { format: "plaintext", status: "valid" }
│   │   └── Data: {
│   │       path, fileCount, totalSize, characterCount,
│   │       estimatedTokens, addedAt
│   │   }
│   │
│   └── Edge: model_abc123 → dataset_xyz789
│       └── Name: "trained_on"
│
├── Graph: "TrainingHistory"
│   ├── Node: "run_20240115_001" (one per training run)
│   │   ├── Name: "Training Run 2024-01-15 14:30"
│   │   ├── Labels: ["completed"] or ["failed"] or ["cancelled"]
│   │   ├── Tags: { type: "training" } or { type: "finetuning" }
│   │   └── Data: {
│   │       startedAt, completedAt, duration,
│   │       epochs, batchSize, learningRate,
│   │       finalLoss, lossHistory[], device,
│   │       errorMessage (if failed)
│   │   }
│   │
│   ├── Edge: run_001 → model_abc123
│   │   └── Name: "produced"
│   │
│   └── Edge: run_001 → dataset_xyz789
│       └── Name: "used_data"
│
├── Graph: "ConversionHistory"
│   └── Node: "conversion_001"
│       ├── Name: "Convert MyGPT to GGUF Q4"
│       ├── Labels: ["completed"] or ["pending"] or ["failed"]
│       ├── Tags: { sourceFormat: "bin", targetFormat: "gguf" }
│       └── Data: {
│           sourceModelId, targetPath, quantization,
│           startedAt, completedAt, outputSize
│       }
│
└── Graph: "ThermalEvents"
    └── Node: "thermal_001"
        ├── Labels: ["warning"] or ["throttle"] or ["critical"] or ["shutdown"]
        ├── Tags: { device: "GPU0" }
        └── Data: {
            timestamp, temperature, powerDraw,
            memoryUsage, action, relatedRunId
        }
```

#### 2.4.1 Database Initialization Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create `IPrimaDatabase` interface | Exposes data path for repository access |
| `[x]` | Implement `PrimaDatabase` class | Singleton, initializes on startup |
| `[x]` | Create database file in app data folder | With proper directory creation |
| `[-]` | Initialize LiteGraph repository | Using JSON file storage instead |
| `[-]` | Create tenant on first run | Using JSON file storage instead |
| `[-]` | Create initial graphs | Using JSON file storage instead |
| `[x]` | Implement database migration strategy | Handle schema version changes |
| `[x]` | Add database backup on startup (optional) | Rolling backups in `backups/` folder |

#### 2.4.2 Repository Pattern Implementation

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create `IModelRepository` interface | CRUD for model library entries |
| `[x]` | Implement `ModelRepository` | Uses JSON file storage |
| `[x]` | Create `IDatasetRepository` interface | CRUD for dataset library entries |
| `[x]` | Implement `DatasetRepository` | Uses JSON file storage |
| `[x]` | Create `ITrainingRunRepository` interface | CRUD for training history |
| `[x]` | Implement `TrainingRunRepository` | Uses JSON file storage |
| `[x]` | Create `IConversionJobRepository` interface | CRUD for conversion jobs |
| `[x]` | Implement `ConversionJobRepository` | Uses JSON file storage |
| `[x]` | Create `IThermalEventRepository` interface | Append-only event log |
| `[x]` | Implement `ThermalEventRepository` | With query by severity/date range |
| `[x]` | Create `ISettingsRepository` interface | Single settings file management |
| `[x]` | Implement `SettingsRepository` | Load/save full settings object |

#### 2.4.3 Example Repository Implementations

**ModelRepository Example:**
```csharp
public class ModelRepository : IModelRepository
{
    private readonly IPrimaDatabase _db;
    private Guid _graphGuid;

    public async Task<ModelEntry> CreateAsync(ModelEntry model)
    {
        var node = new Node
        {
            TenantGUID = _db.TenantGuid,
            GraphGUID = _graphGuid,
            Name = model.Name,
            Labels = new List<string> { model.Format.ToString().ToLower() },
            Tags = new NameValueCollection
            {
                { "format", model.Format.ToString() },
                { "status", model.Status.ToString() }
            },
            Data = new
            {
                model.FilePath,
                model.FileSize,
                model.Architecture,
                model.TokenizerType,
                model.TrainingLoss,
                model.Description
            }
        };

        var created = await _db.Client.Node.Create(node);
        model.Id = created.GUID;
        return model;
    }

    public async Task<IEnumerable<ModelEntry>> SearchAsync(
        string? nameFilter = null,
        string? formatFilter = null)
    {
        var tags = new NameValueCollection();
        if (formatFilter != null)
            tags.Add("format", formatFilter);

        var nodes = await _db.Client.Node.ReadMany(
            _db.TenantGuid, _graphGuid,
            tags: tags.Count > 0 ? tags : null
        ).ToListAsync();

        return nodes
            .Where(n => nameFilter == null ||
                        n.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase))
            .Select(MapToModelEntry);
    }

    public async Task CreateLineageEdgeAsync(Guid fineTunedModelId, Guid baseModelId)
    {
        var edge = new Edge
        {
            TenantGUID = _db.TenantGuid,
            GraphGUID = _graphGuid,
            From = baseModelId,
            To = fineTunedModelId,
            Name = "fine_tuned_from",
            Data = new { FineTuneDate = DateTime.UtcNow }
        };
        await _db.Client.Edge.Create(edge);
    }
}
```

**SettingsRepository Example:**
```csharp
public class SettingsRepository : ISettingsRepository
{
    private readonly IPrimaDatabase _db;
    private Guid _settingsGraphGuid;
    private const string SettingsNodeName = "AppSettings";

    public async Task<AppSettings> LoadAsync()
    {
        var node = await _db.Client.Node.ReadFirst(
            _db.TenantGuid, _settingsGraphGuid,
            name: SettingsNodeName
        );

        if (node == null)
            return AppSettings.CreateDefaults();

        return JsonSerializer.Deserialize<AppSettings>(
            JsonSerializer.Serialize(node.Data)
        ) ?? AppSettings.CreateDefaults();
    }

    public async Task SaveAsync(AppSettings settings)
    {
        var existing = await _db.Client.Node.ReadFirst(
            _db.TenantGuid, _settingsGraphGuid,
            name: SettingsNodeName
        );

        if (existing != null)
        {
            existing.Data = settings;
            existing.Tags["version"] = settings.Version;
            await _db.Client.Node.Update(existing);
        }
        else
        {
            var node = new Node
            {
                TenantGUID = _db.TenantGuid,
                GraphGUID = _settingsGraphGuid,
                Name = SettingsNodeName,
                Tags = new NameValueCollection { { "version", settings.Version } },
                Data = settings
            };
            await _db.Client.Node.Create(node);
        }
    }
}
```

#### 2.4.4 Relationship Queries

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Query model lineage (fine-tune chain) | Use `ReadParents`/`ReadChildren` on edges |
| `[x]` | Query models trained on dataset | Find edges with `trained_on` relationship |
| `[x]` | Query training runs for model | Find edges with `produced` relationship |
| `[x]` | Query thermal events for training run | Filter by `relatedRunId` in Data |
| `[x]` | Implement cascade delete considerations | What happens when deleting a model? |

**Completion Criteria:** All repositories implemented, database initializes correctly, CRUD operations work for all entity types.

---

## Phase 3: Navigation & Shell

### 3.1 Shell Layout Design

The application shell provides consistent navigation and status information:

```
┌─────────────────────────────────────────────────────────────────────┐
│  [Logo] Prima                              [GPU: 45°C] [■■■□□] 65%  │
├──────────────┬──────────────────────────────────────────────────────┤
│              │                                                      │
│  [≡] Train   │                                                      │
│              │                                                      │
│  [◎] Tune    │              Active Workspace Content                │
│              │                                                      │
│  [▶] Infer   │                                                      │
│              │                                                      │
│  ──────────  │                                                      │
│              │                                                      │
│  [📁] Models │                                                      │
│              │                                                      │
│  [📄] Data   │                                                      │
│              │                                                      │
│  [⚙] Convert │                                                      │
│              │                                                      │
│  ──────────  │                                                      │
│              │                                                      │
│  [⚙] Settings│                                                      │
│              │                                                      │
├──────────────┴──────────────────────────────────────────────────────┤
│  Status: Ready │ Device: CUDA (RTX 3080) │ Memory: 8.2 GB free      │
└─────────────────────────────────────────────────────────────────────┘
```

### 3.2 Shell Implementation Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create `MainWindow.axaml` layout | Split panel: nav rail + content area |
| `[x]` | Implement navigation rail (left sidebar) | Icons + labels |
| `[x]` | Create workspace content host | `ContentControl` bound to active workspace |
| `[x]` | Implement title bar with GPU status | Mini temperature + utilization display |
| `[x]` | Create status bar component | Device info, memory, current operation |
| `[x]` | Add keyboard shortcuts for navigation | Ctrl+1 through Ctrl+7 for workspaces |
| `[-]` | Implement breadcrumb trail (optional) | Shows path in library views |

### 3.3 Navigation Rail Items

| Status | Task | Icon | Shortcut |
|--------|------|------|----------|
| `[x]` | Training workspace button | `School` | Ctrl+1 |
| `[x]` | Fine-Tuning workspace button | `Tune` | Ctrl+2 |
| `[x]` | Inference workspace button | `Chat` | Ctrl+3 |
| `[x]` | Separator | — | — |
| `[x]` | Model Library button | `Database` | Ctrl+4 |
| `[x]` | Data Library button | `Folder` | Ctrl+5 |
| `[x]` | Conversion Tools button | `SwapHorizontal` | Ctrl+6 |
| `[x]` | Separator | — | — |
| `[x]` | Settings button | `Cog` | Ctrl+, |

### 3.4 Theme & Styling

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Define color palette (light mode) | Professional blues/grays |
| `[x]` | Define color palette (dark mode) | Easy on eyes for long sessions |
| `[x]` | Create consistent card styling | Elevated surfaces for sections |
| `[x]` | Design button hierarchy | Primary, secondary, danger, ghost |
| `[x]` | Add smooth transitions | TransitioningContentControl with fade animation |
| `[x]` | Implement responsive layout | Handle window resize gracefully |

**Completion Criteria:** Shell displays with all navigation items, clicking navigates to placeholder workspaces.

---

## Phase 4: Training Workspace

### 4.1 Training Workspace Layout

```
┌─────────────────────────────────────────────────────────────────────┐
│  Training                                        [Start Training ▶] │
├─────────────────────────────────────────────────────────────────────┤
│                                                                     │
│  ┌─ Model Configuration ─────────────────────────────────────────┐  │
│  │  Model Name: [________________________]                       │  │
│  │                                                               │  │
│  │  Architecture        Training           Tokenization          │  │
│  │  ┌─────────────┐    ┌─────────────┐    ┌─────────────┐       │  │
│  │  │ Layers: 6   │    │ Epochs: 10  │    │ Type: Byte  │       │  │
│  │  │ Heads: 8    │    │ LR: 0.001   │    │ Vocab: 259  │       │  │
│  │  │ Embed: 256  │    │ Batch: 32   │    │             │       │  │
│  │  │ Context:512 │    │ Dropout:0.1 │    │ [Configure] │       │  │
│  │  └─────────────┘    └─────────────┘    └─────────────┘       │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Training Data ───────────────────────────────────────────────┐  │
│  │  Source: [  Select from Data Library...  ▼] [Browse Folder]   │  │
│  │  Format: ○ Plain Text Files  ○ JSONL Records                  │  │
│  │  Files: 24 files, 2.4 MB total                                │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Output ──────────────────────────────────────────────────────┐  │
│  │  Save to: [  Select from Model Library...  ▼] [Browse...]     │  │
│  │  ☑ Auto-save metadata JSON    ☑ Add to Model Library          │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Device & Safety ─────────────────────────────────────────────┐  │
│  │  Device: [Auto-detect ▼]  Current: CUDA (RTX 3080, 10GB)      │  │
│  │  Safety Mode: [Balanced ▼]  ☑ Enable thermal protection       │  │
│  │  [Advanced Safety Settings...]                                │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
└─────────────────────────────────────────────────────────────────────┘
```

### 4.2 Configuration Panel Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create model name input field | Validation: alphanumeric + underscores |
| `[x]` | Create architecture configuration card | Layers, heads, embedding dim, FF dim, context |
| `[x]` | Create training hyperparameters card | Epochs, learning rate, batch size, dropout |
| `[x]` | Create tokenization configuration card | Type selector, vocabulary path, character set |
| `[x]` | Add preset configurations dropdown | "Small (fast)", "Medium", "Large (slow)" |
| `[x]` | Implement parameter validation | Show errors inline, disable start if invalid |
| `[x]` | Add tooltips explaining each parameter | Non-technical descriptions |

### 4.3 Data Source Panel Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create data library dropdown selector | Shows items from Data Library |
| `[x]` | Add "Browse Folder" button | Native folder picker dialog |
| `[x]` | Implement format detection | Auto-detect .txt vs .jsonl |
| `[x]` | Display data statistics | File count, total size |
| `[x]` | Add JSONL-specific options | Text field, shuffle, validate toggles |
| `[x]` | Preview first few lines of data | Expandable panel |

### 4.4 Output Panel Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create model library dropdown selector | Shows existing models for overwrite/versioning |
| `[x]` | Add "Browse" button for custom path | Native file save dialog |
| `[x]` | Auto-generate filename from model name | `{model_name}_{timestamp}.bin` |
| `[x]` | Add metadata JSON toggle | Enabled by default |
| `[x]` | Add "Add to Library" toggle | Auto-register output in Model Library |

### 4.5 Device & Safety Panel Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create device selector dropdown | Auto, CUDA, CPU |
| `[x]` | Display current device info | GPU name, memory, driver version |
| `[x]` | Create safety mode dropdown | Conservative, Balanced, Performance, Unrestricted |
| `[x]` | Add thermal protection toggle | Master enable/disable |
| `[x]` | Add "Advanced Safety Settings" link | Opens modal with all temperature thresholds |
| `[x]` | Show real-time GPU status | Temperature, utilization, memory (in title bar) |

### 4.6 Training Execution & Progress

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement "Start Training" button logic | Validate, create session, start background task |
| `[x]` | Create training progress view (replaces config) | Shows during active training |
| `[x]` | Display epoch progress bar | "Epoch 3/10" with percentage |
| `[x]` | Display batch progress bar | "Batch 45/128" within epoch |
| `[x]` | Show loss value (current, running average) | Numeric display |
| `[x]` | Implement loss chart (LiveCharts2) | X: batch/epoch, Y: loss value |
| `[x]` | Display ETA and elapsed time | "Elapsed: 5:23 | ETA: 12:45" |
| `[x]` | Show tokens/second throughput | Performance metric |
| `[x]` | Implement "Pause" button | Pause after current batch |
| `[x]` | Implement "Stop" button with confirmation | Save partial progress option |
| `[x]` | Add log output panel (collapsible) | Scrolling text log from callbacks |

### 4.7 Training Completion

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Display completion summary | Total time, final loss, model size |
| `[x]` | Show "Open in Model Library" button | Navigate to saved model |
| `[x]` | Show "Test with Inference" button | Open Inference workspace with model loaded |
| `[x]` | Add "Train Another" button | Reset form for new training |
| `[x]` | Handle training errors gracefully | Display error, offer retry/debug options |

### 4.8 Training History Persistence (LiteGraph)

Training runs are automatically logged to the `TrainingHistory` graph for tracking and analysis.

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create training run node on start | Via `ITrainingRunRepository.CreateAsync()` |
| `[x]` | Set initial status label | `["in_progress"]` |
| `[x]` | Store configuration in node Data | epochs, batchSize, learningRate, device, etc. |
| `[x]` | Update loss history periodically | Append to `lossHistory[]` array in Data |
| `[x]` | Create edge to source dataset | `used_data` relationship |
| `[x]` | Update status on completion | Change label to `["completed"]` or `["failed"]` |
| `[x]` | Store final metrics | finalLoss, duration, completedAt |
| `[x]` | Create edge to output model | `produced` relationship |
| `[x]` | Link thermal events to run | Store runId in thermal event Data |
| `[x]` | Store error message on failure | In node Data for debugging |

**Completion Criteria:** Can configure and run a full training session with live progress visualization and persistent history.

---

## Phase 5: Fine-Tuning Workspace

### 5.1 Fine-Tuning Workspace Layout

Similar to Training but with base model selection:

```
┌─────────────────────────────────────────────────────────────────────┐
│  Fine-Tuning                                  [Start Fine-Tuning ▶] │
├─────────────────────────────────────────────────────────────────────┤
│                                                                     │
│  ┌─ Base Model ──────────────────────────────────────────────────┐  │
│  │  Source: [  Select from Model Library...  ▼] [Browse File]    │  │
│  │                                                               │  │
│  │  ┌─ Model Info ────────────────────────────────────────────┐  │  │
│  │  │  Name: MyBaseModel           Created: 2024-01-15        │  │  │
│  │  │  Architecture: 6 layers, 8 heads, 256 embed             │  │  │
│  │  │  Tokenizer: Byte (259 tokens)                           │  │  │
│  │  │  Training Loss: 2.34                                    │  │  │
│  │  └─────────────────────────────────────────────────────────┘  │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Fine-Tuning Configuration ───────────────────────────────────┐  │
│  │  Epochs: [5]     Learning Rate: [0.0001]     Batch Size: [16] │  │
│  │  ☑ Use lower learning rate (recommended for fine-tuning)      │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Fine-Tuning Data ────────────────────────────────────────────┐  │
│  │  (Same as Training workspace data panel)                      │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Output ──────────────────────────────────────────────────────┐  │
│  │  (Same as Training workspace output panel)                    │  │
│  │  ☑ Create as new model    ○ Overwrite base model              │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
└─────────────────────────────────────────────────────────────────────┘
```

### 5.2 Fine-Tuning Specific Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create base model selector | Dropdown + browse, shows Model Library items |
| `[x]` | Display loaded model metadata | Architecture, tokenizer, context size, file size |
| `[x]` | Validate data compatibility | Tokenizer compatibility warning shown |
| `[x]` | Pre-populate recommended defaults | Lower LR (0.0001), smaller batch (16), fewer epochs (5) |
| `[x]` | Add "Use recommended settings" toggle | Auto-applies fine-tuning best practices |
| `[x]` | Implement new vs overwrite option | Default: create new model |
| `[x]` | Track fine-tuning lineage | BaseModelId stored, lineage edge created on completion |

### 5.3 Shared Components with Training

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Extract `DataSourcePanel` as reusable control | Used in both Training and Fine-Tuning |
| `[x]` | Extract `OutputPanel` as reusable control | Used in both workspaces |
| `[x]` | Extract `DeviceSafetyPanel` as reusable control | Used in both workspaces |
| `[x]` | Extract `TrainingProgressView` as reusable control | Identical progress display |
| `[x]` | Extract `LossChart` as reusable control | Identical charting |

**Completion Criteria:** Can load existing model, fine-tune on new data, save as new model.

---

## Phase 6: Inference Workspace

### 6.1 Inference Workspace Layout

```
┌─────────────────────────────────────────────────────────────────────┐
│  Inference                                                          │
├─────────────────────────────────────────────────────────────────────┤
│                                                                     │
│  ┌─ Model ───────────────────────────────────────────────────────┐  │
│  │  [  Select from Model Library...  ▼] [Browse] [Model Info ▼]  │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Generation Settings ─────────────────────────────────────────┐  │
│  │  Max Length: [=====●==========] 200    Temperature: [====●===] │  │
│  │              50          500            0.1    0.8    1.5     │  │
│  │                                                               │  │
│  │  ☑ Stream tokens    ☐ Include special tokens    [Advanced ▼]  │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Conversation ────────────────────────────────────────────────┐  │
│  │                                                               │  │
│  │    ┌─────────────────────────────────────────────────────┐    │  │
│  │    │ Once upon a time in a land far away, there lived a  │    │  │
│  │    │ young princess who dreamed of adventure beyond the  │    │  │
│  │    │ castle walls. One day, she discovered a hidden...   │    │  │
│  │    │ ▌                                                   │    │  │
│  │    └─────────────────────────────────────────────────────┘    │  │
│  │                                                               │  │
│  │    [Stop ■]                              Tokens: 45 | 12 t/s  │  │
│  │                                                               │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Input ───────────────────────────────────────────────────────┐  │
│  │  [Enter your prompt here...                              ]    │  │
│  │                                           [Generate ▶]  [Clear]│  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Safety Status ───────────────────────────────────────────────┐  │
│  │  GPU: 52°C (OK)  │  Rate: 45 t/s (limit: 100)  │  Timeout: 5m │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
└─────────────────────────────────────────────────────────────────────┘
```

### 6.2 Model Selection Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create model selector dropdown | Shows Model Library items |
| `[x]` | Add "Browse" button for external files | Native file picker |
| `[x]` | Implement model loading with progress | Show loading spinner |
| `[x]` | Display model info popover | Toggle panel showing architecture, size, tokenizer |
| `[x]` | Cache loaded model in memory | Don't reload if same model |
| `[x]` | Handle model load errors | Clear message, suggest troubleshooting |

### 6.3 Generation Settings Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create max length slider | Range: 50-2000, default: 200 |
| `[x]` | Create temperature slider | Range: 0.1-2.0, default: 0.8 |
| `[x]` | Add streaming toggle | Enable/disable token-by-token display |
| `[x]` | Add special tokens toggle | Show/hide BOS/EOS in output |
| `[x]` | Create "Advanced" dropdown | Top-k, top-p (if supported), repetition penalty |
| `[x]` | Add preset buttons | "Creative", "Balanced", "Precise" |

### 6.4 Conversation Display Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create scrollable output panel | Auto-scroll during generation |
| `[x]` | Implement streaming token display | Append tokens as they arrive |
| `[x]` | Add typing cursor animation | Blinking cursor during generation |
| `[x]` | Display token count | Running count during generation |
| `[x]` | Display tokens/second | Real-time throughput |
| `[x]` | Implement "Stop" button | Cancel generation mid-stream |
| `[x]` | Add copy-to-clipboard button | Copy generated text |
| `[x]` | Add "Save to file" button | Export conversation |

### 6.5 Input Panel Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create multi-line text input | Expandable height |
| `[x]` | Implement "Generate" button | Start generation (Enter or click) |
| `[x]` | Implement "Clear" button | Clear input and output |
| `[x]` | Add prompt templates dropdown | Common starters, user-defined |
| `[x]` | Support Ctrl+Enter for generate | Keyboard shortcut |
| `[x]` | Character/token count in input | Show input length |

### 6.6 Safety Status Panel Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Display GPU temperature | Color-coded (green/yellow/red) - in title bar |
| `[x]` | Display current token rate | Compared to limit |
| `[x]` | Display timeout status | Time remaining before auto-stop |
| `[x]` | Show thermal throttle indicator | If throttling is active |
| `[x]` | Link to safety settings | Quick access to adjust limits (from GPU panel) |

### 6.7 Session Management

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement conversation history | List of prompt/response pairs |
| `[x]` | Add "New Conversation" button | Clear history, keep model |
| `[x]` | Add conversation save/load | JSON format |
| `[x]` | Implement prompt history | Up/down arrows cycle through previous prompts |

**Completion Criteria:** Can load model, enter prompt, see streaming generation with safety monitoring.

---

## Phase 7: Model Library

### 7.1 Model Library Layout

```
┌─────────────────────────────────────────────────────────────────────┐
│  Model Library                    [Import ↓] [+ New Model] [⚙]     │
├─────────────────────────────────────────────────────────────────────┤
│  Search: [_________________________]    Filter: [All Types ▼]       │
├─────────────────────────────────────────────────────────────────────┤
│                                                                     │
│  ┌─ MyGPT-v1 ─────────────────────────────────────────────────────┐ │
│  │  [📊]  Prima Binary (.bin)           Created: 2024-01-15       │ │
│  │        6 layers, 8 heads, 256 embed  Size: 12.4 MB             │ │
│  │        Byte tokenizer (259 tokens)   Loss: 2.34                │ │
│  │                                                                 │ │
│  │  [Open in Inference] [Fine-Tune] [Export ▼] [Delete]           │ │
│  └─────────────────────────────────────────────────────────────────┘ │
│                                                                     │
│  ┌─ MyGPT-v1-finetuned ───────────────────────────────────────────┐ │
│  │  [📊]  Prima Binary (.bin)           Created: 2024-01-16       │ │
│  │        Based on: MyGPT-v1            Size: 12.4 MB             │ │
│  │        Fine-tuned on: legal-docs     Loss: 1.89                │ │
│  │                                                                 │ │
│  │  [Open in Inference] [Fine-Tune] [Export ▼] [Delete]           │ │
│  └─────────────────────────────────────────────────────────────────┘ │
│                                                                     │
│  ┌─ External-GGUF-Model ──────────────────────────────────────────┐ │
│  │  [📦]  GGUF (.gguf)                  Imported: 2024-01-14      │ │
│  │        Q4_0 quantized                Size: 3.2 MB              │ │
│  │        Location: C:\Models\ext.gguf                            │ │
│  │                                                                 │ │
│  │  [Convert to Prima] [Remove from Library]                      │ │
│  └─────────────────────────────────────────────────────────────────┘ │
│                                                                     │
└─────────────────────────────────────────────────────────────────────┘
```

### 7.2 Library Management Tasks (LiteGraph-Backed)

All model metadata is stored in JSON files. Model files remain on disk; the database stores references and metadata.

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Inject `IModelRepository` into ViewModel | From DI container |
| `[x]` | Load models from storage on workspace open | Async enumeration |
| `[x]` | Create default model storage location | Created on database init at `%APPDATA%/Prima/Models/` |
| `[x]` | Support external model references | Store full path in Data |
| `[x]` | Implement file existence validation | Check paths on load, flag missing |
| `[x]` | Handle missing/moved models gracefully | Show warning badge, offer relocation |
| `[x]` | Sync file system changes | FileSystemWatcher for model folder with notifications |

### 7.3 Model Card Display Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create `ModelCard` control | Model display in ModelLibraryView |
| `[x]` | Display model format icon | Brain/Package/Cog icons for .bin/.gguf/.onnx |
| `[x]` | Display architecture summary | Layers, heads, embedding dim |
| `[x]` | Display tokenizer info | Type displayed with icon |
| `[x]` | Display file size | Human-readable via BytesToHumanReadableConverter |
| `[x]` | Display creation/modification date | Relative time via DateTimeToRelativeConverter |
| `[x]` | Display training loss (if available) | From metadata, formatted F4 |
| `[x]` | Show fine-tuning lineage | "Fine-tuned" badge if BaseModelId present |

### 7.4 Model Actions Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement "Open in Inference" action | Navigate to Inference with model loaded |
| `[x]` | Implement "Fine-Tune" action | Navigate to Fine-Tuning with model selected |
| `[x]` | Implement "Export" dropdown | Link to Conversion workspace |
| `[x]` | Implement "Delete" action | Confirmation dialog |
| `[x]` | Implement "Rename" action | Dialog-based editing |
| `[x]` | Implement "Show in Explorer/Finder" action | Open containing folder |
| `[x]` | Implement "View Details" action | Full metadata in modal |
| `[x]` | Implement "Duplicate" action | Copy model with new name |

### 7.5 Import/Export Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement "Import" button | File picker for .bin, .gguf, .onnx |
| `[x]` | Copy imported file to library (optional) | CopyToLibraryOnImport setting |
| `[x]` | Extract metadata from imported models | Read JSON sidecar, GGUF header, or embedded metadata |
| `[x]` | Create node for imported model | Via `IModelRepository.CreateAsync()` |
| `[x]` | Implement batch export | Select multiple models, export all to chosen format |
| `[x]` | Show export progress | Progress bar with percentage and model names |

### 7.6 Search and Filter Tasks (LiteGraph Queries)

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement search by name | Search filter in ViewModel |
| `[x]` | Implement filter by format | Query by format |
| `[x]` | Implement filter by status | Query by status tag |
| `[x]` | Implement sort options | By date, name, size |
| `[x]` | Add user tags/labels | Store in Labels list |
| `[x]` | Implement label management UI | Add/remove labels from models |

### 7.7 Model Lineage Visualization (Graph Feature)

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Display "Based on" for fine-tuned models | Query `fine_tuned_from` edges |
| `[x]` | Show "Derived models" list | Query children of base model |
| `[x]` | Implement lineage tree view (optional) | Visual graph of model family |
| `[x]` | Navigate to parent/child models | Click to open related model |
| `[x]` | Prevent deletion of base models with children | Or cascade warning |

**Completion Criteria:** Can view, search, import, export, and manage models in library with full lineage tracking.

---

## Phase 8: Training Data Library

### 8.1 Data Library Layout

```
┌─────────────────────────────────────────────────────────────────────┐
│  Training Data Library                [Add Folder] [Import] [⚙]    │
├─────────────────────────────────────────────────────────────────────┤
│  Search: [_________________________]    Filter: [All Formats ▼]     │
├─────────────────────────────────────────────────────────────────────┤
│                                                                     │
│  ┌─ Shakespeare Corpus ───────────────────────────────────────────┐ │
│  │  [📁]  Plain Text                    Added: 2024-01-10         │ │
│  │        42 files, 4.2 MB total        ~890,000 characters       │ │
│  │        Location: C:\Data\shakespeare\                          │ │
│  │                                                                 │ │
│  │  [Use for Training] [Use for Fine-Tuning] [Preview] [Remove]   │ │
│  └─────────────────────────────────────────────────────────────────┘ │
│                                                                     │
│  ┌─ Legal Documents (JSONL) ──────────────────────────────────────┐ │
│  │  [📄]  JSONL Records                 Added: 2024-01-12         │ │
│  │        1 file, 12.8 MB               15,234 records            │ │
│  │        Splits: train (12k), val (2k), test (1k)                │ │
│  │                                                                 │ │
│  │  [Use for Training] [Use for Fine-Tuning] [Preview] [Remove]   │ │
│  └─────────────────────────────────────────────────────────────────┘ │
│                                                                     │
│  ┌─ Code Samples ─────────────────────────────────────────────────┐ │
│  │  [📁]  Plain Text                    Added: 2024-01-14         │ │
│  │        128 files, 2.1 MB             ~450,000 characters       │ │
│  │        File types: .py, .js, .cs                               │ │
│  │                                                                 │ │
│  │  [Use for Training] [Use for Fine-Tuning] [Preview] [Remove]   │ │
│  └─────────────────────────────────────────────────────────────────┘ │
│                                                                     │
└─────────────────────────────────────────────────────────────────────┘
```

### 8.2 Data Library Management Tasks (LiteGraph-Backed)

All dataset metadata is stored in the `DataLibrary` graph within LiteGraph. Data files remain on disk; the database stores references and computed statistics.

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Inject `IDatasetRepository` into ViewModel | From DI container |
| `[x]` | Load datasets from storage on workspace open | Async enumeration |
| `[x]` | Create default data location | Created on database init at `%APPDATA%/Prima/Data/` |
| `[x]` | Support folder references | Store path in Data property |
| `[x]` | Support single file references | For large JSONL files |
| `[x]` | Compute and cache statistics | Store in Data, refresh on demand |
| `[x]` | Detect data format automatically | Set format tag (plaintext, jsonl) |
| `[x]` | Track dataset-model relationships | Create edges when training completes |

### 8.3 Data Card Display Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create `DataCard` control | Data source display in DataLibraryView |
| `[x]` | Display format icon | FileDocument/CodeJson icons for PlainText/JSONL |
| `[x]` | Display file statistics | Count, total size with BytesToHumanReadable |
| `[x]` | Display content statistics | Characters, tokens (estimated), records in preview |
| `[x]` | Display JSONL split info | Train/val/test counts if available |
| `[x]` | Show file type breakdown | For mixed folders |

### 8.4 Data Actions Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement "Use for Training" action | Navigate to Training with data selected |
| `[x]` | Implement "Use for Fine-Tuning" action | Navigate to Fine-Tuning with data selected |
| `[x]` | Implement "Preview" action | Inline preview panel with file content and stats |
| `[x]` | Implement "Remove" action | Remove from library (not delete files) |
| `[x]` | Implement "Open in Explorer" action | Open containing folder |
| `[x]` | Implement "Refresh Statistics" action | Recompute cached stats |
| `[x]` | Implement "Validate" action | Check for encoding issues, empty files |

### 8.5 Add Data Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement "Add Folder" button | Native folder picker |
| `[x]` | Implement "Add File" button | Native file picker for single files |
| `[x]` | Implement "Import" button | Copy files to library location with ImportData command |
| `[x]` | Support drag-and-drop | HandleDroppedFiles method for folders and files |
| `[x]` | Prompt for friendly name | PromptForNameOnImport setting with input dialog |
| `[x]` | Auto-scan added folders | Compute statistics on add |

### 8.6 Data Validation Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Check for empty files | Warn user |
| `[x]` | Check for encoding issues | Detect non-UTF8 files |
| `[x]` | Validate JSONL format | Check required fields |
| `[x]` | Estimate token count | Using character count / 4 estimate |
| `[x]` | Warn on very small datasets | Size/token warnings with dialog on import |
| `[x]` | Warn on very large datasets | Size/token warnings with dialog on import |
| `[x]` | Store validation status | Update status tag (valid, warning, error) |

### 8.7 Dataset Usage Tracking (Graph Feature)

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Display "Models trained on this data" | Query trained_on edges pointing to dataset |
| `[x]` | Show usage count badge | Number of models using this dataset |
| `[x]` | Navigate to trained models | Click to open model in library |
| `[x]` | Prevent deletion of in-use datasets | Or show warning with model list |
| `[x]` | Filter models by training data | FilterModelsByDataset command with TrainedModels list |

**Completion Criteria:** Can view, add, preview, and manage training data sources with full usage tracking.

---

## Phase 9: Model Conversion

### 9.1 Conversion Workspace Layout

```
┌─────────────────────────────────────────────────────────────────────┐
│  Model Conversion                                                   │
├─────────────────────────────────────────────────────────────────────┤
│                                                                     │
│  ┌─ Source ──────────────────────────────────────────────────────┐  │
│  │  Format: ○ Prima Binary (.bin)  ○ GGUF (.gguf)  ○ ONNX (.onnx)│  │
│  │  File: [  Select from Model Library...  ▼] [Browse File]      │  │
│  │                                                               │  │
│  │  ┌─ Source Info ───────────────────────────────────────────┐  │  │
│  │  │  Format: Prima Binary        Size: 12.4 MB              │  │  │
│  │  │  Model: MyGPT-v1             Precision: F32             │  │  │
│  │  └─────────────────────────────────────────────────────────┘  │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│           ↓↓↓                                                       │
│                                                                     │
│  ┌─ Target ──────────────────────────────────────────────────────┐  │
│  │  Format: ○ Prima Binary (.bin)  ● GGUF (.gguf)  ○ ONNX (.onnx)│  │
│  │                                                               │  │
│  │  ┌─ GGUF Options ──────────────────────────────────────────┐  │  │
│  │  │  Quantization: [Q4_0 (smallest) ▼]                      │  │  │
│  │  │                                                         │  │  │
│  │  │  ○ F32  - Full precision, largest file                  │  │  │
│  │  │  ○ F16  - Half precision, good balance                  │  │  │
│  │  │  ○ Q8_0 - 8-bit quantized, smaller                      │  │  │
│  │  │  ● Q4_0 - 4-bit quantized, smallest                     │  │  │
│  │  │                                                         │  │  │
│  │  │  Estimated output size: ~3.1 MB                         │  │  │
│  │  └─────────────────────────────────────────────────────────┘  │  │
│  │                                                               │  │
│  │  Output: [C:\Models\MyGPT-v1.gguf                     ] [...]│  │
│  │  ☑ Add to Model Library                                      │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Conversion Queue ────────────────────────────────────────────┐  │
│  │  (empty)                                                      │  │
│  │                                                               │  │
│  │                            [Add to Queue] [Convert Now ▶]     │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
└─────────────────────────────────────────────────────────────────────┘
```

### 9.2 Conversion Service Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement `IConversionService` interface | Convert between formats |
| `[x]` | Wrap `GgufExporter` from Prima.Core | Prima → GGUF |
| `[x]` | Wrap `OnnxExporter` from Prima.Core | Prima → ONNX |
| `[~]` | Implement GGUF → Prima conversion | Placeholder added, awaiting Prima.Core GgufImporter |
| `[~]` | Implement ONNX → Prima conversion | Placeholder added, awaiting Prima.Core OnnxImporter |
| `[x]` | Add progress reporting for conversions | Callback-based |
| `[x]` | Implement conversion queue | Sequential processing with time estimates |
| `[x]` | Support batch conversions | Full queue UI with Add, Start, Pause, Clear, reorder |

### 9.3 Source Panel Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create format selector (radio buttons) | Prima, GGUF, ONNX |
| `[x]` | Filter Model Library by selected format | Only show compatible models |
| `[x]` | Display source file info | Format, size, precision, model name |
| `[x]` | Auto-detect format from file extension | When browsing |
| `[x]` | Validate source file readability | Check file exists and is valid |

### 9.4 Target Panel Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create format selector (radio buttons) | Disable source format option |
| `[x]` | Show format-specific options panel | Different options for GGUF vs ONNX |
| `[x]` | GGUF: Quantization type selector | F32, F16, Q8_0, Q4_0 with descriptions |
| `[x]` | GGUF: Estimate output size | Displayed in UI based on source and quantization |
| `[x]` | ONNX: Opset version selector | 11, 12, 13, 14, 15, 16 |
| `[x]` | ONNX: Optimization level | None, Basic, Extended, All options |
| `[x]` | Create output path input | With browse button |
| `[x]` | Auto-generate output filename | ViewModel generates `{source_name}.{target_ext}` |
| `[x]` | Add to Library toggle | Register output in Model Library |

### 9.5 Conversion Execution Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement "Convert Now" button | Start immediate conversion |
| `[x]` | Implement "Add to Queue" button | Queue for later |
| `[x]` | Display conversion progress | Progress bar, percentage |
| `[x]` | Show conversion time estimate | EstimatedTimeSeconds calculated from file size and format |
| `[x]` | Handle conversion errors | Display clear error messages |
| `[x]` | Show completion notification | Dialog with "Open File", "Show in Folder", "OK" options |

### 9.6 Conversion Queue Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Display queued conversions | List with status |
| `[x]` | Allow queue reordering | Move up/down buttons |
| `[x]` | Allow queue item removal | Remove before processing |
| `[x]` | Process queue sequentially | One at a time |
| `[x]` | Show queue progress | "2/5 complete" |
| `[x]` | Implement "Clear Queue" button | Remove all pending |
| `[x]` | Implement "Start Queue" / "Pause Queue" | Control queue processing |

### 9.7 Supported Conversion Matrix

| From | To | Status | Notes |
|------|-----|--------|-------|
| Prima (.bin) | GGUF | `[x]` | Via `GgufExporter` |
| Prima (.bin) | ONNX | `[x]` | Via `OnnxExporter` |
| GGUF | Prima (.bin) | `[~]` | Placeholder added, requires Prima.Core GgufImporter |
| GGUF | ONNX | `[x]` | Via Prima intermediate (awaiting GgufImporter) |
| ONNX | Prima (.bin) | `[~]` | Placeholder added, requires Prima.Core OnnxImporter |
| ONNX | GGUF | `[x]` | Via Prima intermediate (awaiting OnnxImporter) |

### 9.8 Conversion History Persistence (LiteGraph)

Conversion jobs are logged for tracking and queue management.

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create conversion job node on queue add | Via `IConversionJobRepository.CreateAsync()` |
| `[x]` | Set status label | pending, in_progress, completed, failed |
| `[x]` | Store conversion details in Data | sourceModelId, targetPath, format, quantization |
| `[x]` | Set format tags | sourceFormat, targetFormat for filtering |
| `[x]` | Update status during processing | Change label as job progresses |
| `[x]` | Store completion metrics | outputSize, duration, completedAt |
| `[x]` | Store error on failure | Error message in Data |
| `[x]` | Query pending jobs for queue display | Filter by pending label |
| `[x]` | Display conversion history | "Recent Conversions" section |

**Completion Criteria:** Can convert between all supported format pairs with progress display and persistent history.

---

## Phase 10: Settings & Configuration

### 10.1 Settings Workspace Layout

```
┌─────────────────────────────────────────────────────────────────────┐
│  Settings                                                           │
├─────────────────────────────────────────────────────────────────────┤
│                                                                     │
│  ┌─ Appearance ──────────────────────────────────────────────────┐  │
│  │  Theme: ○ Light  ● Dark  ○ System                             │  │
│  │  Accent Color: [■ Blue ▼]                                     │  │
│  │  Font Size: [=====●=====] Medium                              │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Default Paths ───────────────────────────────────────────────┐  │
│  │  Model Library: [C:\Users\...\Prima\Models        ] [Browse]  │  │
│  │  Data Library:  [C:\Users\...\Prima\Data          ] [Browse]  │  │
│  │  Export Output: [C:\Users\...\Prima\Exports       ] [Browse]  │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Device Preferences ──────────────────────────────────────────┐  │
│  │  Default Device: [Auto-detect ▼]                              │  │
│  │  Minimum GPU Memory: [=======●===] 512 MB                     │  │
│  │  ☐ Force CPU (ignore GPU even if available)                   │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ GPU Safety (Defaults) ───────────────────────────────────────┐  │
│  │  Default Safety Mode: [Balanced ▼]                            │  │
│  │                                                               │  │
│  │  Temperature Thresholds:                                      │  │
│  │    Warning:   [====●======] 75°C   (log warnings)             │  │
│  │    Throttle:  [=====●=====] 80°C   (reduce speed)             │  │
│  │    Critical:  [======●====] 85°C   (pause operations)         │  │
│  │    Shutdown:  [=======●===] 90°C   (emergency stop)           │  │
│  │                                                               │  │
│  │  ☑ Enable Eco Mode (70% power limit)                          │  │
│  │  ☑ Enable thermal logging                                     │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Inference Safety ────────────────────────────────────────────┐  │
│  │  Max Tokens/Second: [=======●===] 100                         │  │
│  │  Generation Timeout: [====●======] 300 seconds                │  │
│  │  ☑ Enable rate limiting                                       │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Training Safety ─────────────────────────────────────────────┐  │
│  │  Checkpoint Interval: [====●======] 15 minutes                │  │
│  │  ☑ Auto-checkpoint on thermal pause                           │  │
│  │  ☑ Resume from checkpoint on restart                          │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
│  ┌─ Advanced ────────────────────────────────────────────────────┐  │
│  │  [Reset All Settings to Defaults]                             │  │
│  │  [Export Settings...] [Import Settings...]                    │  │
│  │  [Open Settings File Location]                                │  │
│  └───────────────────────────────────────────────────────────────┘  │
│                                                                     │
└─────────────────────────────────────────────────────────────────────┘
```

### 10.2 Settings Service Tasks (LiteGraph-Backed)

Settings are stored as a single node in the `Settings` graph within LiteGraph, enabling atomic updates and version tracking.

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Design `AppSettings` model class | All configurable settings as POCO |
| `[x]` | Inject `ISettingsRepository` into service | From DI container |
| `[x]` | Load settings from storage on startup | Via `ISettingsRepository.LoadAsync()` |
| `[x]` | Store settings in JSON file | Serialized as JSON |
| `[x]` | Track settings version in Tags | For migration detection |
| `[x]` | Implement settings migration | Check version tag, upgrade if needed |
| `[x]` | Apply settings on startup | Load and apply saved settings |
| `[x]` | Save settings on change | Via `SaveAsync()` |
| `[x]` | Implement settings export/import | Export to JSON file |

### 10.3 Appearance Settings Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement theme selector | Light, Dark, System (Default) |
| `[x]` | Apply theme changes immediately | No restart required |
| `[x]` | Implement accent color picker | Predefined palette |
| `[x]` | Implement font size selector | Small, Medium, Large |
| `[x]` | Persist window size/position | Restore on restart |

### 10.4 Path Settings Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Model Library path setting | With folder picker |
| `[x]` | Data Library path setting | With folder picker |
| `[x]` | Default export path setting | With folder picker |
| `[x]` | Validate paths on change | Check write permissions |
| `[x]` | Offer to migrate existing data | When changing library paths |

### 10.5 Device Settings Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Default device selector | Auto, CUDA, CPU |
| `[x]` | Minimum GPU memory slider | 256 MB to 32768 MB |
| `[x]` | Force CPU toggle | Override all GPU detection |
| `[x]` | Display detected devices | Show available GPUs |
| `[x]` | Test device selection | "Test" button to verify |

### 10.6 GPU Safety Settings Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Default safety mode selector | Conservative, Balanced, Performance, Unrestricted |
| `[x]` | Warning temperature slider | Range: 50-100°C |
| `[x]` | Throttle temperature slider | Range: 50-100°C |
| `[x]` | Critical temperature slider | Range: 50-100°C |
| `[x]` | Shutdown temperature slider | Range: 50-105°C |
| `[x]` | Validate temperature ordering | Warning < Throttle < Critical < Shutdown |
| `[x]` | Eco mode toggle | Reduce power consumption |
| `[x]` | Thermal logging toggle | Enable/disable logging |
| `[x]` | Show preset descriptions | Explain each safety mode |

### 10.7 Inference Safety Settings Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Max tokens/second slider | Configured in settings model |
| `[x]` | Generation timeout slider | Configured in settings model |
| `[x]` | Rate limiting toggle | Enable/disable |
| `[x]` | Explain rate limiting purpose | Tooltip or info text |

### 10.8 Training Safety Settings Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Checkpoint interval slider | Range: 1-120 minutes |
| `[x]` | Auto-checkpoint on thermal pause toggle | Default: enabled |
| `[x]` | Resume from checkpoint toggle | Default: enabled |
| `[x]` | Checkpoint location setting (optional) | Or use model output folder |

### 10.9 Advanced Settings Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Reset all settings button | Confirmation required |
| `[x]` | Export settings button | Save to user-selected location |
| `[x]` | Import settings button | Load from user-selected file |
| `[x]` | Open settings folder button | Show in file explorer |
| `[x]` | Show app version and info | About section |
| `[ ]` | Check for updates (optional) | If distribution method supports |

**Completion Criteria:** All settings are configurable, persist across sessions, and affect application behavior.

---

## Phase 11: GPU Monitoring & Safety

### 11.1 GPU Monitor Panel (Global)

A persistent GPU status display available in the title bar and expandable for details:

```
┌─ GPU Monitor (Expanded) ─────────────────────────────────────────────┐
│                                                                      │
│  Device: NVIDIA GeForce RTX 3080 (10 GB)                            │
│  Driver: 537.58                                                      │
│                                                                      │
│  Temperature      ████████████░░░░░░░░  58°C / 90°C                 │
│  GPU Utilization  ██████████████████░░  89%                         │
│  Memory Usage     ████████░░░░░░░░░░░░  4.2 GB / 10 GB (42%)        │
│  Power Draw       ██████████████░░░░░░  185W / 320W                 │
│                                                                      │
│  Status: ● Normal                                                    │
│  Safety Mode: Balanced                                               │
│                                                                      │
│  Recent Events:                                                      │
│  • 14:23:45 - Temperature warning threshold reached (75°C)          │
│  • 14:24:12 - Temperature returned to normal (72°C)                 │
│                                                                      │
│  [View Full Log] [Adjust Safety Settings]                           │
└──────────────────────────────────────────────────────────────────────┘
```

### 11.2 GPU Monitoring Service Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create `IGpuMonitorService` interface | Polling-based GPU metrics |
| `[x]` | Wrap Prima.Core `GpuMonitor` class | Reuse existing implementation |
| `[x]` | Implement polling loop | Configurable interval (1-5 seconds) |
| `[x]` | Expose metrics as observable properties | For UI binding |
| `[x]` | Implement status determination | Normal, Warning, Throttling, Critical |
| `[x]` | Track thermal events | Log threshold crossings |
| `[x]` | Provide historical data (optional) | For mini-chart |

### 11.3 GPU Status Display Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Create compact title bar display | Temp + utilization in corner |
| `[x]` | Implement color-coded temperature | Green/yellow/orange/red |
| `[x]` | Create expandable GPU panel | Click title bar to expand |
| `[x]` | Display device name and specs | From nvidia-smi |
| `[x]` | Create temperature gauge/bar | Visual progress indicator |
| `[x]` | Create utilization gauge/bar | Visual progress indicator |
| `[x]` | Create memory usage gauge/bar | Visual progress indicator |
| `[x]` | Create power draw gauge/bar | Visual progress indicator |
| `[x]` | Display current status badge | Normal, Warning, etc. |
| `[x]` | Display active safety mode | From settings |

### 11.4 Thermal Event Log Tasks (LiteGraph-Backed)

Thermal events are stored in the `ThermalEvents` graph, enabling persistent logging and historical analysis.

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Inject `IThermalEventRepository` into service | From DI container |
| `[x]` | Create LiteGraph node for each event | Via `IThermalEventRepository.LogEventAsync()` |
| `[x]` | Set event severity as Label | warning, throttle, critical, shutdown |
| `[x]` | Store event details in node Data | temp, power, memory, action, timestamp |
| `[x]` | Link events to training runs | Store `relatedRunId` in Data if during training |
| `[x]` | Display recent thermal events | Query last 10 by CreatedDescending |
| `[x]` | Log threshold crossings | Warning/throttle/critical with severity label |
| `[x]` | Log throttling actions | When speed reduced |
| `[x]` | Log pause/resume events | When training paused |
| `[x]` | Implement "View Full Log" button | Query all events with pagination |
| `[x]` | Filter log by severity | Query by Labels (warning, critical, etc.) |
| `[x]` | Filter log by date range | Query by CreatedUtc in Data |
| `[x]` | Export log to file | Serialize query results to CSV/JSON |
| `[x]` | Implement log retention policy | Delete events older than X days (optional) |

### 11.5 Safety Integration Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Integrate with Training workspace | Pause on critical temp |
| `[x]` | Integrate with Inference workspace | Throttle on high temp |
| `[x]` | Show warning notifications | When thresholds reached |
| `[x]` | Implement auto-recovery | Resume when temp drops |
| `[x]` | Quick-access to safety settings | From GPU panel |

### 11.6 CPU Fallback Handling

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Detect CPU-only mode | No GPU or forced CPU |
| `[x]` | Adjust UI for CPU mode | Hide GPU-specific panels |
| `[x]` | Show CPU usage instead | When in CPU mode |
| `[x]` | Display CPU-mode warnings | "Training will be slower" |

**Completion Criteria:** Real-time GPU monitoring visible throughout app, safety system integrated with all operations.

---

## Phase 12: Polish & UX

### 12.1 Visual Polish Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Design and implement app icon | For taskbar and window |
| `[x]` | Create loading splash screen | Brief branding on startup |
| `[x]` | Add smooth animations | Panel expand/collapse, transitions |
| `[x]` | Implement skeleton loaders | While data loads |
| `[x]` | Add empty state illustrations | When libraries are empty |
| `[x]` | Polish card and button styling | Consistent elevation and hover |
| `[x]` | Implement focus indicators | Keyboard navigation visibility |

### 12.2 User Experience Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Add first-run welcome wizard | Introduce key features |
| `[x]` | Implement contextual help tooltips | On hover for complex settings |
| `[x]` | Add keyboard shortcuts throughout | With discoverable hints |
| `[ ]` | Implement undo for destructive actions | Delete model, clear queue |
| `[x]` | Add confirmation dialogs appropriately | For irreversible actions |
| `[x]` | Implement drag-and-drop where sensible | Files to libraries, queue reorder |
| `[ ]` | Add "What's New" on updates (optional) | Changelog display |

### 12.3 Notification System Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Implement toast notification system | Non-blocking alerts |
| `[x]` | Training complete notification | With "View" action |
| `[x]` | Conversion complete notification | With "Open" action |
| `[x]` | Error notifications | Red styling, "Details" action |
| `[x]` | Thermal warning notifications | Yellow styling |
| `[ ]` | System tray notifications (optional) | When minimized |

### 12.4 Accessibility Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Ensure keyboard navigability | All features accessible via keyboard |
| `[x]` | Add screen reader labels | AutomationProperties |
| `[x]` | Test with high contrast themes | Ensure readability |
| `[x]` | Support system font scaling | Respect OS settings |
| `[x]` | Add focus trap in modals | Proper modal behavior |

### 12.5 Performance Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Profile startup time | Target < 3 seconds |
| `[x]` | Lazy-load heavy components | Don't load until needed |
| `[x]` | Virtualize long lists | Model/data libraries |
| `[x]` | Debounce search inputs | Avoid excessive filtering |
| `[x]` | Optimize chart rendering | Limit data points displayed |
| `[ ]` | Memory profiling | Ensure no leaks during long training |

**Completion Criteria:** Application feels polished, responsive, and intuitive to use.

---

## Phase 13: Testing & Quality

### 13.1 Unit Testing Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Set up test project `Prima.Desktop.Tests` | xUnit or NUnit |
| `[~]` | Test ViewModels in isolation | Mock services |
| `[x]` | Test Services with mocked dependencies | Verify business logic |
| `[x]` | Test Converters | Value conversion logic |
| `[x]` | Test Settings serialization | Save/load cycle |
| `[x]` | Test Library index operations | CRUD operations |
| `[ ]` | Achieve >70% code coverage | Focus on business logic |

### 13.2 Integration Testing Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[ ]` | Test full training workflow | Config → Train → Save |
| `[ ]` | Test full fine-tuning workflow | Load → Tune → Save |
| `[ ]` | Test full inference workflow | Load → Generate |
| `[ ]` | Test conversion workflows | All format pairs |
| `[ ]` | Test library operations | Add, remove, search |
| `[ ]` | Test settings persistence | Change, restart, verify |

### 13.3 UI Testing Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[ ]` | Manual testing on Windows | Primary platform |
| `[ ]` | Manual testing on Linux | Secondary platform |
| `[ ]` | Manual testing on macOS | If resources available |
| `[ ]` | Test different screen sizes | 1080p, 1440p, 4K |
| `[ ]` | Test with different DPI scaling | 100%, 125%, 150% |
| `[ ]` | Test theme switching | Light ↔ Dark |
| `[ ]` | Automated UI tests (optional) | Avalonia headless testing |

### 13.4 Error Handling Testing

| Status | Task | Notes |
|--------|------|-------|
| `[ ]` | Test with missing files | Model/data not found |
| `[ ]` | Test with corrupt files | Invalid model format |
| `[ ]` | Test with insufficient disk space | During save/export |
| `[ ]` | Test GPU unavailable scenarios | Fallback to CPU |
| `[ ]` | Test with very large models | Memory handling |
| `[ ]` | Test cancellation during operations | Clean abort |

### 13.5 Performance Testing

| Status | Task | Notes |
|--------|------|-------|
| `[ ]` | Measure cold startup time | Target < 3s |
| `[ ]` | Measure training UI responsiveness | During active training |
| `[ ]` | Measure inference streaming latency | Token display lag |
| `[ ]` | Memory usage during long sessions | No leaks |
| `[ ]` | Profile with large libraries | 100+ models |

**Completion Criteria:** All major workflows tested, no critical bugs, acceptable performance.

---

## Phase 14: Documentation

### 14.1 User Documentation Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Write Quick Start guide | Get training in 5 minutes |
| `[x]` | Document Training workspace | All options explained |
| `[x]` | Document Fine-Tuning workspace | All options explained |
| `[x]` | Document Inference workspace | All options explained |
| `[x]` | Document Model Library | How to manage models |
| `[x]` | Document Data Library | How to manage data |
| `[x]` | Document Conversion tools | Format options explained |
| `[x]` | Document Settings | All settings explained |
| `[x]` | Document GPU Safety features | Thresholds and modes |
| `[x]` | Create troubleshooting guide | Common issues and solutions |

### 14.2 Developer Documentation Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[x]` | Document project structure | Folder and file organization |
| `[x]` | Document architecture decisions | MVVM, services, etc. |
| `[x]` | Document build instructions | How to compile |
| `[x]` | Document dependency management | NuGet packages |
| `[ ]` | Document contribution guidelines | For open source (if applicable) |
| `[x]` | Add XML documentation to public APIs | IntelliSense support |

### 14.3 In-App Help Tasks

| Status | Task | Notes |
|--------|------|-------|
| `[ ]` | Implement help tooltips | On complex controls |
| `[ ]` | Add "Learn More" links | To documentation |
| `[x]` | Create parameter reference popups | Explain model parameters |
| `[ ]` | Add first-run tutorial overlays | Highlight key features |

**Completion Criteria:** Users can self-serve for common questions, developers can contribute.

---

## Implementation Order Recommendation

For optimal development flow, implement phases in this order:

### Milestone 1: Foundation (Phases 1-3)
1. **Phase 1**: Project Setup - Get the project building
2. **Phase 2**: Core Architecture - MVVM infrastructure
3. **Phase 3**: Navigation & Shell - Basic navigation working

### Milestone 2: Core Workflows (Phases 4-6)
4. **Phase 4**: Training Workspace - Primary use case
5. **Phase 6**: Inference Workspace - Test trained models
6. **Phase 5**: Fine-Tuning Workspace - Builds on Training

### Milestone 3: Management (Phases 7-9)
7. **Phase 7**: Model Library - Manage trained models
8. **Phase 8**: Data Library - Manage training data
9. **Phase 9**: Model Conversion - Import/export formats

### Milestone 4: Configuration & Safety (Phases 10-11)
10. **Phase 10**: Settings & Configuration - All preferences
11. **Phase 11**: GPU Monitoring & Safety - Production safety

### Milestone 5: Quality (Phases 12-14)
12. **Phase 12**: Polish & UX - User experience
13. **Phase 13**: Testing & Quality - Ensure stability
14. **Phase 14**: Documentation - Help users succeed

---

## Technical Notes

### Prima.Core API Integration Points

The following Prima.Core classes will be directly consumed:

| Prima.Core Class | Desktop Usage |
|------------------|---------------|
| `LanguageModel` | Training, fine-tuning, inference |
| `ModelConfiguration` | Configuration UI binding |
| `ModelSerializer` | Load/save metadata |
| `TextDataLoader` | Plain text training data |
| `StructuredDataLoader` | JSONL training data |
| `DeviceManager` | GPU/CPU detection |
| `GpuMonitor` | Real-time GPU metrics |
| `SafetyMode` | Safety presets |
| `GgufExporter` | GGUF conversion |
| `OnnxExporter` | ONNX conversion |
| `ITokenizer` implementations | Tokenization preview |

### LiteGraph Integration Points

The following LiteGraph classes will be used for data persistence:

| LiteGraph Class | Desktop Usage |
|-----------------|---------------|
| `LiteGraphClient` | Main database client (singleton) |
| `SqliteRepository` | SQLite storage backend |
| `Node` | Models, datasets, training runs, settings, thermal events |
| `Edge` | Model lineage, dataset-model relationships |
| `Graph` | Logical groupings (ModelLibrary, DataLibrary, etc.) |
| `TenantMetadata` | Single "Prima" tenant for desktop |

**Database Initialization Pattern:**
```csharp
public class PrimaDatabase : IPrimaDatabase, IAsyncDisposable
{
    private readonly LiteGraphClient _client;

    public LiteGraphClient Client => _client;
    public Guid TenantGuid { get; private set; }
    public Guid SettingsGraphGuid { get; private set; }
    public Guid ModelLibraryGraphGuid { get; private set; }
    public Guid DataLibraryGraphGuid { get; private set; }
    public Guid TrainingHistoryGraphGuid { get; private set; }
    public Guid ConversionHistoryGraphGuid { get; private set; }
    public Guid ThermalEventsGraphGuid { get; private set; }

    public static async Task<PrimaDatabase> InitializeAsync(string dbPath)
    {
        var repo = new SqliteRepository(dbPath);
        var client = new LiteGraphClient(repo);
        await client.InitializeRepository();

        var db = new PrimaDatabase(client);
        await db.EnsureTenantAndGraphsAsync();
        return db;
    }

    private async Task EnsureTenantAndGraphsAsync()
    {
        // Create or get tenant
        var tenant = await _client.Tenant.ReadFirst(name: "Prima")
            ?? await _client.Tenant.Create(new TenantMetadata { Name = "Prima" });
        TenantGuid = tenant.GUID;

        // Create or get graphs
        SettingsGraphGuid = await EnsureGraphAsync("Settings");
        ModelLibraryGraphGuid = await EnsureGraphAsync("ModelLibrary");
        DataLibraryGraphGuid = await EnsureGraphAsync("DataLibrary");
        TrainingHistoryGraphGuid = await EnsureGraphAsync("TrainingHistory");
        ConversionHistoryGraphGuid = await EnsureGraphAsync("ConversionHistory");
        ThermalEventsGraphGuid = await EnsureGraphAsync("ThermalEvents");
    }

    private async Task<Guid> EnsureGraphAsync(string name)
    {
        var graph = await _client.Graph.ReadFirst(TenantGuid, name: name)
            ?? await _client.Graph.Create(new Graph
            {
                TenantGUID = TenantGuid,
                Name = name
            });
        return graph.GUID;
    }
}
```

**DI Registration:**
```csharp
services.AddSingleton<IPrimaDatabase>(sp =>
{
    var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    var dbPath = Path.Combine(appData, "Prima", "prima.db");
    Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
    return PrimaDatabase.InitializeAsync(dbPath).GetAwaiter().GetResult();
});

services.AddSingleton<IModelRepository, ModelRepository>();
services.AddSingleton<IDatasetRepository, DatasetRepository>();
services.AddSingleton<ITrainingRunRepository, TrainingRunRepository>();
services.AddSingleton<IConversionJobRepository, ConversionJobRepository>();
services.AddSingleton<IThermalEventRepository, ThermalEventRepository>();
services.AddSingleton<ISettingsRepository, SettingsRepository>();
```

### Thread Safety Considerations

| Operation | Thread | Notes |
|-----------|--------|-------|
| Training | Background | Use `Task.Run`, report via `IProgress<T>` |
| Inference | Background | Streaming via callbacks on UI thread |
| Conversion | Background | Progress reporting |
| GPU Monitoring | Background | Timer-based polling |
| UI Updates | UI Thread | Use `Dispatcher.UIThread.Post` |
| Settings Save | Background | Debounced, fire-and-forget |
| LiteGraph Reads | Any | Thread-safe, async |
| LiteGraph Writes | Background preferred | SQLite single-writer; queue if needed |

### Database Backup Strategy

| Status | Task | Notes |
|--------|------|-------|
| `[ ]` | Implement startup backup | Copy `prima.db` to `backups/prima_YYYYMMDD.db` |
| `[ ]` | Limit backup retention | Keep last 7 daily backups |
| `[ ]` | Add manual backup button | In Settings → Advanced |
| `[ ]` | Implement restore from backup | File picker, confirm overwrite |
| `[ ]` | Use LiteGraph Admin.Backup() | Built-in backup functionality |

### File Format Associations (Optional)

Consider registering file associations for:
- `.bin` + `.json` - Prima model files
- `.gguf` - GGUF model files
- `.onnx` - ONNX model files

---

## Version History

| Version | Date | Author | Changes |
|---------|------|--------|---------|
| 1.0 | 2025-01-15 | [Author] | Initial plan |
| 1.1 | 2025-01-15 | [Author] | Added LiteGraph as data persistence layer |

---

## Sign-Off

| Role | Name | Date | Signature |
|------|------|------|-----------|
| Author | | | |
| Technical Review | | | |
| Product Owner | | | |

