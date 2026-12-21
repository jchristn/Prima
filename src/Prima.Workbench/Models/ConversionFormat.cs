namespace Prima.Workbench.Models;

/// <summary>
/// Supported model file formats for conversion operations.
/// </summary>
public enum ConversionFormat
{
    /// <summary>
    /// Prima's native binary format (.bin).
    /// Full precision weights with metadata support.
    /// </summary>
    PrimaBinary,

    /// <summary>
    /// GGML Universal Format (.gguf).
    /// Supports quantization for reduced file size and faster inference.
    /// Compatible with llama.cpp and related tools.
    /// </summary>
    GGUF,

    /// <summary>
    /// Open Neural Network Exchange format (.onnx).
    /// Cross-platform format supported by many inference runtimes.
    /// </summary>
    ONNX
}
