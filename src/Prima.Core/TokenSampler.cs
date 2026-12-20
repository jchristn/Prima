namespace Prima.Core
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Turns next-token logits into a sampled token, applying repetition penalty, temperature, top-k and top-p.
    /// Works on plain arrays so it can be used (and tested) without a model.
    /// </summary>
    public static class TokenSampler
    {
        /// <summary>
        /// Applies the repetition penalty to logits in place.
        /// </summary>
        /// <param name="logits">Logits for every vocabulary entry; modified in place.</param>
        /// <param name="previousTokens">Tokens already in the context.</param>
        /// <param name="penalty">The penalty; 1 leaves the logits unchanged.</param>
        /// <param name="window">How many of the most recent tokens to consider; 0 uses all of them.</param>
        public static void ApplyRepetitionPenalty(float[] logits, IReadOnlyList<long>? previousTokens, float penalty, int window = 0)
        {
            if (logits == null)
            {
                throw new ArgumentNullException(nameof(logits));
            }

            if (previousTokens == null || previousTokens.Count == 0 || penalty == 1.0f)
            {
                return;
            }

            if (!(penalty > 0f))
            {
                throw new ArgumentOutOfRangeException(nameof(penalty), penalty, "Penalty must be greater than 0.");
            }

            int start = window > 0 ? Math.Max(0, previousTokens.Count - window) : 0;
            HashSet<long> seen = new HashSet<long>();
            for (int i = start; i < previousTokens.Count; i++)
            {
                long token = previousTokens[i];
                if (token < 0 || token >= logits.Length || !seen.Add(token))
                {
                    continue;
                }

                float value = logits[token];
                logits[token] = value > 0f ? value / penalty : value * penalty;
            }
        }

        /// <summary>
        /// Computes the sampling distribution for the next token.
        /// </summary>
        /// <param name="logits">Raw logits for every vocabulary entry (not modified).</param>
        /// <param name="previousTokens">Tokens already in the context, used for the repetition penalty. May be null.</param>
        /// <param name="options">Sampling options.</param>
        /// <returns>Probabilities that sum to 1; filtered-out tokens have probability 0.</returns>
        public static float[] ComputeProbabilities(ReadOnlySpan<float> logits, IReadOnlyList<long>? previousTokens, GenerationOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (logits.Length == 0)
            {
                throw new ArgumentException("Logits cannot be empty.", nameof(logits));
            }

            options.Validate();

            float[] scores = logits.ToArray();
            ApplyRepetitionPenalty(scores, previousTokens, options.RepetitionPenalty, options.RepetitionPenaltyWindow);

            float[] probabilities = new float[scores.Length];

            // Greedy decoding: all probability on the most likely token.
            if (options.Temperature <= 0f)
            {
                probabilities[ArgMax(scores)] = 1f;
                return probabilities;
            }

            if (options.Temperature != 1.0f)
            {
                for (int i = 0; i < scores.Length; i++)
                {
                    scores[i] /= options.Temperature;
                }
            }

            // Tokens ordered from most to least likely (ties keep the lower token ID first).
            int[] order = new int[scores.Length];
            for (int i = 0; i < order.Length; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (a, b) =>
            {
                int byScore = scores[b].CompareTo(scores[a]);
                return byScore != 0 ? byScore : a.CompareTo(b);
            });

            int keep = order.Length;
            if (options.TopK > 0 && options.TopK < keep)
            {
                keep = options.TopK;
            }

            // Softmax over the kept tokens (subtract the max for numerical stability).
            double max = scores[order[0]];
            double sum = 0.0;
            double[] exp = new double[keep];
            for (int rank = 0; rank < keep; rank++)
            {
                double value = scores[order[rank]];
                exp[rank] = double.IsNegativeInfinity(value) ? 0.0 : Math.Exp(value - max);
                sum += exp[rank];
            }

            if (!(sum > 0.0) || double.IsNaN(sum))
            {
                probabilities[order[0]] = 1f;
                return probabilities;
            }

            // Nucleus filtering: smallest prefix whose cumulative probability reaches TopP (always at least one token).
            if (options.TopP < 1.0f)
            {
                double cumulative = 0.0;
                int nucleus = 0;
                while (nucleus < keep)
                {
                    cumulative += exp[nucleus] / sum;
                    nucleus++;
                    if (cumulative >= options.TopP - 1e-7)
                    {
                        break;
                    }
                }

                double nucleusSum = 0.0;
                for (int rank = 0; rank < nucleus; rank++)
                {
                    nucleusSum += exp[rank];
                }

                keep = nucleus;
                sum = nucleusSum;
            }

            for (int rank = 0; rank < keep; rank++)
            {
                probabilities[order[rank]] = (float)(exp[rank] / sum);
            }

            return probabilities;
        }

        /// <summary>
        /// Draws a token from a probability distribution.
        /// </summary>
        /// <param name="probabilities">Probabilities that sum to (about) 1.</param>
        /// <param name="random">Random number source.</param>
        /// <returns>The sampled token ID.</returns>
        public static int Sample(float[] probabilities, Random random)
        {
            if (probabilities == null)
            {
                throw new ArgumentNullException(nameof(probabilities));
            }

            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            double total = 0.0;
            int last = -1;
            for (int i = 0; i < probabilities.Length; i++)
            {
                if (probabilities[i] > 0f)
                {
                    total += probabilities[i];
                    last = i;
                }
            }

            if (last < 0)
            {
                throw new ArgumentException("At least one probability must be greater than 0.", nameof(probabilities));
            }

            double target = random.NextDouble() * total;
            double cumulative = 0.0;
            for (int i = 0; i <= last; i++)
            {
                if (probabilities[i] <= 0f)
                {
                    continue;
                }

                cumulative += probabilities[i];
                if (target < cumulative)
                {
                    return i;
                }
            }

            return last;
        }

        /// <summary>
        /// Computes the sampling distribution and draws the next token.
        /// </summary>
        /// <param name="logits">Raw logits for every vocabulary entry.</param>
        /// <param name="previousTokens">Tokens already in the context (for the repetition penalty). May be null.</param>
        /// <param name="options">Sampling options.</param>
        /// <param name="random">Random number source.</param>
        /// <returns>The sampled token ID.</returns>
        public static int SampleNextToken(ReadOnlySpan<float> logits, IReadOnlyList<long>? previousTokens, GenerationOptions options, Random random)
        {
            return Sample(ComputeProbabilities(logits, previousTokens, options), random);
        }

        private static int ArgMax(float[] values)
        {
            int best = 0;
            for (int i = 1; i < values.Length; i++)
            {
                if (values[i] > values[best])
                {
                    best = i;
                }
            }

            return best;
        }
    }
}
