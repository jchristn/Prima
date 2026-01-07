namespace Prima.Core
{
    using System;
    using TorchSharp;
    using TorchSharp.Modules;
    using static TorchSharp.torch;
    using static TorchSharp.torch.nn;

    /// <summary>
    /// Multi-head causal self-attention mechanism.
    /// </summary>
    public class MultiHeadAttention : Module<Tensor, Tensor>
    {
        private readonly Linear _queryProjection;
        private readonly Linear _keyProjection;
        private readonly Linear _valueProjection;
        private readonly Linear _outputProjection;
        private readonly Dropout _dropout;
        private readonly int _numHeads;
        private readonly int _headDim;
        private readonly int _contextSize;

        /// <summary>
        /// Initializes a new instance of the MultiHeadAttention class.
        /// </summary>
        /// <param name="embeddingDim">The embedding dimension.</param>
        /// <param name="numHeads">The number of attention heads.</param>
        /// <param name="dropoutRate">The dropout rate.</param>
        /// <param name="contextSize">The context size for causal masking.</param>
        public MultiHeadAttention(
            int embeddingDim,
            int numHeads,
            float dropoutRate,
            int contextSize) : base("MultiHeadAttention")
        {
            if (numHeads <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(numHeads), "Number of heads must be positive.");
            }

            if (embeddingDim % numHeads != 0)
            {
                throw new ArgumentException(
                    $"Embedding dimension ({embeddingDim}) must be divisible by number of heads ({numHeads}).",
                    nameof(embeddingDim));
            }

            _numHeads = numHeads;
            _headDim = embeddingDim / numHeads;
            _contextSize = contextSize;

            _queryProjection = Linear(embeddingDim, embeddingDim);
            _keyProjection = Linear(embeddingDim, embeddingDim);
            _valueProjection = Linear(embeddingDim, embeddingDim);
            _outputProjection = Linear(embeddingDim, embeddingDim);
            _dropout = Dropout(dropoutRate);

            RegisterComponents();
        }

        /// <summary>
        /// Forward pass through multi-head attention.
        /// </summary>
        /// <param name="x">Input tensor [batch_size, sequence_length, embedding_dim].</param>
        /// <returns>Output tensor [batch_size, sequence_length, embedding_dim].</returns>
        public override Tensor forward(Tensor x)
        {
            long batchSize = x.shape[0];
            long seqLen = x.shape[1];

            // Project to Q, K, V
            Tensor q = _queryProjection.forward(x);
            Tensor k = _keyProjection.forward(x);
            Tensor v = _valueProjection.forward(x);

            // Reshape for multi-head attention: [batch, seq, heads, head_dim] -> [batch, heads, seq, head_dim]
            q = q.view(batchSize, seqLen, _numHeads, _headDim).transpose(1, 2);
            k = k.view(batchSize, seqLen, _numHeads, _headDim).transpose(1, 2);
            v = v.view(batchSize, seqLen, _numHeads, _headDim).transpose(1, 2);

            // Scaled dot-product attention
            float scale = 1.0f / MathF.Sqrt(_headDim);
            Tensor scores = matmul(q, k.transpose(-2, -1)) * scale;

            // Apply causal mask (prevent attending to future positions)
            Tensor mask = ones(seqLen, seqLen, dtype: ScalarType.Bool, device: x.device).triu(1);
            scores = scores.masked_fill(mask, float.NegativeInfinity);

            // Softmax and dropout
            Tensor attnWeights = functional.softmax(scores, dim: -1);
            attnWeights = _dropout.forward(attnWeights);

            // Apply attention to values
            Tensor output = matmul(attnWeights, v);

            // Reshape back: [batch, heads, seq, head_dim] -> [batch, seq, embedding_dim]
            output = output.transpose(1, 2).contiguous().view(batchSize, seqLen, _numHeads * _headDim);

            // Final projection
            return _outputProjection.forward(output);
        }
    }
}
