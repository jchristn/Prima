using System;
using System.Threading;
using System.Threading.Tasks;
using Prima.Workbench.Models;

namespace Prima.Workbench.Services;

/// <summary>
/// Service for converting models between different file formats.
/// Supports Prima Binary, GGUF, and ONNX formats with various options.
/// </summary>
public interface IConversionService
{
    /// <summary>
    /// Gets whether a conversion is currently in progress.
    /// Only one conversion can run at a time.
    /// </summary>
    bool IsConverting { get; }

    /// <summary>
    /// Raised when conversion progress updates.
    /// The float parameter is progress (0.0 to 1.0), string is a status message.
    /// </summary>
    event Action<float, string>? ProgressUpdated;

    /// <summary>
    /// Raised when a conversion operation completes (success or failure).
    /// </summary>
    event Action<ConversionResult>? ConversionCompleted;

    /// <summary>
    /// Converts a model from one format to another.
    /// </summary>
    /// <param name="config">Configuration specifying source, target, and options.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Result containing success status, output path, and any error details.</returns>
    Task<ConversionResult> ConvertAsync(ConversionConfiguration config, CancellationToken cancellationToken = default);

    /// <summary>
    /// Estimates the output file size for a conversion operation.
    /// </summary>
    /// <param name="sourcePath">Path to the source model file.</param>
    /// <param name="targetFormat">Target format for conversion.</param>
    /// <param name="quantization">Quantization level for GGUF output.</param>
    /// <returns>Estimated output size in bytes.</returns>
    long EstimateOutputSize(string sourcePath, ConversionFormat targetFormat, GgufQuantization? quantization = null);

    /// <summary>
    /// Estimates the time required for a conversion operation.
    /// </summary>
    /// <param name="sourcePath">Path to the source model file.</param>
    /// <param name="targetFormat">Target format for conversion.</param>
    /// <param name="quantization">Quantization level for GGUF output.</param>
    /// <returns>Estimated time in seconds.</returns>
    int EstimateConversionTime(string sourcePath, ConversionFormat targetFormat, GgufQuantization? quantization = null);

    /// <summary>
    /// Checks whether a conversion between two formats is supported.
    /// </summary>
    /// <param name="source">Source format.</param>
    /// <param name="target">Target format.</param>
    /// <returns>True if the conversion path is supported.</returns>
    bool IsConversionSupported(ConversionFormat source, ConversionFormat target);

    /// <summary>
    /// Cancels the currently running conversion operation.
    /// </summary>
    void CancelConversion();
}
