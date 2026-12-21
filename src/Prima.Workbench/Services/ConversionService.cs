using Prima.Core;
using Prima.Core.Export;
using Prima.Workbench.Data;
using Prima.Workbench.Models;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Workbench.Services;

public class ConversionService : IConversionService
{
    private readonly IModelRepository _modelRepository;
    private readonly IConversionJobRepository _conversionJobRepository;
    private readonly ISettingsRepository? _settingsRepository;
    private CancellationTokenSource? _cancellationTokenSource;

    public bool IsConverting { get; private set; }

    public event Action<float, string>? ProgressUpdated;
    public event Action<ConversionResult>? ConversionCompleted;

    public ConversionService(IModelRepository modelRepository, IConversionJobRepository conversionJobRepository)
        : this(modelRepository, conversionJobRepository, null)
    {
    }

    public ConversionService(IModelRepository modelRepository, IConversionJobRepository conversionJobRepository, ISettingsRepository? settingsRepository)
    {
        _settingsRepository = settingsRepository;
        _modelRepository = modelRepository;
        _conversionJobRepository = conversionJobRepository;
    }

    public async Task<ConversionResult> ConvertAsync(ConversionConfiguration config, CancellationToken cancellationToken = default)
    {
        if (IsConverting)
        {
            return new ConversionResult(false, null, null, TimeSpan.Zero, "Conversion is already in progress");
        }

        if (!IsConversionSupported(config.SourceFormat, config.TargetFormat))
        {
            return new ConversionResult(false, null, null, TimeSpan.Zero,
                $"Conversion from {config.SourceFormat} to {config.TargetFormat} is not supported");
        }

        if (!File.Exists(config.SourcePath))
        {
            return new ConversionResult(false, null, null, TimeSpan.Zero,
                $"Source file not found: {config.SourcePath}");
        }

        IsConverting = true;
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var startTime = DateTime.UtcNow;
        var jobId = await _conversionJobRepository.CreateJobAsync(
            sourcePath: config.SourcePath,
            targetPath: config.OutputPath,
            sourceFormat: config.SourceFormat.ToString(),
            targetFormat: config.TargetFormat.ToString()
        );

        try
        {
            ProgressUpdated?.Invoke(0, "Loading model...");

            var settings = await _settingsRepository.TryLoadAsync();
            await Task.Run(() =>
            {
                // Load the source model
                var metadataPath = Path.ChangeExtension(config.SourcePath, ".json");
                LanguageModel model;

                if (File.Exists(metadataPath))
                {
                    var metadata = ModelSerializer.LoadMetadata(metadataPath);
                    ComputeDevice.Apply(metadata.Configuration, settings);
                    model = ModelSerializer.CreateModelFromMetadata(metadata);
                }
                else
                {
                    // Create model with default configuration if no metadata
                    var modelConfig = new ModelConfiguration();
                    ComputeDevice.Apply(modelConfig, settings);
                    model = new LanguageModel(modelConfig);
                }

                using var loaded = model;
                model.Load(config.SourcePath);

                ProgressUpdated?.Invoke(0.3f, "Converting model...");

                // Ensure output directory exists
                var outputDir = Path.GetDirectoryName(config.OutputPath);
                if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }

                switch (config.TargetFormat)
                {
                    case ConversionFormat.GGUF:
                        var ggmlType = MapToGgmlType(config.GgufQuantization ?? GgufQuantization.F16);
                        ProgressUpdated?.Invoke(0.5f, $"Exporting to GGUF ({ggmlType})...");
                        model.ExportToGguf(config.OutputPath, ggmlType);
                        break;

                    case ConversionFormat.ONNX:
                        var opsetVersion = config.OnnxOpsetVersion ?? OnnxExporter.DefaultOpsetVersion;
                        ProgressUpdated?.Invoke(0.5f, $"Exporting to ONNX (opset {opsetVersion})...");
                        model.ExportToOnnx(config.OutputPath, opsetVersion);
                        break;

                    default:
                        throw new NotSupportedException($"Target format {config.TargetFormat} is not supported");
                }

                ProgressUpdated?.Invoke(0.9f, "Finalizing...");
            }, _cancellationTokenSource.Token);

            ProgressUpdated?.Invoke(1.0f, "Conversion complete");

            var outputSize = new FileInfo(config.OutputPath).Length;
            var duration = DateTime.UtcNow - startTime;
            var result = new ConversionResult(true, config.OutputPath, outputSize, duration, null);

            await _conversionJobRepository.CompleteJobAsync(jobId, outputSize);

            if (config.AddToLibrary)
            {
                var format = config.TargetFormat switch
                {
                    ConversionFormat.GGUF => ModelFormat.GGUF,
                    ConversionFormat.ONNX => ModelFormat.ONNX,
                    _ => ModelFormat.PrimaBinary
                };

                await _modelRepository.CreateAsync(new ModelEntry
                {
                    Name = Path.GetFileNameWithoutExtension(config.OutputPath),
                    FilePath = config.OutputPath,
                    Format = format,
                    Status = ModelStatus.Ready,
                    FileSize = outputSize
                });
            }

            ConversionCompleted?.Invoke(result);
            return result;
        }
        catch (OperationCanceledException)
        {
            var duration = DateTime.UtcNow - startTime;
            var result = new ConversionResult(false, null, null, duration, "Conversion was cancelled");
            await _conversionJobRepository.FailJobAsync(jobId, "Cancelled by user");
            ConversionCompleted?.Invoke(result);
            return result;
        }
        catch (Exception ex)
        {
            var duration = DateTime.UtcNow - startTime;
            var result = new ConversionResult(false, null, null, duration, ex.Message);
            await _conversionJobRepository.FailJobAsync(jobId, ex.Message);
            ConversionCompleted?.Invoke(result);
            return result;
        }
        finally
        {
            IsConverting = false;
            _cancellationTokenSource?.Dispose();
            _cancellationTokenSource = null;
        }
    }

    private static GgufConstants.GgmlType MapToGgmlType(GgufQuantization quantization)
    {
        return quantization switch
        {
            GgufQuantization.F32 => GgufConstants.GgmlType.F32,
            GgufQuantization.F16 => GgufConstants.GgmlType.F16,
            GgufQuantization.Q8_0 => GgufConstants.GgmlType.Q8_0,
            GgufQuantization.Q4_0 => GgufConstants.GgmlType.Q4_0,
            _ => GgufConstants.GgmlType.F16
        };
    }

    public long EstimateOutputSize(string sourcePath, ConversionFormat targetFormat, GgufQuantization? quantization = null)
    {
        if (!File.Exists(sourcePath))
            return 0;

        var sourceSize = new FileInfo(sourcePath).Length;

        if (targetFormat == ConversionFormat.GGUF && quantization.HasValue)
        {
            return quantization.Value switch
            {
                GgufQuantization.F16 => sourceSize / 2,
                GgufQuantization.Q8_0 => sourceSize / 4,
                GgufQuantization.Q4_0 => sourceSize / 8,
                _ => sourceSize
            };
        }

        // ONNX output is about the size of the source
        if (targetFormat == ConversionFormat.ONNX)
        {
            return sourceSize;
        }

        return sourceSize;
    }

    public int EstimateConversionTime(string sourcePath, ConversionFormat targetFormat, GgufQuantization? quantization = null)
    {
        if (!File.Exists(sourcePath))
            return 0;

        var sourceSize = new FileInfo(sourcePath).Length;
        var sizeMB = sourceSize / (1024.0 * 1024.0);

        // Base estimate: ~1 second per 10MB for loading
        var loadTime = (int)(sizeMB / 10);

        // Conversion time depends on format and quantization
        int conversionTime;
        if (targetFormat == ConversionFormat.GGUF)
        {
            // GGUF conversion: quantization takes longer
            conversionTime = quantization switch
            {
                GgufQuantization.Q4_0 => (int)(sizeMB / 5),  // Slowest
                GgufQuantization.Q8_0 => (int)(sizeMB / 8),
                GgufQuantization.F16 => (int)(sizeMB / 15),
                _ => (int)(sizeMB / 20) // F32 is fastest (just copy)
            };
        }
        else if (targetFormat == ConversionFormat.ONNX)
        {
            // ONNX conversion
            conversionTime = (int)(sizeMB / 8);
        }
        else
        {
            conversionTime = (int)(sizeMB / 10);
        }

        // Minimum 5 seconds, add load time
        return Math.Max(5, loadTime + conversionTime);
    }

    /// <summary>
    /// Prima models can be exported to GGUF and ONNX. Importing those formats is not implemented.
    /// </summary>
    public bool IsConversionSupported(ConversionFormat source, ConversionFormat target)
    {
        return source == ConversionFormat.PrimaBinary && (target is ConversionFormat.GGUF or ConversionFormat.ONNX);
    }

    public void CancelConversion()
    {
        _cancellationTokenSource?.Cancel();
    }
}
