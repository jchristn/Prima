namespace Prima.Core
{
    using TorchSharp;
    using TorchSharp.Modules;
    using static TorchSharp.torch;
    using static TorchSharp.torch.nn;

    /// <summary>
    /// A single transformer block with self-attention and feed-forward layers.
    /// </summary>
    public class TransformerBlock : Module<Tensor, Tensor>
    {
        private readonly MultiHeadAttention _attention;
        private readonly FeedForward _feedForward;
        private readonly LayerNorm _layerNorm1;
        private readonly LayerNorm _layerNorm2;

        /// <summary>
        /// Initializes a new instance of the TransformerBlock class.
        /// </summary>
        /// <param name="embeddingDim">The embedding dimension.</param>
        /// <param name="numHeads">The number of attention heads.</param>
        /// <param name="ffDim">The feed-forward hidden dimension.</param>
        /// <param name="dropoutRate">The dropout rate.</param>
        /// <param name="contextSize">The context size for causal masking.</param>
        public TransformerBlock(
            int embeddingDim,
            int numHeads,
            int ffDim,
            float dropoutRate,
            int contextSize) : base("TransformerBlock")
        {
            _attention = new MultiHeadAttention(embeddingDim, numHeads, dropoutRate, contextSize);
            _feedForward = new FeedForward(embeddingDim, ffDim, dropoutRate);
            _layerNorm1 = LayerNorm(embeddingDim);
            _layerNorm2 = LayerNorm(embeddingDim);

            RegisterComponents();
        }

        /// <summary>
        /// Forward pass through the transformer block.
        /// </summary>
        /// <param name="x">Input tensor [batch_size, sequence_length, embedding_dim].</param>
        /// <returns>Output tensor [batch_size, sequence_length, embedding_dim].</returns>
        public override Tensor forward(Tensor x)
        {
            // Self-attention with residual connection (pre-norm)
            Tensor normed = _layerNorm1.forward(x);
            x = x + _attention.forward(normed);

            // Feed-forward with residual connection (pre-norm)
            normed = _layerNorm2.forward(x);
            x = x + _feedForward.forward(normed);

            return x;
        }
    }
}
