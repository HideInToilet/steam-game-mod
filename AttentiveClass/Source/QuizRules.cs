using System;
using System.Collections.Generic;
using System.Linq;

namespace AttentiveClass
{
    [Serializable]
    public sealed class Vocabulary
    {
        public string word;
        public string phonetic;
        public string meaning;
        public string level;
        public string pos;
        public string title, author;
    }

    public sealed class QuizRound
    {
        public const double AnswerSeconds = 5;
        public const double CooldownSeconds = 20;
        public int Id;
        public ulong Teacher, Student;
        public bool IsNpc;
        public bool NpcCorrect = true;
        public double Deadline, CooldownUntil;
        public double StartedAt;
        public string Word;
        public string Meaning;
        public string Prompt;
        public bool Reverse;
        public string[] Options;
        public int CorrectIndex;
        public int Choice = -1;
        public bool Submitted;

        public bool Submit(ulong sender, int id, int choice, double now)
        {
            if (IsNpc || sender != Student || id != Id || choice < 0 || choice >= (Options?.Length ?? 4) || Submitted || now >= Deadline)
                return false;
            Choice = choice;
            Submitted = true;
            return true;
        }

        public bool? Result(double now)
        {
            if (now < Deadline) return null;
            return IsNpc ? NpcCorrect : Submitted && Choice == CorrectIndex;
        }
    }

    public sealed class VocabularyDeck
    {
        private readonly Vocabulary[] words;
        private readonly Random random;
        private readonly Queue<int> deck = new Queue<int>();
        private int previous = -1;
        private int drawCount;
        private readonly Dictionary<string, int> errors = new Dictionary<string, int>();
        private readonly HashSet<int> lessonSeen = new HashSet<int>();
        private readonly Dictionary<int, int> lastDrawnAt = new Dictionary<int, int>();
        private readonly Dictionary<(string pos, string level), Vocabulary[]> groups;
        private int wrongWeight;
        public int Count => words.Length;

        public VocabularyDeck(IEnumerable<Vocabulary> source, int? seed = null, string difficulty = "Mixed", int wrongWordWeight = 3)
        {
            words = source.Where(w => w != null && !string.IsNullOrWhiteSpace(w.word) && !string.IsNullOrWhiteSpace(w.meaning) && (difficulty == "Mixed" || w.level == difficulty))
                .GroupBy(w => w.word, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToArray();
            if (words.Length < 4 || words.Select(w => w.meaning).Distinct().Count() < 4)
                throw new ArgumentException("词库至少需要四个词汇和四种不同释义。");
            random = seed.HasValue ? new Random(seed.Value) : new Random();
            wrongWeight = Math.Max(1, wrongWordWeight);
            groups = words.GroupBy(w => (w.pos, w.level)).ToDictionary(g => g.Key, g => g.ToArray());
        }

        public Vocabulary Next()
        {
            if (lessonSeen.Count >= words.Length) lessonSeen.Clear();
            int minReviewGap = Math.Min(words.Length - 1, 3);
            // Review missed words moderately across lessons without repeating words already shown in the current lesson.
            if (wrongWeight > 1 && errors.Count > 0)
            {
                var review = words.Select((w, i) => (word: w, index: i))
                    .Where(x => x.index != previous && !lessonSeen.Contains(x.index) && errors.ContainsKey(x.word.word) &&
                        (!lastDrawnAt.TryGetValue(x.index, out int seenAt) || drawCount - seenAt >= minReviewGap))
                    .ToArray();
                int total = review.Sum(x => Weight(x.word.word));
                if (total > 0 && random.NextDouble() < ReviewProbability(total))
                {
                    int pick = random.Next(total);
                    foreach (var item in review)
                        if ((pick -= Weight(item.word.word)) < 0) return Commit(item.index);
                }
            }
            return Commit(DrawFromDeck());
        }

        private double ReviewProbability(int totalWeight)
        {
            if (wrongWeight <= 1 || totalWeight <= 0) return 0;
            double levelCap = Math.Min(0.5, (wrongWeight - 1) / 18.0);
            return levelCap * totalWeight / (totalWeight + 2.0);
        }

        private int DrawFromDeck()
        {
            int remaining = deck.Count;
            while (remaining-- > 0)
            {
                int candidate = deck.Dequeue();
                if (candidate != previous && !lessonSeen.Contains(candidate)) return candidate;
                deck.Enqueue(candidate);
            }
            deck.Clear();
            var indices = Enumerable.Range(0, words.Length).Where(i => i != previous && !lessonSeen.Contains(i)).ToArray();
            if (indices.Length == 0)
            {
                lessonSeen.Clear();
                indices = Enumerable.Range(0, words.Length).Where(i => i != previous).ToArray();
            }
            Shuffle(indices);
            foreach (int i in indices) deck.Enqueue(i);
            return deck.Dequeue();
        }

        private Vocabulary Commit(int index)
        {
            previous = index;
            drawCount++;
            lastDrawnAt[index] = drawCount;
            lessonSeen.Add(index);
            return words[index];
        }

        private int Weight(string word) => Math.Min(errors[word], 5);
        public void SetWrongWordWeight(int wrongWordWeight) => wrongWeight = Math.Max(1, wrongWordWeight);
        public void StartLesson() => lessonSeen.Clear();
        public void RecordMistake(string word)
        {
            if (string.IsNullOrEmpty(word)) return;
            errors[word] = errors.TryGetValue(word, out var count) ? count + 1 : 1;
        }
        public void RecordMastery(string word)
        {
            if (string.IsNullOrEmpty(word) || !errors.TryGetValue(word, out var count)) return;
            if (count <= 1) errors.Remove(word);
            else errors[word] = count - 1;
        }
        public void ResetReview() { errors.Clear(); lessonSeen.Clear(); lastDrawnAt.Clear(); }

        public string[] Options(Vocabulary answer, out int correct, bool reverse = false)
        {
            int distractors = answer.level == "Poetry" ? 2 : 3;
            var candidates = groups[(answer.pos, answer.level)].Where(w => w.word != answer.word && w.meaning != answer.meaning && !Overlaps(w.meaning, answer.meaning))
                .Select(w => reverse ? w.word : w.meaning).Distinct().ToArray();
            if (candidates.Length < distractors) throw new InvalidOperationException("没有足够的不重复干扰项。");
            // Partial shuffle gives an unbiased sample without sorting the dictionary.
            for (int i = 0; i < distractors; i++)
            {
                int j = random.Next(i, candidates.Length);
                string t = candidates[i]; candidates[i] = candidates[j]; candidates[j] = t;
            }
            string solution = reverse ? answer.word : answer.meaning;
            var options = new[] { solution }.Concat(candidates.Take(distractors)).ToArray();
            Shuffle(options);
            correct = Array.IndexOf(options, solution);
            return options;
        }

        private static bool Overlaps(string left, string right)
        {
            var a = left.Split(new[] { '；', ';', '，', ',', '、', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var b = right.Split(new[] { '；', ';', '，', ',', '、', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return a.Any(x => b.Any(y => x.Trim() == y.Trim()));
        }

        private void Shuffle<T>(T[] values)
        {
            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                T t = values[i]; values[i] = values[j]; values[j] = t;
            }
        }
    }
}
