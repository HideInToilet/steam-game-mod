using System;
using System.Collections.Generic;

namespace AttentiveClass
{
    public sealed class LessonVocabulary
    {
        private readonly List<Vocabulary> words = new List<Vocabulary>();
        private readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        public int Count => words.Count;
        public bool Record(Vocabulary word)
        {
            if (word == null || !seen.Add(word.word)) return false;
            words.Add(word); return true;
        }
        public Vocabulary Pick(Random random) => words.Count == 0 ? null : words[random.Next(words.Count)];
        public void Clear() { words.Clear(); seen.Clear(); }
    }
}
