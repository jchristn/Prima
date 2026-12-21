namespace Prima.Workbench.Models;

/// <summary>
/// Optimization levels for ONNX model export.
/// Higher levels may improve inference performance but increase export time.
/// </summary>
public enum OnnxOptimizationLevel
{
    /// <summary>
    /// No optimization applied.
    /// Fastest export, original graph structure preserved.
    /// </summary>
    None,

    /// <summary>
    /// Basic optimizations only.
    /// Removes redundant nodes and fuses simple operations.
    /// </summary>
    Basic,

    /// <summary>
    /// Extended optimizations.
    /// Includes operator fusion and constant folding.
    /// </summary>
    Extended,

    /// <summary>
    /// All available optimizations.
    /// Maximum performance but longest export time.
    /// </summary>
    All
}
