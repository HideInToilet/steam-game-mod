using System;
using System.Collections.Generic;

namespace AttentiveClass
{
    [Serializable]
    public sealed class LessonSettings
    {
        public double answerSeconds = 5;
        public double cooldownSeconds = 20;
        public float writingSeconds = 3;
        public double wordCooldownSeconds = 25;
        public double npcCorrectRate = 1;
        public string difficulty = "Mixed";
        public string contentMode = "English";
        public bool IsPoetry => contentMode == "Poetry";
        public LessonSettings Copy() => (LessonSettings)MemberwiseClone();
        public int wrongWordWeight = 3;
        public string askKey = "G", nextWordKey = "R", reviewKey = "H";

        public void Validate()
        {
            if (contentMode != "English" && contentMode != "Poetry")
                throw new ArgumentException("contentMode 必须为 English 或 Poetry。");
            if (!Finite(answerSeconds) || answerSeconds < 2 || answerSeconds > 60)
                throw new ArgumentException("answerSeconds 必须在 2—60 秒之间。");
            if (!Finite(cooldownSeconds) || cooldownSeconds < answerSeconds || cooldownSeconds > 300)
                throw new ArgumentException("cooldownSeconds 必须不小于答题时间，且不超过 300 秒。");
            if (!Finite(writingSeconds) || writingSeconds < 1 || writingSeconds > 30)
                throw new ArgumentException("writingSeconds 必须在 1—30 秒之间。");
            if (!Finite(wordCooldownSeconds) || wordCooldownSeconds < 1 || wordCooldownSeconds > 300)
                throw new ArgumentException("wordCooldownSeconds 必须在 1—300 秒之间。");
            if (!Finite(npcCorrectRate) || npcCorrectRate < 0 || npcCorrectRate > 1)
                throw new ArgumentException("npcCorrectRate 必须在 0—1 之间。");
            if (difficulty != "Mixed" && difficulty != "CET4" && difficulty != "CET6")
                throw new ArgumentException("difficulty 必须为 Mixed、CET4 或 CET6。");
            if (wrongWordWeight < 1 || wrongWordWeight > 10)
                throw new ArgumentException("wrongWordWeight 必须在 1—10 之间。");
        }
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }

    [Serializable]
    public sealed class MistakeEntry
    {
        public string word, meaning;
        public int count;
    }

    public sealed class MistakeBook
    {
        private readonly Dictionary<string, MistakeEntry> entries = new Dictionary<string, MistakeEntry>();
        public void Record(string word, string meaning)
        {
            if (!entries.TryGetValue(word, out var entry)) entries[word] = entry = new MistakeEntry { word = word, meaning = meaning };
            entry.count++;
        }
        public MistakeEntry[] Snapshot()
        {
            var result = new List<MistakeEntry>(entries.Values);
            result.Sort((a, b) => { int c = b.count.CompareTo(a.count); return c != 0 ? c : string.CompareOrdinal(a.word, b.word); });
            return result.ToArray();
        }
        public void Clear() => entries.Clear();
    }

    public static class ProtocolVersion
    {
        public const string Current = "1.4.4";
        public static bool Matches(string version, string hash, string localHash) => version == Current && hash == localHash;
    }

    public static class QuizEligibility
    {
        public static bool CanStart(int activeQuestions, int requestedRevision, int currentRevision) => activeQuestions == 0 && requestedRevision == currentRevision;
        public static bool Cancel(bool teacherPresent, bool studentPresent) => !teacherPresent || !studentPresent;
    }
}
