using Prima.Core;
using Prima.Core.Export;
using Prima.Desktop.Data;
using Prima.Desktop.Models;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Desktop.Services;

public class ConversionService : IConversionService
{
    private readonly IModelRepository _modelRepository;
    private readonly IConversionJobRepository _conversionJobRepository;
    private CancellationTokenSource? _cancellationTokenSource;

    public bool IsConverting { get; private set; }

    public event Action<float, string>? ProgressUpdated;
    public event Action<ConversionResult>? ConversionCompleted;

    public ConversionService(IModelRepository modelRepository, IConversionJobRepository conversionJobRepository)
    {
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

            await Task.Run(() =>
            {
                // Load the source model
                var metadataPath = Path.ChangeExtension(config.SourcePath, ".json");
                LanguageModel model;

                if (File.Exists(metadataPath))
                {
                    var metadata = ModelSerializer.LoadMetadata(metadataPath);
                    model = ModelSerializer.CreateModelFromMetadata(metadata);
                }
                else
                {
                    // Create model with default configuration if no metadata
                    var modelConfig = new ModelConfiguration
                    {
                        DevicePreference = DeviceManager.DevicePreference.Auto
                    };
                    model = new LanguageModel(modelConfig);
                }

                model.Load(config.SourcePath);

                ProgressUpdated?.Invoke(0.3f, "Converting model...");

                // Ensure output directory exists
                var outputDir = Path.GetDirectoryName(config.OutputPath);
                if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }

                // Perform the conversion based on source and target format
                if (config.SourceFormat == ConversionFormat.PrimaBinary)
                {
                    // Prima to other formats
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
                }
                else if (config.TargetFormat == ConversionFormat.PrimaBinary)
                {
                    // Import from other formats to Prima
                    ProgressUpdated?.Invoke(0.5f, $"Importing from {config.SourceFormat}...");

                    // Note: These imports require Prima.Core additions
                    switch (config.SourceFormat)
                    {
                        case ConversionFormat.GGUF:
                            // TODO: Implement when GgufImporter is added to Prima.Core
                            // For now, use a placeholder that copies the metadata conversion approach
                            ImportFromGguf(config.SourcePath, config.OutputPath, model);
                            break;

                        case ConversionFormat.ONNX:
                            // TODO: Implement when OnnxImporter is added to Prima.Core
                            ImportFromOnnx(config.SourcePath, config.OutputPath, model);
                            break;

                        default:
                            throw new NotSupportedException($"Import from {config.SourceFormat} is not supported");
                    }
                }
                else
                {
                    // GGUF ↔ ONNX conversion via Prima intermediate
                    // This requires a two-step process: import to Prima, then export to target
                    ProgressUpdated?.Invoke(0.2f, $"Importing from {config.SourceFormat} to Prima intermediate...");

                    // Step 1: Import to Prima
                    if (config.SourceFormat == ConversionFormat.GGUF)
                    {
                        ImportFromGguf(config.SourcePath, config.OutputPath, model);
                    }
                    else if (config.SourceFormat == ConversionFormat.ONNX)
                    {
                        ImportFromOnnx(config.SourcePath, config.OutputPath, model);
                    }

                    ProgressUpdated?.Invoke(0.5f, $"Exporting to {config.TargetFormat}...");

                    // Step 2: Export to target format
                    if (config.TargetFormat == ConversionFormat.GGUF)
                    {
                        var ggmlType = MapToGgmlType(config.GgufQuantization ?? GgufQuantization.F16);
                        model.ExportToGguf(config.OutputPath, ggmlType);
                    }
                    else if (config.TargetFormat == ConversionFormat.ONNX)
                    {
                        var opsetVersion = config.OnnxOpsetVersion ?? OnnxExporter.DefaultOpsetVersion;
                        model.ExportToOnnx(config.OutputPath, opsetVersion);
                    }
                }

                ProgressUpdated?.Invoke(0.9f, "Finalizing...");

                model.Dispose();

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

    /// <summary>
    /// Import a model from GGUF format to Prima binary format.
    /// Note: This is a placeholder implementation. Full support requires Prima.Core additions.
    /// </summary>
    private void ImportFromGguf(string sourcePath, string outputPath, LanguageModel model)
    {
        // GGUF import is not yet supported in Prima.Core
        // When GgufImporter is added, this will read the GGUF file and populate the model weights
        //
        // For now, we throw a descriptive exception
        throw new NotSupportedException(
            "GGUF import is not yet supported. " +
            "This feature requires a GgufImporter to be added to Prima.Core. " +
            "Currently, only Prima → GGUF conversion is available.");
    }

    /// <summary>
    /// Import a model from ONNX format to Prima binary format.
    /// Note: This is a placeholder implementation. Full support requires Prima.Core additions.
    /// </summary>
    private void ImportFromOnnx(string sourcePath, string outputPath, LanguageModel model)
    {
        // ONNX import is not yet supported in Prima.Core
        // When OnnxImporter is added, this will read the ONNX file and populate the model weights
        //
        // For now, we throw a descriptive exception
        throw new NotSupportedException(
            "ONNX import is not yet supported. " +
            "This feature requires an OnnxImporter to be added to Prima.Core. " +
            "Currently, only Prima → ONNX conversion is available.");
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

        // For ONNX output (including from GGUF via intermediate), estimate similar to source
        if (targetFormat == ConversionFormat.ONNX)
        {
            return sourceSize;
        }

        return sourceSize;
    }

    public long EstimateOutputSize(string sourcePath, ConversionFormat sourceFormat, ConversionFormat targetFormat, GgufQuantization? quantization = null)
    {
        // Overload that considers both source and target formats for indirect conversions
        if (!File.Exists(sourcePath))
            return 0;

        var sourceSize = new FileInfo(sourcePath).Length;

        // For GGUF ↔ ONNX via Prima intermediate, estimate based on target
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
            // Prima binary (import)
            conversionTime = (int)(sizeMB / 10);
        }

        // Minimum 5 seconds, add load time
        return Math.Max(5, loadTime + conversionTime);
    }

    public int EstimateConversionTime(string sourcePath, ConversionFormat sourceFormat, ConversionFormat targetFormat, GgufQuantization? quantization = null)
    {
        // Overload that considers both source and target formats for indirect conversions
        if (!File.Exists(sourcePath))
            return 0;

        var sourceSize = new FileInfo(sourcePath).Length;
        var sizeMB = sourceSize / (1024.0 * 1024.0);

        // Check if this is a two-step conversion (GGUF ↔ ONNX via Prima)
        bool isTwoStepConversion = (sourceFormat == ConversionFormat.GGUF && targetFormat == ConversionFormat.ONNX)
                                || (sourceFormat == ConversionFormat.ONNX && targetFormat == ConversionFormat.GGUF);

        if (isTwoStepConversion)
        {
            // Two-step conversion takes roughly 1.8x the time of a single conversion
            // Step 1: Import to Prima (slower than export)
            // Step 2: Export to target format
            var importTime = (int)(sizeMB / 8);  // Import is moderately slow
            var exportTime = targetFormat == ConversionFormat.GGUF
                ? (quantization switch
                {
                    GgufQuantization.Q4_0 => (int)(sizeMB / 5),
                    GgufQuantization.Q8_0 => (int)(sizeMB / 8),
                    GgufQuantization.F16 => (int)(sizeMB / 15),
                    _ => (int)(sizeMB / 20)
                })
                : (int)(sizeMB / 8);  // ONNX export

            var loadTime = (int)(sizeMB / 10);
            return Math.Max(10, loadTime + importTime + exportTime);
        }

        // Fall back to single-step estimation
        return EstimateConversionTime(sourcePath, targetFormat, quantization);
    }

    public bool IsConversionSupported(ConversionFormat source, ConversionFormat target)
    {
        // Supported conversions:
        // - Direct: Prima → GGUF, Prima → ONNX
        // - Via Prima intermediate: GGUF → ONNX, ONNX → GGUF
        // - Import (placeholder): GGUF → Prima, ONNX → Prima
        return (source, target) switch
        {
            (ConversionFormat.PrimaBinary, ConversionFormat.GGUF) => true,
            (ConversionFormat.PrimaBinary, ConversionFormat.ONNX) => true,
            (ConversionFormat.GGUF, ConversionFormat.PrimaBinary) => true,  // Placeholder until GgufImporter
            (ConversionFormat.ONNX, ConversionFormat.PrimaBinary) => true,  // Placeholder until OnnxImporter
            (ConversionFormat.GGUF, ConversionFormat.ONNX) => true,         // Via Prima intermediate
            (ConversionFormat.ONNX, ConversionFormat.GGUF) => true,         // Via Prima intermediate
            _ => false
        };
    }

    public void CancelConversion()
    {
        _cancellationTokenSource?.Cancel();
    }
}
