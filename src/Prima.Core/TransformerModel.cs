namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using TorchSharp;
    using TorchSharp.Modules;
    using static TorchSharp.torch;
    using static TorchSharp.torch.nn;

    /// <summary>
    /// A GPT-style transformer language model implemented with TorchSharp.
    /// </summary>
    public class TransformerModel : Module<Tensor, Tensor>
    {
        private readonly Embedding _tokenEmbedding;
        private readonly Embedding _positionEmbedding;
        private readonly ModuleList<TransformerBlock> _blocks;
        private readonly LayerNorm _layerNorm;
        private readonly Linear _outputProjection;
        private readonly Dropout _dropout;
        private readonly int _contextSize;
        private readonly int _vocabularySize;
        private readonly int _eosToken;

        /// <summary>
        /// Initializes a new instance of the TransformerModel class.
        /// </summary>
        /// <param name="configuration">The model configuration.</param>
        /// <param name="eosToken">End of sequence token ID (default: 2).</param>
        public TransformerModel(ModelConfiguration configuration, int eosToken = 2) : base("TransformerModel")
        {
            _eosToken = eosToken;
            _contextSize = configuration.ContextSize;
            _vocabularySize = configuration.VocabularySize;

            _tokenEmbedding = Embedding(
                configuration.VocabularySize,
                configuration.EmbeddingDimension);

            _positionEmbedding = Embedding(
                configuration.ContextSize,
                configuration.EmbeddingDimension);

            _dropout = Dropout(configuration.DropoutRate);

            _blocks = new ModuleList<TransformerBlock>();
            for (int i = 0; i < configuration.NumberOfLayers; i++)
            {
                _blocks.Add(new TransformerBlock(
                    configuration.EmbeddingDimension,
                    configuration.NumberOfHeads,
                    configuration.FeedForwardDimension,
                    configuration.DropoutRate,
                    configuration.ContextSize));
            }

            _layerNorm = LayerNorm(configuration.EmbeddingDimension);

            _outputProjection = Linear(
                configuration.EmbeddingDimension,
                configuration.VocabularySize,
                hasBias: false);

            RegisterComponents();

            // Move entire model to the current device
            this.to(DeviceManager.CurrentDevice);
        }

        /// <summary>
        /// Gets the device this model is running on.
        /// </summary>
        public Device Device => DeviceManager.CurrentDevice;

        /// <summary>
        /// Computes the logits for the token that follows <paramref name="tokens"/>. Only the last
        /// context-size tokens are fed to the model. Runs in evaluation mode without gradients.
        /// </summary>
        /// <param name="tokens">The token sequence so far (at least one token).</param>
        /// <returns>One logit per vocabulary entry, copied to the CPU.</returns>
        public float[] GetNextTokenLogits(IReadOnlyList<long> tokens)
        {
            if (tokens == null)
            {
                throw new ArgumentNullException(nameof(tokens));
            }

            if (tokens.Count == 0)
            {
                throw new ArgumentException("At least one token is required.", nameof(tokens));
            }

            bool wasTraining = this.training;
            this.eval();

            try
            {
                using (no_grad())
                using (DisposeScope scope = NewDisposeScope())
                {
                    int start = Math.Max(0, tokens.Count - _contextSize);
                    long[] context = new long[tokens.Count - start];
                    for (int i = 0; i < context.Length; i++)
                    {
                        context[i] = tokens[start + i];
                    }

                    Tensor input = tensor(context, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice).unsqueeze(0);
                    Tensor logits = this.forward(input);
                    Tensor last = logits[0, -1].to(ScalarType.Float32).cpu();
                    return last.data<float>().ToArray();
                }
            }
            finally
            {
                if (wasTraining)
                {
                    this.train();
                }
            }
        }

        /// <summary>
        /// Generates new tokens with full sampling control (temperature, top-k, top-p, repetition penalty).
        /// </summary>
        /// <param name="promptTokens">The starting token sequence (at least one token).</param>
        /// <param name="options">Sampling options.</param>
        /// <returns>The newly generated tokens only (not the prompt). Generation stops before the end-of-sequence token when <see cref="GenerationOptions.StopAtEndOfSequence"/> is set.</returns>
        public IEnumerable<long> GenerateTokens(long[] promptTokens, GenerationOptions options)
        {
            if (promptTokens == null)
            {
                throw new ArgumentNullException(nameof(promptTokens));
            }

            if (promptTokens.Length == 0)
            {
                throw new ArgumentException("At least one prompt token is required.", nameof(promptTokens));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            options.Validate();
            return GenerateTokensIterator(promptTokens, options);
        }

        private IEnumerable<long> GenerateTokensIterator(long[] promptTokens, GenerationOptions options)
        {
            Random random = options.Seed.HasValue ? new Random(options.Seed.Value) : new Random();
            List<long> context = new List<long>(promptTokens);

            for (int i = 0; i < options.MaxNewTokens; i++)
            {
                float[] logits = GetNextTokenLogits(context);
                long next = TokenSampler.SampleNextToken(logits, context, options, random);
                if (options.StopAtEndOfSequence && next == _eosToken)
                {
                    yield break;
                }

                context.Add(next);
                yield return next;
            }
        }

        /// <summary>
        /// Forward pass through the transformer model.
        /// </summary>
        /// <param name="input">Input tensor of token indices [batch_size, sequence_length].</param>
        /// <returns>Output logits tensor [batch_size, sequence_length, vocabulary_size].</returns>
        public override Tensor forward(Tensor input)
        {
            long batchSize = input.shape[0];
            long sequenceLength = input.shape[1];

            // Create position indices
            Tensor positions = arange(sequenceLength, dtype: ScalarType.Int64, device: input.device);
            positions = positions.unsqueeze(0).expand(batchSize, sequenceLength);

            // Get embeddings
            Tensor tokenEmbed = _tokenEmbedding.forward(input);
            Tensor positionEmbed = _positionEmbedding.forward(positions);

            // Combine embeddings
            Tensor x = _dropout.forward(tokenEmbed + positionEmbed);

            // Pass through transformer blocks
            foreach (TransformerBlock block in _blocks)
            {
                x = block.forward(x);
            }

            // Final layer norm and projection
            x = _layerNorm.forward(x);
            Tensor logits = _outputProjection.forward(x);

            return logits;
        }

        /// <summary>
        /// Generates tokens autoregressively given a starting sequence.
        /// </summary>
        /// <param name="startTokens">Starting token sequence [1, start_length].</param>
        /// <param name="maxNewTokens">Maximum number of new tokens to generate.</param>
        /// <param name="temperature">Sampling temperature (higher = more random).</param>
        /// <returns>Generated token sequence.</returns>
        public long[] Generate(long[] startTokens, int maxNewTokens, float temperature = 1.0f)
        {
            List<long> result = new List<long>(startTokens);

            bool wasTraining = this.training;
            this.eval();

            try
            {
                using (no_grad())
                {
                    for (int i = 0; i < maxNewTokens; i++)
                    {
                        long? nextToken = GenerateNextToken(result, temperature);
                        if (nextToken == null || nextToken == _eosToken)
                        {
                            break;
                        }
                        result.Add(nextToken.Value);
                    }
                }
            }
            finally
            {
                if (wasTraining)
                {
                    this.train();
                }
            }

            return result.ToArray();
        }

        /// <summary>
        /// Generates tokens autoregressively with streaming output.
        /// </summary>
        /// <param name="startTokens">Starting token sequence.</param>
        /// <param name="maxNewTokens">Maximum number of new tokens to generate.</param>
        /// <param name="temperature">Sampling temperature (higher = more random).</param>
        /// <returns>Enumerable of generated tokens (including start tokens first, then new tokens).</returns>
        public IEnumerable<long> GenerateStreaming(long[] startTokens, int maxNewTokens, float temperature = 1.0f)
        {
            List<long> result = new List<long>(startTokens);

            // Yield start tokens first
            foreach (long token in startTokens)
            {
                yield return token;
            }

            bool wasTraining = this.training;
            this.eval();

            try
            {
                using (no_grad())
                {
                    for (int i = 0; i < maxNewTokens; i++)
                    {
                        long? nextToken = GenerateNextToken(result, temperature);
                        if (nextToken == null || nextToken == _eosToken)
                        {
                            break;
                        }
                        result.Add(nextToken.Value);
                        yield return nextToken.Value;
                    }
                }
            }
            finally
            {
                if (wasTraining)
                {
                    this.train();
                }
            }
        }

        /// <summary>
        /// Generates a single next token given the current sequence.
        /// </summary>
        /// <param name="currentTokens">The current token sequence.</param>
        /// <param name="temperature">Sampling temperature.</param>
        /// <returns>The next token, or null if generation should stop.</returns>
        private long? GenerateNextToken(List<long> currentTokens, float temperature)
        {
            // Keeps the tensors alive while libtorch uses them, see LanguageModel.TrainStep.
            using DisposeScope scope = NewDisposeScope();

            // Get the context window (last _contextSize tokens)
            int startIdx = Math.Max(0, currentTokens.Count - _contextSize);
            long[] contextTokens = currentTokens.Skip(startIdx).ToArray();

            // Create input tensor on the correct device
            Tensor input = tensor(contextTokens, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice).unsqueeze(0);

            // Get logits
            Tensor logits = this.forward(input);

            // Get logits for the last position
            Tensor lastLogits = logits[0, -1];

            // Apply temperature
            if (temperature != 1.0f)
            {
                lastLogits = lastLogits / temperature;
            }

            // Convert to probabilities
            Tensor probs = functional.softmax(lastLogits, dim: -1);

            // Sample from the distribution
            Tensor nextToken = multinomial(probs, 1);
            long nextTokenId = nextToken.item<long>();

            return nextTokenId;
        }
    }
}
