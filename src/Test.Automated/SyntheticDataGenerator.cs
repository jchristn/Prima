namespace Test.Automated
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    /// <summary>
    /// Generates synthetic text data for training and fine-tuning tests.
    /// </summary>
    public static class SyntheticDataGenerator
    {
        private static readonly string[] Subjects = new string[]
        {
            "The cat", "A dog", "The bird", "A mouse", "The fish",
            "The teacher", "A student", "The doctor", "A nurse", "The chef",
            "The programmer", "A scientist", "The artist", "A musician", "The writer"
        };

        private static readonly string[] Verbs = new string[]
        {
            "runs", "jumps", "walks", "sleeps", "eats",
            "thinks", "works", "plays", "reads", "writes",
            "sings", "dances", "laughs", "cries", "dreams"
        };

        private static readonly string[] Adverbs = new string[]
        {
            "quickly", "slowly", "happily", "sadly", "quietly",
            "loudly", "carefully", "eagerly", "patiently", "gracefully"
        };

        private static readonly string[] Objects = new string[]
        {
            "in the park", "at home", "in the garden", "at school", "in the office",
            "by the river", "on the mountain", "in the city", "at the beach", "in the forest"
        };

        private static readonly string[] Connectors = new string[]
        {
            "Then", "After that", "Next", "Meanwhile", "Later",
            "Soon", "Eventually", "Finally", "Suddenly", "Afterwards"
        };

        private static readonly string[] StoryStarters = new string[]
        {
            "Once upon a time",
            "Long ago",
            "In a distant land",
            "There once was",
            "It all began when"
        };

        /// <summary>
        /// Generates training data with simple sentence patterns.
        /// </summary>
        /// <param name="outputDirectory">The directory to write files to.</param>
        /// <param name="numberOfFiles">Number of files to generate.</param>
        /// <param name="sentencesPerFile">Number of sentences per file.</param>
        /// <returns>Total characters generated.</returns>
        public static long GenerateTrainingData(string outputDirectory, int numberOfFiles, int sentencesPerFile)
        {
            if (!Directory.Exists(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            Random random = new Random(42);
            long totalCharacters = 0;

            for (int fileIndex = 0; fileIndex < numberOfFiles; fileIndex++)
            {
                List<string> sentences = new List<string>();

                for (int sentenceIndex = 0; sentenceIndex < sentencesPerFile; sentenceIndex++)
                {
                    string sentence = GenerateSentence(random);
                    sentences.Add(sentence);
                }

                string content = string.Join(" ", sentences);
                string filePath = Path.Combine(outputDirectory, $"training_data_{fileIndex:D3}.txt");
                File.WriteAllText(filePath, content);

                totalCharacters += content.Length;
            }

            return totalCharacters;
        }

        /// <summary>
        /// Generates fine-tuning data with a specific style (story-like).
        /// </summary>
        /// <param name="outputDirectory">The directory to write files to.</param>
        /// <param name="numberOfFiles">Number of files to generate.</param>
        /// <param name="paragraphsPerFile">Number of paragraphs per file.</param>
        /// <returns>Total characters generated.</returns>
        public static long GenerateFineTuningData(string outputDirectory, int numberOfFiles, int paragraphsPerFile)
        {
            if (!Directory.Exists(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            Random random = new Random(123);
            long totalCharacters = 0;

            for (int fileIndex = 0; fileIndex < numberOfFiles; fileIndex++)
            {
                List<string> paragraphs = new List<string>();

                for (int paragraphIndex = 0; paragraphIndex < paragraphsPerFile; paragraphIndex++)
                {
                    string paragraph = GenerateStoryParagraph(random);
                    paragraphs.Add(paragraph);
                }

                string content = string.Join("\n\n", paragraphs);
                string filePath = Path.Combine(outputDirectory, $"finetune_data_{fileIndex:D3}.txt");
                File.WriteAllText(filePath, content);

                totalCharacters += content.Length;
            }

            return totalCharacters;
        }

        /// <summary>
        /// Generates a variety of test prompts for inference testing.
        /// </summary>
        /// <returns>Array of test prompts.</returns>
        public static string[] GenerateTestPrompts()
        {
            return new string[]
            {
                "The cat ",
                "A dog runs ",
                "The teacher ",
                "Once upon a time ",
                "In the park ",
                "The programmer writes ",
                "A scientist ",
                "The bird sings ",
                "Long ago ",
                "The chef "
            };
        }

        private static string GenerateSentence(Random random)
        {
            string subject = Subjects[random.Next(Subjects.Length)];
            string verb = Verbs[random.Next(Verbs.Length)];
            string adverb = Adverbs[random.Next(Adverbs.Length)];
            string obj = Objects[random.Next(Objects.Length)];

            int pattern = random.Next(4);

            switch (pattern)
            {
                case 0:
                    return $"{subject} {verb} {adverb}.";
                case 1:
                    return $"{subject} {verb} {obj}.";
                case 2:
                    return $"{subject} {adverb} {verb} {obj}.";
                default:
                    return $"{subject} {verb}.";
            }
        }

        private static string GenerateStoryParagraph(Random random)
        {
            List<string> sentences = new List<string>();

            string starter = StoryStarters[random.Next(StoryStarters.Length)];
            string subject = Subjects[random.Next(Subjects.Length)].ToLower();
            if (subject.StartsWith("the ") || subject.StartsWith("a "))
            {
                subject = subject.Substring(subject.IndexOf(' ') + 1);
            }

            sentences.Add($"{starter}, there was a {subject} who loved to explore.");

            int additionalSentences = random.Next(3, 6);
            for (int i = 0; i < additionalSentences; i++)
            {
                string connector = Connectors[random.Next(Connectors.Length)];
                string action = GenerateSentence(random);
                sentences.Add($"{connector}, {action.ToLower()}");
            }

            sentences.Add("And that is how the story goes.");

            return string.Join(" ", sentences);
        }
    }
}
