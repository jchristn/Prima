namespace Prima.Workbench.Models;

/// <summary>
/// Quantization types for GGUF model export.
/// Lower precision reduces file size but may affect model quality.
/// </summary>
public enum GgufQuantization
{
    /// <summary>
    /// 32-bit floating point (full precision).
    /// Largest file size, highest accuracy.
    /// </summary>
    F32,

    /// <summary>
    /// 16-bit floating point (half precision).
    /// Good balance between size and accuracy.
    /// Recommended for most use cases.
    /// </summary>
    F16,

    /// <summary>
    /// 8-bit quantization.
    /// Significantly smaller files with minimal quality loss.
    /// </summary>
    Q8_0,

    /// <summary>
    /// 4-bit quantization.
    /// Smallest file size, may have noticeable quality reduction.
    /// Best for deployment on memory-constrained devices.
    /// </summary>
    Q4_0
}
