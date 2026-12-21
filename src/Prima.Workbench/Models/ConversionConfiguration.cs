namespace Prima.Workbench.Models;

/// <summary>
/// Configuration settings for a model format conversion operation.
/// </summary>
/// <param name="SourcePath">Full path to the source model file.</param>
/// <param name="SourceFormat">Format of the source model.</param>
/// <param name="OutputPath">Full path for the converted output file.</param>
/// <param name="TargetFormat">Desired output format.</param>
/// <param name="GgufQuantization">Quantization level for GGUF output. Only applicable when TargetFormat is GGUF.</param>
/// <param name="OnnxOpsetVersion">ONNX opset version (11-17). Only applicable when TargetFormat is ONNX.</param>
/// <param name="OnnxOptimization">Optimization level for ONNX output. Only applicable when TargetFormat is ONNX.</param>
/// <param name="AddToLibrary">Whether to automatically add the converted model to the Model Library.</param>
public record ConversionConfiguration(
    string SourcePath,
    ConversionFormat SourceFormat,
    string OutputPath,
    ConversionFormat TargetFormat,
    GgufQuantization? GgufQuantization = null,
    int? OnnxOpsetVersion = null,
    OnnxOptimizationLevel? OnnxOptimization = null,
    bool AddToLibrary = true
);
