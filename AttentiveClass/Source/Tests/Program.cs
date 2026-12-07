using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AttentiveClass;

int checks = 0;
void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
QuizRound Round(bool npc = false) => new QuizRound { Id = 1, Teacher = 10, Student = 20, IsNpc = npc, Deadline = 105, CooldownUntil = 120, CorrectIndex = 2 };
var human = Round();
Check(human.Submit(20, 1, 2, 100.1), "accept early correct answer");
Check(human.Result(104.999) == null, "do not expose early human answer");
Check(human.Result(105) == true, "resolve at exactly five seconds");
var npc = Round(true);
Check(npc.Result(104.999) == null && npc.Result(105) == true, "NPC shares exactly the same deadline");
var fallibleNpc = Round(true); fallibleNpc.NpcCorrect = false;
Check(fallibleNpc.Result(104.999) == null && fallibleNpc.Result(105) == false, "NPC failure remains hidden until the shared deadline");
Check(!npc.Submit(20, 1, 0, 101), "NPC cannot accept a forged answer");
var timeout = Round();
Check(timeout.Result(104.99) == null && timeout.Result(105) == false, "timeout is failure only at deadline");
Check(!timeout.Submit(20, 1, 2, 105), "reject late submissions");
var wrong = Round();
Check(!wrong.Submit(99, 1, 2, 101), "reject another player's answer");
Check(!wrong.Submit(20, 0, 2, 101), "reject stale quiz ID");
Check(!wrong.Submit(20, 1, -1, 101) && !wrong.Submit(20, 1, 4, 101), "reject invalid choice");
Check(wrong.Submit(20, 1, 0, 101), "accept wrong answer without early verdict");
Check(!wrong.Submit(20, 1, 2, 102), "first selection is final");
Check(wrong.Result(104.9) == null && wrong.Result(105) == false, "wrong answer resolves at deadline");
Check(QuizRound.CooldownSeconds == 20 && human.CooldownUntil - (human.Deadline - QuizRound.AnswerSeconds) == 20, "cooldown starts at nomination");
var writing = new WritingQualification();
Check(!writing.CanAsk(10), "a fresh lesson requires complete writing");
Check(!writing.Observe(10, 100, 1, .2f) && !writing.CanAsk(10), "partial writing cannot unlock nomination");
Check(!writing.Observe(10, 100, 1, .9999f), "nearly complete writing is insufficient");
Check(writing.Observe(10, 100, 1, 1f) && writing.CanAsk(10), "completed writing unlocks the writer");
Check(!writing.CanAsk(11), "completion belongs to its teacher");
Check(writing.Consume(10) && !writing.CanAsk(10), "nomination consumes the completion");
Check(!writing.Observe(10, 100, 1, 1f), "duplicate completion cannot restore a spent nomination");
Check(writing.Observe(10, 100, 2, 1f), "a new complete session grants another nomination");
writing.ChangeWord();
Check(!writing.CanAsk(10), "changing vocabulary clears completion");
Check(!writing.Observe(10, 100, 2, 1f), "old word completion cannot unlock new word");
writing.Observe(10, 100, 3, .3f);
writing.ChangeWord();
Check(!writing.Observe(10, 100, 3, 1f), "in-flight old word writing cannot unlock new word");
Check(writing.Observe(10, 100, 4, 1f), "fresh writing for new vocabulary unlocks nomination");
Check(!writing.Observe(11, 100, 1, float.NaN) && !writing.Observe(11, 100, 1, float.PositiveInfinity), "invalid progress cannot unlock nomination");
writing.Reset();
Check(!writing.CanAsk(10) && writing.Observe(10, 100, 1, 1f), "next lesson resets readiness and session tracking");
Check(BoardVisibility.Opacity(.45f, false) == .45f, "native fade is preserved outside questions");
Check(BoardVisibility.Opacity(1f, true) == 0f && BoardVisibility.Opacity(.45f, true) == 0f, "all answer writing is invisible during questions");
void Invalid(LessonSettings settings)
{
    bool rejected = false;
    try { settings.Validate(); } catch (ArgumentException) { rejected = true; }
    Check(rejected, "invalid configuration rejected");
}
var defaults = new LessonSettings(); defaults.Validate();
Check(defaults.answerSeconds == 5 && defaults.cooldownSeconds == 20 && defaults.npcCorrectRate == 1, "default gameplay settings");
Check(defaults.writingSeconds == 3 && defaults.reviewKey == "H", "short writing and accessible notebook shortcut");
Invalid(new LessonSettings { writingSeconds = float.NaN });
Invalid(new LessonSettings { writingSeconds = 0 });
Invalid(new LessonSettings { answerSeconds = double.NaN });
Invalid(new LessonSettings { cooldownSeconds = 4 });
Invalid(new LessonSettings { npcCorrectRate = 1.1 });
Invalid(new LessonSettings { difficulty = "unrecognized" });
Invalid(new LessonSettings { wrongWordWeight = 0 });
var custom = new LessonSettings { answerSeconds = 8, cooldownSeconds = 30, npcCorrectRate = .6, difficulty = "CET6" }; custom.Validate();
var customRound = Round(); customRound.Deadline = 100 + custom.answerSeconds; customRound.CooldownUntil = 100 + custom.cooldownSeconds;
Check(customRound.Result(107.99) == null && customRound.Result(108) == false, "custom duration uses the authoritative deadline");
var notebook = new MistakeBook(); notebook.Record("funding", "资金；资助"); notebook.Record("funding", "资金；资助"); notebook.Record("bug", "小虫；程序错误；窃听器");
Check(notebook.Snapshot().Length == 2 && notebook.Snapshot()[0].count == 2, "mistake book aggregates and orders errors");
notebook.Clear(); Check(notebook.Snapshot().Length == 0, "round mistake summary resets");
Check(QuizEligibility.Cancel(false, true) && QuizEligibility.Cancel(true, false) && !QuizEligibility.Cancel(true, true), "either participant leaving cancels the question");
Check(QuizEligibility.CanStart(0, 3, 3) && !QuizEligibility.CanStart(1, 3, 3), "concurrent teacher nominations are serialized");
Check(!QuizEligibility.CanStart(0, 2, 3), "nomination racing with vocabulary replacement is rejected");
Check(ProtocolVersion.Matches(ProtocolVersion.Current, "hashA", "hashA") && !ProtocolVersion.Matches("1.4.0", "hashA", "hashA") && !ProtocolVersion.Matches(ProtocolVersion.Current, "hashB", "hashA"), "version and dictionary handshake must both match");
var vocab = JsonSerializer.Deserialize<Vocabulary[]>(File.ReadAllText(args[0]), new JsonSerializerOptions { IncludeFields = true });
var deck = new VocabularyDeck(vocab, 42);
var seen = new System.Collections.Generic.HashSet<string>();
for (int i = 0; i < deck.Count; i++)
{
    var word = deck.Next();
    Check(seen.Add(word.word), "no repeat within deck cycle");
    var choices = deck.Options(word, out int correct);
    Check(choices.Length == 4 && choices.Distinct().Count() == 4, "four distinct options");
    Check(correct >= 0 && correct < 4 && choices[correct] == word.meaning, "exactly one dictionary answer");
    Check(word.word == word.word.ToLowerInvariant() && !string.IsNullOrWhiteSpace(word.pos), "dictionary spelling and POS are normalized");
    Check(!string.IsNullOrWhiteSpace(word.phonetic) && word.phonetic.Length <= 24 && System.Text.RegularExpressions.Regex.IsMatch(word.phonetic, @"^[a-z ()ˈˌːæðŋɑɒɔəɛɡɪʃʊʌʒθɜ]+$"), "dictionary entry has clean IPA phonetic");
    Check(word.meaning.Length <= 24 && word.meaning.Split('；').Length <= 3 && !System.Text.RegularExpressions.Regex.IsMatch(word.meaning, @"^[a-z]+\."), "short definitions have no visible POS clue");
    var cohort = vocab.Where(w => w.pos == word.pos && w.level == word.level).ToArray();
    Check(choices.All(c => cohort.Any(w => w.meaning == c)), "all distractors have matching level and POS");
    var reverse = deck.Options(word, out int reverseCorrect, true);
    Check(reverse[reverseCorrect] == word.word && reverse.Distinct().Count() == 4 && reverse.All(c => cohort.Any(w => w.word == c)), "reverse questions preserve cohort and one correct answer");
}
Check(!vocab.Any(w => w.word == "attent" || w.word == "grants"), "archaic and duplicate inflected entries excluded");
Check(vocab.Single(w => w.word == "funding").meaning == "资金；资助", "funding uses its common meaning");
foreach (string difficulty in new[] { "CET4", "CET6" })
{
    var filtered = new VocabularyDeck(vocab, 7, difficulty);
    for (int i = 0; i < filtered.Count; i++) Check(filtered.Next().level == difficulty, "difficulty pool is respected");
}
var sample = vocab.Where(w => w.level == "CET4" && w.pos == "n").Take(30).ToArray();
var reviewDeck = new VocabularyDeck(sample, 17);
reviewDeck.RecordMistake(sample[0].word);
int repeats = 0; string lastWord = null;
for (int lessonIdx = 0; lessonIdx < 200; lessonIdx++)
{
    reviewDeck.StartLesson();
    var seenInLesson = new System.Collections.Generic.HashSet<string>();
    for (int step = 0; step < 10; step++)
    {
        string next = reviewDeck.Next().word;
        Check(next != lastWord, "review draw does not immediately repeat a word");
        Check(seenInLesson.Add(next), "review draw does not repeat a word within the same lesson");
        if (next == sample[0].word) repeats++;
        lastWord = next;
    }
}
Check(repeats > 90 && repeats < 400, "missed words appear more often than the base deck rate without dominating draws");
int ReviewCount(int intensity)
{
    var pool = new VocabularyDeck(sample, 29, wrongWordWeight: intensity);
    foreach (var word in sample.Take(5)) pool.RecordMistake(word.word);
    var wrong = sample.Take(5).Select(w => w.word).ToHashSet();
    int hits = 0;
    for (int lessonIdx = 0; lessonIdx < 500; lessonIdx++)
    {
        pool.StartLesson();
        for (int step = 0; step < 10; step++)
            if (wrong.Contains(pool.Next().word)) hits++;
    }
    return hits;
}
int r1 = ReviewCount(1), r2 = ReviewCount(2), r3 = ReviewCount(3), r10 = ReviewCount(10);
Check(r1 < 1000, "review intensity one preserves ordinary rotation");
Check(r2 > r1 && r3 > r2 && r10 > r3, "higher review intensity monotonically increases missed-word frequency");
Check(r10 > r2 + 500 && r10 < 2600, "high review intensity boosts review without hijacking nearly all draws");
// Regression: 3 missed words on full dictionary must not ping-pong within a lesson or dominate next lessons.
foreach (int intensity in new[] { 3, 5, 10 })
{
    var threeMistakeDeck = new VocabularyDeck(vocab, 101 + intensity, wrongWordWeight: intensity);
    var initialThree = Enumerable.Range(0, 3).Select(_ => threeMistakeDeck.Next().word).ToArray();
    foreach (var w in initialThree) threeMistakeDeck.RecordMistake(w);
    var sameLessonDraws = Enumerable.Range(0, 20).Select(_ => threeMistakeDeck.Next().word).ToArray();
    Check(sameLessonDraws.Distinct().Count() == 20 && !sameLessonDraws.Any(w => initialThree.Contains(w)),
        "changing words within the same lesson must not cycle back through the same 3 mistakes");
    threeMistakeDeck.StartLesson();
    var nextLessonDraws = Enumerable.Range(0, 20).Select(_ => threeMistakeDeck.Next().word).ToArray();
    Check(nextLessonDraws.Distinct().Count() == 20, "next lesson word changes never repeat or ping-pong");
}
// Cross-lesson default review rate with 3 mistakes on the full dictionary stays gentle and never cycles back immediately.
var fullReviewDeck = new VocabularyDeck(vocab, 131, wrongWordWeight: 3);
var threeErrors = vocab.Take(3).Select(w => w.word).ToHashSet();
foreach (var w in threeErrors) fullReviewDeck.RecordMistake(w);
int fullReviewHits = 0;
for (int lessonIdx = 0; lessonIdx < 100; lessonIdx++)
{
    fullReviewDeck.StartLesson();
    var seenLesson = new System.Collections.Generic.HashSet<string>();
    for (int step = 0; step < 10; step++)
    {
        string w = fullReviewDeck.Next().word;
        Check(seenLesson.Add(w), "full dictionary lesson never repeats any word");
        if (threeErrors.Contains(w)) fullReviewHits++;
    }
}
Check(fullReviewHits > 15 && fullReviewHits < 180, "default review rate with 3 mistakes is gentle across 1000 draws");
// Cross-lesson minimum gap: even if StartLesson is called every draw, a mistake cannot bounce back within 3 draws.
var gapDeck = new VocabularyDeck(vocab, 149, wrongWordWeight: 10);
var gapErrors = vocab.Take(3).Select(w => w.word).ToArray();
foreach (var w in gapErrors) gapDeck.RecordMistake(w);
var lastSeenStep = new System.Collections.Generic.Dictionary<string, int>();
for (int step = 0; step < 200; step++)
{
    gapDeck.StartLesson();
    string w = gapDeck.Next().word;
    if (lastSeenStep.TryGetValue(w, out int prevStep))
        Check(step - prevStep >= 4, "cross-lesson review enforces a minimum gap before repeating a mistake");
    lastSeenStep[w] = step;
}
// Mastery reduces mistake weight and removes mastered words from the review pool.
var masteryDeck = new VocabularyDeck(vocab, 163, wrongWordWeight: 10);
string mastered = vocab[0].word;
masteryDeck.RecordMistake(mastered);
masteryDeck.RecordMistake(mastered);
masteryDeck.RecordMastery(mastered);
masteryDeck.RecordMastery("nonexistent-word");
int partialMasteryHits = 0;
for (int lessonIdx = 0; lessonIdx < 60; lessonIdx++)
{
    masteryDeck.StartLesson();
    for (int step = 0; step < 10; step++)
        if (masteryDeck.Next().word == mastered) partialMasteryHits++;
}
Check(partialMasteryHits > 5, "partially mastered mistake still receives review");
masteryDeck.RecordMastery(mastered);
int clearedMasteryHits = 0;
for (int lessonIdx = 0; lessonIdx < 100; lessonIdx++)
{
    masteryDeck.StartLesson();
    for (int step = 0; step < 10; step++)
        if (masteryDeck.Next().word == mastered) clearedMasteryHits++;
}
Check(clearedMasteryHits <= 2, "fully mastered mistake is removed from boosted review");
// Changing wrongWordWeight mid-lesson keeps the current lesson deduplication intact.
var liveWeightDeck = new VocabularyDeck(vocab, 179, wrongWordWeight: 3);
var earlyWords = Enumerable.Range(0, 5).Select(_ => liveWeightDeck.Next().word).ToArray();
foreach (var w in earlyWords) liveWeightDeck.RecordMistake(w);
liveWeightDeck.SetWrongWordWeight(10);
var afterWeightChange = Enumerable.Range(0, 15).Select(_ => liveWeightDeck.Next().word).ToArray();
Check(afterWeightChange.Distinct().Count() == 15 && !afterWeightChange.Any(w => earlyWords.Contains(w)),
    "updating review weight mid-lesson preserves current lesson deduplication");
// Smallest legal 4-word deck exhausts and wraps cleanly without hanging or repeating immediately.
var tinyDeck = new VocabularyDeck(sample.Take(4).ToArray(), 191, wrongWordWeight: 10);
tinyDeck.RecordMistake(sample[0].word);
string tinyLast = null;
for (int step = 0; step < 50; step++)
{
    string w = tinyDeck.Next().word;
    Check(w != tinyLast, "tiny deck never repeats immediately even when lesson wraps");
    tinyLast = w;
}
var lesson = new LessonVocabulary();
var lessonRandom = new Random(61);
Check(lesson.Pick(lessonRandom) == null, "unwritten lesson has no questions");
Check(lesson.Record(vocab[0]) && !lesson.Record(vocab[0]) && lesson.Count == 1, "repeated writing does not weight a lesson word twice");
Check(lesson.Pick(lessonRandom) == vocab[0], "first taught word is the only eligible question");
lesson.Record(vocab[1]); lesson.Record(vocab[2]);
var lessonCounts = new int[3];
for (int i = 0; i < 3000; i++)
{
    var picked = lesson.Pick(lessonRandom);
    int index = Array.IndexOf(vocab, picked);
    Check(index >= 0 && index < 3, "questions only come from completed lesson words");
    lessonCounts[index]++;
}
Check(lessonCounts.All(n => n > 850 && n < 1150), "lesson selection includes older words with balanced probability");
lesson.Clear(); Check(lesson.Count == 0 && lesson.Pick(lessonRandom) == null, "new lesson excludes previous class words");
Check(defaults.wordCooldownSeconds == 25, "word replacement cooldown defaults to twenty-five seconds");
Invalid(new LessonSettings { wordCooldownSeconds = double.NaN });
Invalid(new LessonSettings { wordCooldownSeconds = 0 });
Invalid(new LessonSettings { contentMode = "unknown" });
var edited = defaults.Copy(); edited.contentMode = "Poetry"; edited.Validate();
Check(!defaults.IsPoetry && edited.IsPoetry, "editing a draft does not change live settings");
var poetry = JsonSerializer.Deserialize<Vocabulary[]>(File.ReadAllText(args[1]), new JsonSerializerOptions { IncludeFields = true });
var poetryDeck = new VocabularyDeck(poetry, 42);
var poemSeen = new System.Collections.Generic.HashSet<string>();
foreach (var unused in poetry)
{
    var pair = poetryDeck.Next();
    Check(poemSeen.Add(pair.word), "poems do not repeat within a cycle");
    Check(poetry.Where(p => p.word == pair.word).Select(p => p.meaning).Distinct().Count() == 1, "poetry prompt has one continuation");
    var options = poetryDeck.Options(pair, out int correct);
    Check(options.Length == 3 && options.Distinct().Count() == 3 && options[correct] == pair.meaning, "three poetry choices with exactly one correct answer");
    Check(options.All(o => o.Length == pair.meaning.Length), "poetry distractors have matching lengths");
    var poetryRound = Round(); poetryRound.Options = options; poetryRound.CorrectIndex = correct;
    Check(!poetryRound.Submit(20, 1, 3, 101), "a hidden fourth poetry option cannot be submitted");
    Check(poetryRound.Submit(20, 1, correct, 101) && poetryRound.Result(104) == null && poetryRound.Result(105) == true, "poetry shares delayed judgment");
}
Check(poetry.Any(p => p.word == "床前明月光" && p.meaning == "疑是地上霜"), "familiar Tang poem survives normalization");
Check(poetry.Any(p => p.author == "苏轼"), "Song poetry is available");
lesson.Record(poetry[0]); lesson.Record(poetry[1]);
Check(Enumerable.Range(0, 100).All(_ => lesson.Pick(lessonRandom).level == "Poetry"), "fresh poetry lesson excludes earlier English words");
Console.WriteLine($"PASS: {checks} assertions; {deck.Count} English entries; {poetry.Length} poetry pairs.");
