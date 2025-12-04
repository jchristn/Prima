namespace Prima.Core
{
    using TorchSharp;
    using TorchSharp.Modules;
    using static TorchSharp.torch;
    using static TorchSharp.torch.nn;

    /// <summary>
    /// Position-wise feed-forward network.
    /// </summary>
    public class FeedForward : Module<Tensor, Tensor>
    {
        private readonly Linear _linear1;
        private readonly Linear _linear2;
        private readonly Dropout _dropout;

        /// <summary>
        /// Initializes a new instance of the FeedForward class.
        /// </summary>
        /// <param name="embeddingDim">The embedding dimension.</param>
        /// <param name="hiddenDim">The hidden layer dimension.</param>
        /// <param name="dropoutRate">The dropout rate.</param>
        public FeedForward(int embeddingDim, int hiddenDim, float dropoutRate) : base("FeedForward")
        {
            _linear1 = Linear(embeddingDim, hiddenDim);
            _linear2 = Linear(hiddenDim, embeddingDim);
            _dropout = Dropout(dropoutRate);

            RegisterComponents();
        }

        /// <summary>
        /// Forward pass through feed-forward network.
        /// </summary>
        /// <param name="x">Input tensor [batch_size, sequence_length, embedding_dim].</param>
        /// <returns>Output tensor [batch_size, sequence_length, embedding_dim].</returns>
        public override Tensor forward(Tensor x)
        {
            x = _linear1.forward(x);
            x = functional.gelu(x);
            x = _dropout.forward(x);
            x = _linear2.forward(x);
            return x;
        }
    }
}
