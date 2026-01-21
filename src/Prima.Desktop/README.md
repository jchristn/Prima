# Prima Desktop

A cross-platform desktop application for training, fine-tuning, and running inference with Prima language models.

## Quick Start

### 1. Launch the Application
Run Prima.Desktop to open the main window. The application starts on the Training workspace by default.

### 2. Train Your First Model
1. **Enter a Model Name**: Give your model a unique name (letters, numbers, underscores, hyphens only)
2. **Select Training Data**: Click "Browse" to select a folder containing text files or JSONL data
3. **Configure Architecture**: Adjust layers, heads, and embedding dimensions (defaults work well for small models)
4. **Click "Start Training"**: Watch the loss curve as your model learns!

### 3. Test Your Model
1. Navigate to **Inference** using the sidebar
2. Click **Load Model** and select your trained `.bin` file
3. Enter a prompt and click **Generate**

## Workspaces

### Training
Train new language models from scratch using your text data.

**Key Features:**
- Architecture configuration (layers, heads, embedding dimensions)
- Training hyperparameters (epochs, batch size, learning rate)
- Real-time loss visualization with charts
- GPU thermal safety (auto-pause on high temperature)
- Progress tracking with ETA

**Settings:**
- **Epochs**: Number of complete passes through the training data
- **Batch Size**: Number of samples processed before updating weights (higher = faster but needs more VRAM)
- **Learning Rate**: Step size for weight updates (0.001 is a good starting point)
- **Context Length**: Maximum sequence length the model can process

### Fine-Tuning
Adapt existing models to new data or domains.

**Key Features:**
- Load a base model from the Model Library
- Apply smaller learning rates for preservation
- Create lineage-tracked derived models

### Inference
Test trained models by generating text.

**Key Features:**
- Streaming token generation with cursor animation
- Temperature control (Creative/Balanced/Precise presets)
- Conversation history with save/load
- Token rate and timeout monitoring

**Settings:**
- **Max Length**: Maximum tokens to generate (50-2000)
- **Temperature**: Randomness control (0.1=deterministic, 2.0=very random)
- **Top-K/Top-P**: Sampling parameters for diversity control
- **Repetition Penalty**: Reduces repeated phrases

## Libraries

### Model Library
Manage your trained models in one place.

**Features:**
- View model metadata (architecture, size, loss)
- Tags and labels for organization
- Model lineage visualization (see derived models)
- Quick actions: Load for Inference, Fine-Tune, Export

**Actions:**
- **Import**: Add external model files to the library
- **Export**: Convert to GGUF or ONNX formats
- **Delete**: Remove from library (file remains on disk)

### Data Library
Organize training data sources.

**Features:**
- Support for folders and single files
- Format detection (PlainText, JSONL)
- Statistics (file count, size, estimated tokens)
- JSONL split info (train/val/test record counts)
- Usage tracking (see which models used this data)

**Supported Formats:**
- **Plain Text**: `.txt`, `.md` files
- **JSONL**: JSON Lines format with `text` or `input`/`output` fields

## Model Conversion

Convert between Prima (.bin), GGUF, and ONNX formats.

**Supported Conversions:**
| From | To | Status |
|------|-----|--------|
| Prima | GGUF | Supported |
| Prima | ONNX | Supported |
| GGUF | Prima | Coming Soon |
| ONNX | Prima | Coming Soon |

**GGUF Options:**
- F32: Full precision (largest file)
- F16: Half precision (good balance)
- Q8_0: 8-bit quantization (smaller, slight quality loss)
- Q4_0: 4-bit quantization (smallest, more quality loss)

## Settings

### Appearance
- **Theme**: Default, Light, Dark
- **Accent Color**: Blue, Green, Purple, Orange, Red
- **Font Size**: Small, Medium, Large

### Device Settings
- **Default Device**: Auto, CUDA, CPU
- **Minimum GPU Memory**: Required VRAM threshold
- **Force CPU**: Override GPU detection

### GPU Safety
Thermal protection to prevent hardware damage.

**Safety Modes:**
- **Conservative**: Strict limits, prioritize hardware safety
- **Balanced**: Good performance with reasonable safety (recommended)
- **Performance**: Higher limits for maximum speed
- **Unrestricted**: No automatic intervention (use at own risk)

**Temperature Thresholds:**
- **Warning**: Show caution indicator
- **Throttle**: Reduce performance automatically
- **Critical**: Pause training/inference
- **Shutdown**: Emergency stop (very high temps only)

### Inference Safety
- **Max Tokens/Second**: Rate limit for generation
- **Generation Timeout**: Auto-stop after N seconds

### Training Safety
- **Checkpoint Interval**: Save progress every N minutes
- **Auto-Checkpoint on Thermal Pause**: Save when paused due to temperature
- **Resume from Checkpoint**: Continue training after restart

## Keyboard Shortcuts

| Shortcut | Action |
|----------|--------|
| `Ctrl+Return` | Start Training/Generate |
| `Escape` | Stop Training/Cancel Generation |
| `Ctrl+S` | Save (in applicable contexts) |

## Troubleshooting

### "No GPU detected"
- Ensure NVIDIA drivers are installed
- Check that CUDA is properly configured
- Try setting "Force CPU" in Settings if GPU detection fails

### Training is very slow
- Reduce batch size (uses less VRAM, allows GPU use)
- Close other GPU-intensive applications
- Enable GPU if currently using CPU mode

### Model generation is repetitive
- Increase Temperature (try 0.9-1.2)
- Increase Repetition Penalty (try 1.2-1.5)
- Reduce Top-K or Top-P sampling

### "Out of memory" errors
- Reduce batch size
- Reduce context length
- Use a smaller model architecture (fewer layers/heads)
- Close other applications using GPU memory

### Thermal warnings appearing
- Ensure proper ventilation
- Consider enabling Eco Mode in Settings
- Lower the thermal thresholds if hardware runs hot

## Building from Source

### Prerequisites
- .NET 8.0 SDK
- Visual Studio 2022 or VS Code with C# extension

### Build
```bash
cd src/Prima.Desktop
dotnet build
```

### Run
```bash
dotnet run
```

### Publish
```bash
dotnet publish -c Release -r win-x64 --self-contained
```

## Project Structure

```
Prima.Desktop/
├── App.axaml(.cs)           # Application entry point
├── Views/                   # XAML views
│   ├── ShellView.axaml     # Main window shell
│   ├── TrainingView.axaml  # Training workspace
│   ├── InferenceView.axaml # Inference workspace
│   └── ...
├── ViewModels/              # MVVM view models
├── Services/                # Business logic services
├── Data/                    # Data access and repositories
├── Controls/                # Reusable UI controls
├── Converters/              # Value converters
└── Styles/                  # Global styles and themes
```

## Dependencies

- **Avalonia 11.x**: Cross-platform UI framework
- **CommunityToolkit.Mvvm**: MVVM infrastructure
- **LiveChartsCore**: Loss visualization charts
- **Material.Icons.Avalonia**: Icon library

## License

See the main Prima repository for license information.
