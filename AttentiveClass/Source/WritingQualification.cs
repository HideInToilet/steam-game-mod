using System;
using System.Collections.Generic;

namespace AttentiveClass
{
    // Only accepted, complete native writing sessions grant one nomination.
    public sealed class WritingQualification
    {
        private readonly HashSet<ulong> ready = new HashSet<ulong>();
        private readonly HashSet<(ulong teacher, ulong board, uint session)> completed = new HashSet<(ulong, ulong, uint)>();
        private readonly Dictionary<(ulong teacher, ulong board), uint> sessions = new Dictionary<(ulong, ulong), uint>();
        private readonly HashSet<(ulong teacher, ulong board, uint session)> invalidated = new HashSet<(ulong, ulong, uint)>();
        public IEnumerable<ulong> ReadyTeachers => ready;
        public bool CanAsk(ulong teacher) => ready.Contains(teacher);
        public bool Consume(ulong teacher) => ready.Remove(teacher);

        public bool Observe(ulong teacher, ulong board, uint session, float progress)
        {
            if (teacher == 0 || board == 0 || float.IsNaN(progress) || float.IsInfinity(progress)) return false;
            var key = (teacher, board, session);
            sessions[(teacher, board)] = session;
            if (progress < 1f || progress > 1f || invalidated.Contains(key) || !completed.Add(key)) return false;
            return ready.Add(teacher);
        }

        public void ChangeWord()
        {
            ready.Clear();
            foreach (var pair in sessions) invalidated.Add((pair.Key.teacher, pair.Key.board, pair.Value));
        }

        public void Reset()
        {
            ready.Clear(); completed.Clear(); sessions.Clear(); invalidated.Clear();
        }
    }

    public static class BoardVisibility
    {
        public static float Opacity(float nativeOpacity, bool questionActive) => questionActive ? 0f : nativeOpacity;
    }
}
