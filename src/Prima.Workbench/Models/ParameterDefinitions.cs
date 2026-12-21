namespace Prima.Workbench.Models;

/// <summary>
/// Static definitions for model training and inference parameters.
/// Used to populate parameter reference popups with consistent documentation.
/// </summary>
public static class ParameterDefinitions
{
    #region Training Parameters

    /// <summary>Learning Rate parameter definition.</summary>
    public static readonly ParameterInfo LearningRate = new(
        Name: "Learning Rate",
        Description: "Controls how much the model weights are adjusted during each training step. " +
                    "Smaller values lead to slower but more stable training.",
        DefaultValue: "0.001",
        ValidRange: "1e-6 to 0.1",
        Example: "0.0001 for fine-tuning, 0.001 for training from scratch",
        Tip: "If training loss is unstable or increasing, try reducing the learning rate."
    );

    /// <summary>Batch Size parameter definition.</summary>
    public static readonly ParameterInfo BatchSize = new(
        Name: "Batch Size",
        Description: "Number of training samples processed together before updating weights. " +
                    "Larger batches use more memory but provide more stable gradients.",
        DefaultValue: "32",
        ValidRange: "1 - 512 (limited by GPU memory)",
        Example: "8-16 for limited GPU memory, 32-64 for 8GB+ VRAM",
        Tip: "Reduce batch size if you encounter out-of-memory errors."
    );

    /// <summary>Epochs parameter definition.</summary>
    public static readonly ParameterInfo Epochs = new(
        Name: "Epochs",
        Description: "Number of complete passes through the training dataset. " +
                    "More epochs allow the model to learn more but risk overfitting.",
        DefaultValue: "10",
        ValidRange: "1 - 1000",
        Example: "3-5 for fine-tuning, 10-50 for training from scratch",
        Tip: "Monitor validation loss - stop training if it starts increasing while training loss decreases."
    );

    /// <summary>Context Length parameter definition.</summary>
    public static readonly ParameterInfo ContextLength = new(
        Name: "Context Length",
        Description: "Maximum number of tokens the model can process in a single sequence. " +
                    "Longer contexts use quadratically more memory.",
        DefaultValue: "512",
        ValidRange: "64 - 8192",
        Example: "512 for basic tasks, 2048 for longer documents",
        Tip: "Memory usage scales with context length squared. 2048 uses 4x the memory of 1024."
    );

    /// <summary>Embedding Dimension parameter definition.</summary>
    public static readonly ParameterInfo EmbeddingDimension = new(
        Name: "Embedding Dimension",
        Description: "Size of the vector representations for tokens. " +
                    "Larger dimensions can capture more nuance but increase model size.",
        DefaultValue: "256",
        ValidRange: "64 - 4096",
        Example: "256 for small models, 768 for medium, 1024+ for large",
        Tip: "Must be divisible by the number of attention heads."
    );

    /// <summary>Number of Layers parameter definition.</summary>
    public static readonly ParameterInfo NumLayers = new(
        Name: "Number of Layers",
        Description: "Depth of the transformer model. " +
                    "More layers increase model capacity but also training time and memory.",
        DefaultValue: "6",
        ValidRange: "1 - 96",
        Example: "6 for small, 12 for medium, 24+ for large models",
        Tip: "Deeper models are harder to train. Consider using residual connections and layer normalization."
    );

    /// <summary>Attention Heads parameter definition.</summary>
    public static readonly ParameterInfo AttentionHeads = new(
        Name: "Attention Heads",
        Description: "Number of parallel attention mechanisms in each layer. " +
                    "Multiple heads allow the model to attend to different aspects of the input.",
        DefaultValue: "8",
        ValidRange: "1 - 64",
        Example: "4 for small, 8 for medium, 16+ for large models",
        Tip: "Embedding dimension must be divisible by the number of heads."
    );

    /// <summary>Dropout Rate parameter definition.</summary>
    public static readonly ParameterInfo DropoutRate = new(
        Name: "Dropout Rate",
        Description: "Probability of randomly dropping connections during training. " +
                    "Helps prevent overfitting by forcing the model to learn robust features.",
        DefaultValue: "0.1",
        ValidRange: "0.0 - 0.5",
        Example: "0.1 for most cases, 0.2-0.3 if overfitting occurs",
        Tip: "Higher dropout may require more training epochs to converge."
    );

    /// <summary>Weight Decay parameter definition.</summary>
    public static readonly ParameterInfo WeightDecay = new(
        Name: "Weight Decay",
        Description: "L2 regularization coefficient that penalizes large weights. " +
                    "Helps prevent overfitting and improves generalization.",
        DefaultValue: "0.01",
        ValidRange: "0.0 - 0.1",
        Example: "0.01 for standard training, 0.1 for strong regularization",
        Tip: "Set to 0 if using other regularization methods like dropout."
    );

    #endregion

    #region Inference Parameters

    /// <summary>Temperature parameter definition.</summary>
    public static readonly ParameterInfo Temperature = new(
        Name: "Temperature",
        Description: "Controls randomness in text generation. " +
                    "Lower values make output more deterministic, higher values more creative.",
        DefaultValue: "0.7",
        ValidRange: "0.0 - 2.0",
        Example: "0.3 for factual responses, 0.7 for balanced, 1.2 for creative writing",
        Tip: "Temperature of 0 always picks the most likely token (greedy decoding)."
    );

    /// <summary>Top-P (Nucleus Sampling) parameter definition.</summary>
    public static readonly ParameterInfo TopP = new(
        Name: "Top-P (Nucleus Sampling)",
        Description: "Limits token selection to the smallest set whose cumulative probability exceeds P. " +
                    "Alternative to temperature for controlling randomness.",
        DefaultValue: "0.9",
        ValidRange: "0.0 - 1.0",
        Example: "0.5 for focused output, 0.9 for balanced, 1.0 to disable",
        Tip: "Usually used with temperature=1.0. Using both can lead to unexpected behavior."
    );

    /// <summary>Top-K parameter definition.</summary>
    public static readonly ParameterInfo TopK = new(
        Name: "Top-K",
        Description: "Limits token selection to the K most likely tokens. " +
                    "Prevents very unlikely tokens from being selected.",
        DefaultValue: "50",
        ValidRange: "1 - vocabulary size (typically 1 - 50000)",
        Example: "10 for focused output, 50 for balanced, 0 to disable",
        Tip: "Lower values make output more predictable but may reduce coherence for complex topics."
    );

    /// <summary>Max Tokens parameter definition.</summary>
    public static readonly ParameterInfo MaxTokens = new(
        Name: "Max Tokens",
        Description: "Maximum number of tokens to generate. " +
                    "Generation stops when this limit is reached or an end token is produced.",
        DefaultValue: "256",
        ValidRange: "1 - context length",
        Example: "50 for short responses, 256 for paragraphs, 1024 for long-form",
        Tip: "Set based on expected response length. Longer limits increase generation time."
    );

    /// <summary>Repetition Penalty parameter definition.</summary>
    public static readonly ParameterInfo RepetitionPenalty = new(
        Name: "Repetition Penalty",
        Description: "Penalizes tokens that have already appeared in the output. " +
                    "Helps prevent the model from repeating itself.",
        DefaultValue: "1.1",
        ValidRange: "1.0 - 2.0",
        Example: "1.0 to disable, 1.1 for mild, 1.5 for strong penalty",
        Tip: "Values above 1.3 may cause incoherent output as the model avoids common words."
    );

    #endregion
}

/// <summary>
/// Represents the documentation for a model parameter.
/// </summary>
/// <param name="Name">Display name of the parameter.</param>
/// <param name="Description">Detailed description of what the parameter does.</param>
/// <param name="DefaultValue">The default value used if not specified.</param>
/// <param name="ValidRange">Description of valid values (e.g., "0.0 - 1.0").</param>
/// <param name="Example">Example values with explanations.</param>
/// <param name="Tip">Optional tip or warning about using this parameter.</param>
public record ParameterInfo(
    string Name,
    string Description,
    string? DefaultValue = null,
    string? ValidRange = null,
    string? Example = null,
    string? Tip = null
);
