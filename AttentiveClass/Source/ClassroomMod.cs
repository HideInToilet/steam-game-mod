using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using HarmonyLib;
using Mirror;
using UnityEngine;
using WorstClassEver.ModAPI;

namespace AttentiveClass
{
    public sealed class Entry : IMod
    {
        public void OnLoad(ModContext context)
        {
            if (ClassroomMod.Instance != null) return;
            string vocabularyPath = Path.Combine(context.ModDirectory, "vocabulary.json");
            var words = Newtonsoft.Json.JsonConvert.DeserializeObject<Vocabulary[]>(File.ReadAllText(vocabularyPath));
            ClassNetwork.InitializeSerializers();
            new Harmony("attentiveclass.listen").PatchAll(typeof(Entry).Assembly);
            var obj = new GameObject("AttentiveClass");
            UnityEngine.Object.DontDestroyOnLoad(obj);
            obj.AddComponent<ClassroomMod>().Initialize(context, words, vocabularyPath);
            ClassNetwork.RegisterClient();
            ClassNetwork.RegisterServer();
            context.Log("认真听讲！" + ProtocolVersion.Current + " 已加载；词库 " + words.Length + " 条。");
        }
    }

    public sealed class ClassroomMod : MonoBehaviour
    {
        public static ClassroomMod Instance;
        public Vocabulary CurrentWord { get; private set; }
        public readonly Dictionary<int, QuizView> VisibleQuizzes = new Dictionary<int, QuizView>();
        public readonly Dictionary<ulong, double> Cooldowns = new Dictionary<ulong, double>();
        private readonly WritingQualification writing = new WritingQualification();
        private readonly LessonVocabulary lessonWords = new LessonVocabulary();
        private int learnedCount;
        private readonly HashSet<ulong> readyTeachers = new HashSet<ulong>();
        private readonly Dictionary<int, QuizRound> rounds = new Dictionary<int, QuizRound>();
        private readonly List<ulong> pendingPunishments = new List<ulong>();
        private readonly Dictionary<int, double> snapshotTimes = new Dictionary<int, double>();
        private VocabularyDeck deck;
        private Vocabulary[] englishWords, poetryWords;
        private ModContext context;
        private bool wasClassing, wasConnected;
        private int lessonFloor, serial;
        private double nextSnapshot, nextWordAllowed;
        public KeyCode AskKey = KeyCode.G, NextWordKey = KeyCode.R, ReviewKey = KeyCode.H;
        public LessonSettings Settings { get; private set; }
        private LessonSettings localSettings;
        public bool HostCompatible { get; private set; }
        private bool hostAdvertised;
        private string dictionaryHash;
        private readonly Dictionary<NetworkConnectionToClient, bool> peers = new Dictionary<NetworkConnectionToClient, bool>();
        private readonly Dictionary<NetworkConnectionToClient, double> helloTimes = new Dictionary<NetworkConnectionToClient, double>();
        private readonly System.Random random = new System.Random();
        private readonly MistakeBook mistakes = new MistakeBook();
        private int wordRevision;
        private MistakeEntry[] reviewEntries = Array.Empty<MistakeEntry>();
        private bool showReview;
        private int reviewPage;
        public string CompatibilityNotice { get; private set; }
        public string Toast { get; private set; }
        public float ToastUntil { get; private set; }
        public int SelectedChoice { get; private set; } = -1;
        public int SubmittedQuiz { get; private set; } = -1;
        public NativeQuizUi QuizUi { get; private set; }
        public NativeLessonSettingsUi SettingsUi { get; private set; }
        private NativeClassroomHud hud;

        public static Unit Local => MonoSingletonT<UnitManager>.IsSingletonActive() ? MonoSingletonT<UnitManager>.Instance.localPlayer : null;
        public static bool InLesson => MonoSingletonT<ClassroomManager>.IsSingletonActive() && MonoSingletonT<ClassroomManager>.Instance.curState == EClassroomState.Classing;
        public static double Now => NetworkTime.time;
        public static IEnumerable<Unit> Units => MonoSingletonT<UnitManager>.IsSingletonActive() && MonoSingletonT<UnitManager>.Instance.unitsDict != null
            ? MonoSingletonT<UnitManager>.Instance.unitsDict.Values : Enumerable.Empty<Unit>();
        public static Unit Find(ulong uid) => MonoSingletonT<UnitManager>.IsSingletonActive() ? MonoSingletonT<UnitManager>.Instance.GetUnitByUID(uid) : null;

        public void Initialize(ModContext ctx, Vocabulary[] words, string vocabularyPath)
        {
            Instance = this; context = ctx;
            englishWords = words;
            string poetryPath = Path.Combine(ctx.ModDirectory, "poetry.json");
            poetryWords = Newtonsoft.Json.JsonConvert.DeserializeObject<Vocabulary[]>(File.ReadAllText(poetryPath));
            var path = Path.Combine(ctx.ConfigDirectory, "settings.json");
            Settings = File.Exists(path) ? Newtonsoft.Json.JsonConvert.DeserializeObject<LessonSettings>(File.ReadAllText(path)) : new LessonSettings();
            if (Settings == null) throw new InvalidDataException("settings.json 不能为空。");
            if (File.Exists(path) && Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path))["writingSeconds"] == null && Settings.reviewKey == "F8")
                Settings.reviewKey = "H";
            Settings.Validate();
            localSettings = Settings;
            if (!Enum.TryParse(Settings.askKey, true, out AskKey) || AskKey == KeyCode.None ||
                !Enum.TryParse(Settings.nextWordKey, true, out NextWordKey) || NextWordKey == KeyCode.None ||
                !Enum.TryParse(Settings.reviewKey, true, out ReviewKey) || ReviewKey == KeyCode.None ||
                AskKey == NextWordKey || AskKey == ReviewKey || NextWordKey == ReviewKey)
                throw new InvalidDataException("按键必须是三个不同的有效 Unity KeyCode 名称。");
            File.WriteAllText(path, Newtonsoft.Json.JsonConvert.SerializeObject(Settings, Newtonsoft.Json.Formatting.Indented));
            deck = CreateDeck(Settings);
            using (var sha = SHA256.Create()) dictionaryHash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(vocabularyPath).Concat(File.ReadAllBytes(poetryPath)).ToArray())).Replace("-", "");
            QuizUi = new NativeQuizUi(this);
            SettingsUi = new NativeLessonSettingsUi(this);
            hud = new NativeClassroomHud(this);
        }

        public void Log(string message) => context.Log(message);
        public bool CanEditSettings => NetworkServer.active || !NetworkClient.isConnected;
        private VocabularyDeck CreateDeck(LessonSettings settings) => new VocabularyDeck(settings.IsPoetry ? poetryWords : englishWords,
            difficulty: settings.IsPoetry ? "Mixed" : settings.difficulty, wrongWordWeight: settings.wrongWordWeight);

        public bool SaveSettings(LessonSettings proposed)
        {
            if (!CanEditSettings) { Notify("课堂设置由房主调整"); return false; }
            if (rounds.Count > 0 || VisibleQuizzes.Count > 0 || pendingPunishments.Count > 0)
            { Notify("请等本次提问和处罚结束后再修改设置"); return false; }
            try
            {
                var next = proposed.Copy(); next.Validate();
                bool contentChanged = next.contentMode != Settings.contentMode || next.difficulty != Settings.difficulty;
                bool rebuildDeck = contentChanged || next.wrongWordWeight != Settings.wrongWordWeight;
                var nextDeck = rebuildDeck ? CreateDeck(next) : deck;
                if (rebuildDeck && !contentChanged)
                    foreach (var mistake in mistakes.Snapshot()) for (int i = 0; i < mistake.count; i++) nextDeck.RecordMistake(mistake.word);
                string path = Path.Combine(context.ConfigDirectory, "settings.json");
                File.WriteAllText(path + ".tmp", Newtonsoft.Json.JsonConvert.SerializeObject(next, Newtonsoft.Json.Formatting.Indented));
                if (File.Exists(path)) File.Replace(path + ".tmp", path, null); else File.Move(path + ".tmp", path);
                Settings = localSettings = next; deck = nextDeck;
                if (contentChanged)
                {
                    if (NetworkServer.active) ClassNetwork.Broadcast(new LessonEvent { kind = "contentReset" });
                    else ResetContent();
                }
                if (NetworkServer.active)
                {
                    ClassNetwork.Broadcast(new LessonEvent { kind = "settings", settings = next, text = "房主已更新课堂设置" });
                    if (contentChanged && InLesson) ChangeWord(false);
                }
                else Notify("课堂设置已保存");
                return true;
            }
            catch (Exception ex) { Notify("设置未保存：" + ex.Message); Log(ex.ToString()); return false; }
        }
        public bool Asking(ulong uid) => InLesson && VisibleQuizzes.Values.Any(q => q.teacher == uid);
        public bool ServerAsking(ulong uid) => rounds.Values.Any(q => q.Teacher == uid);
        public void Notify(string text, float seconds = 3f)
        {
            Toast = text; ToastUntil = Time.unscaledTime + seconds;
            if (MonoSingletonT<GameNotifyManager>.IsSingletonActive())
                MonoSingletonT<GameNotifyManager>.Instance.ShowCommonNotify(text, null, seconds);
        }
        private void ClearToast()
        {
            if (Toast != null && Time.unscaledTime < ToastUntil && MonoSingletonT<GameNotifyManager>.IsSingletonActive())
                MonoSingletonT<GameNotifyManager>.Instance.ShowCommonNotify("", null, 0);
            Toast = null;
        }

        public bool IsPeerCompatible(NetworkConnectionToClient connection) => connection == NetworkServer.localConnection || (connection != null && peers.TryGetValue(connection, out bool ok) && ok);

        public void InspectHostManifest(string json)
        {
            try
            {
                var manifest = Newtonsoft.Json.Linq.JArray.Parse(json);
                var mod = manifest.FirstOrDefault(x => (string)x["id"] == "attentiveclass.listen");
                string version = (string)mod?["version"];
                hostAdvertised = version == ProtocolVersion.Current;
                if (!hostAdvertised)
                {
                    HostCompatible = false;
                    CompatibilityNotice = mod == null ? "房主未启用认真听讲！请使用相同模组再联机。" : "认真听讲版本不一致：房主 " + version + "，本机 " + ProtocolVersion.Current;
                }
                else { if (!HostCompatible) CompatibilityNotice = "正在核对认真听讲版本与词库…"; nextSnapshot = 0; }
            }
            catch (Exception ex) { Log("无法读取房主模组清单：" + ex.Message); }
        }

        public void AcceptHello(NetworkConnectionToClient connection, ClassHello hello)
        {
            if (!NetworkServer.active || connection == null || !connection.isAuthenticated) return;
            if (helloTimes.TryGetValue(connection, out double last) && Now - last < 1) return;
            helloTimes[connection] = Now;
            bool ok = ProtocolVersion.Matches(hello.version, hello.dictionaryHash, dictionaryHash);
            peers[connection] = ok;
            ClassNetwork.Reply(connection, new LessonEvent { kind = "hello", version = ProtocolVersion.Current, dictionaryHash = dictionaryHash,
                settings = Settings, passed = ok,
                text = ok ? null : "认真听讲版本或词库不一致：房主 " + ProtocolVersion.Current + "，客户端 " + hello.version + "。请双方安装相同压缩包并重启。" });
        }

        private bool AllPlayersCompatible()
        {
            if (!NetworkServer.active) return HostCompatible;
            if (!MonoSingletonT<RoomManager>.IsSingletonActive() || MonoSingletonT<RoomManager>.Instance.CurrentRoom == null || !MonoSingletonT<UnitManager>.IsSingletonActive()) return false;
            return MonoSingletonT<UnitManager>.Instance.playerList.Where(p => p != null && p.isPlayer && p.isActived && !p.isLocalPlayer)
                .All(p => IsPeerCompatible(MonoSingletonT<RoomManager>.Instance.GetConnectByPlayerUID(p.UID)));
        }

        public void RecordWriting(ulong teacher, ulong board, uint session, float progress)
        {
            if (!NetworkServer.active || !InLesson || CurrentWord == null || ServerAsking(teacher)) return;
            if (writing.Observe(teacher, board, session, progress))
            {
                lessonWords.Record(CurrentWord);
                ClassNetwork.Broadcast(new LessonEvent { kind = "writingReady", teacher = teacher, learnedCount = lessonWords.Count });
            }
        }

        private static void ClearBlackboards()
        {
            foreach (var board in Units.Select(u => u.GetComponent<BlackBoardComponent>()).Where(b => b != null).ToArray())
            {
                if (board.isUsing) AccessTools.Method(typeof(BlackBoardComponent), "SetUsing").Invoke(board, new object[] { false });
                AccessTools.Method(typeof(BlackBoardComponent), "ClearWriting").Invoke(board, null);
                if (NetworkServer.active)
                {
                    var state = (BlackboardWritingState_S2C)AccessTools.Method(typeof(BlackBoardComponent), "CreateWritingState").Invoke(board, null);
                    MonoSingletonT<RoomManager>.Instance.BroadcastToAllExceptHost(state);
                }
            }
        }

        private void Update()
        {
            SettingsUi?.Tick();
            bool connected = NetworkClient.isConnected || NetworkServer.active;
            bool classing = connected && InLesson;
            int floor = classing ? MonoSingletonT<ClassroomManager>.Instance.currentFloor : 0;
            // Clients follow explicit host reset messages: native scene/state messages can arrive in a different order.
            if ((!connected && wasConnected) || (NetworkServer.active && ((!classing && wasClassing) || (classing && wasClassing && lessonFloor != floor))))
            {
                if (NetworkServer.active && wasClassing)
                    ClassNetwork.Broadcast(new LessonEvent { kind = "review", mistakes = mistakes.Snapshot() });
                ResetLesson();
                if (NetworkServer.active) ClassNetwork.Broadcast(new LessonEvent { kind = "reset" });
            }
            if (!connected && wasConnected)
            {
                peers.Clear(); helloTimes.Clear(); hostAdvertised = HostCompatible = false; CompatibilityNotice = null;
                Settings = localSettings;
                deck = CreateDeck(Settings);
                mistakes.Clear(); deck.ResetReview(); reviewEntries = Array.Empty<MistakeEntry>(); showReview = false;
            }
            if (classing && (!wasClassing || lessonFloor != floor) && NetworkServer.active)
            {
                mistakes.Clear(); showReview = false;
                ChangeWord(false);
            }
            if (classing && (!wasClassing || lessonFloor != floor) && !NetworkServer.active) nextSnapshot = 0;
            if (connected && !NetworkServer.active && hostAdvertised && Local != null && Now >= nextSnapshot)
            {
                if (!HostCompatible) NetworkClient.Send(new ClassHello { version = ProtocolVersion.Current, dictionaryHash = dictionaryHash });
                else ClassNetwork.Send(new ClassRequest { action = 0 });
                nextSnapshot = Now + (classing && CurrentWord == null ? 1 : 10);
            }
            if (connected && NetworkServer.active)
            {
                foreach (var peer in peers.Keys.Where(p => !NetworkServer.connections.Values.Contains(p)).ToArray()) { peers.Remove(peer); helloTimes.Remove(peer); }
                CompatibilityNotice = AllPlayersCompatible() ? null : "等待其他玩家启用认真听讲！" + ProtocolVersion.Current + " 并完成版本核对";
            }
            wasConnected = connected; wasClassing = classing; lessonFloor = floor;
            if (connected && Application.isFocused)
            {
                if (SettingsUi?.IsOpen != true && Input.GetKeyDown(ReviewKey)) { showReview = !showReview; reviewPage = 0; }
                if (showReview && Input.GetKeyDown(KeyCode.PageDown)) reviewPage = Math.Min(reviewPage + 1, Math.Max(0, (reviewEntries.Length - 1) / 4));
                if (showReview && Input.GetKeyDown(KeyCode.PageUp)) reviewPage = Math.Max(0, reviewPage - 1);
            }
            if (!classing) return;

            if (NetworkServer.active)
            {
                foreach (var round in rounds.Values.ToArray())
                {
                    var teacher = Find(round.Teacher); var student = Find(round.Student);
                    if (QuizEligibility.Cancel(teacher != null && teacher.isActived && teacher.IsTeacher && !teacher.IsDead,
                        student != null && student.isActived && student.IsStudent && !student.IsDead)) CancelRound(round);
                    else if (round.Result(Now) is bool passed) Resolve(round, passed);
                }
                foreach (ulong uid in pendingPunishments.ToArray())
                {
                    var student = Find(uid);
                    if (student == null || !student.isActived || student.IsDead || !student.IsStudent || IsPunished(student)) pendingPunishments.Remove(uid);
                    else if (TryPunish(student)) pendingPunishments.Remove(uid);
                }
            }
            QuizUi.Tick();
            var local = Local;
            if (local == null || !Application.isFocused) return;
            var myQuiz = VisibleQuizzes.Values.FirstOrDefault(q => q.student == local.UID);
            if (myQuiz != null && Now < myQuiz.deadline)
            {
                for (int i = 0; i < myQuiz.options.Length; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i)) Submit(myQuiz, i);
            }
            if (local.IsTeacher && MonoSingletonT<InputManager>.IsSingletonActive() && MonoSingletonT<InputManager>.Instance.CanReadGameplayInput)
            {
                if (Input.GetKeyDown(AskKey))
                {
                    var target = AimStudent();
                    if (target != null) ClassNetwork.Send(new ClassRequest { action = 1, target = target.UID, quiz = wordRevision });
                    else Notify("请瞄准一名学生后点名");
                }
                if (Input.GetKeyDown(NextWordKey))
                {
                    var target = local.GetComponent<TargetComponent>()?.curSelectTarget;
                    if (target?.GetComponent<BlackBoardComponent>() != null) ClassNetwork.Send(new ClassRequest { action = 3, target = target.UID, quiz = wordRevision });
                    else Notify("请靠近并面向黑板更换内容");
                }
            }
        }

        public void Submit(QuizView quiz, int choice)
        {
            if (SubmittedQuiz == quiz.id || Now >= quiz.deadline || choice < 0 || choice >= quiz.options.Length) return;
            SelectedChoice = choice; SubmittedQuiz = quiz.id;
            ClassNetwork.Send(new ClassRequest { action = 2, quiz = quiz.id, choice = choice });
        }

        public void HandleRequest(NetworkConnectionToClient connection, ClassRequest request)
        {
            if (!NetworkServer.active) return;
            ulong uid = connection == null || connection == NetworkServer.localConnection ? Local?.UID ?? 0
                : MonoSingletonT<RoomManager>.Instance.GetPlayerUIDByConnection(connection);
            Unit sender = Find(uid);
            if (sender == null || !sender.isPlayer) return;
            if (!IsPeerCompatible(connection))
            {
                // ClassRequest also exists in older releases, so a compatible notice is safe here.
                ClassNetwork.Reply(connection, new LessonEvent { kind = "notice", text = "请更新认真听讲到 " + ProtocolVersion.Current + "，并完成版本与词库核对。" });
                return;
            }
            if (request.action == 0)
            {
                int key = connection?.connectionId ?? -1;
                if (snapshotTimes.TryGetValue(key, out double previous) && Now - previous < 1) return;
                snapshotTimes[key] = Now;
                ClassNetwork.Reply(connection, new LessonEvent { kind = "snapshot", vocabulary = CurrentWord,
                    wordRevision = wordRevision, settings = Settings, mistakes = mistakes.Snapshot(),
                    nextWordAt = nextWordAllowed, learnedCount = lessonWords.Count,
                    quizzes = rounds.Values.Select(QuizView.From).ToArray(),
                    readyTeachers = writing.ReadyTeachers.ToArray(),
                    cooldowns = Cooldowns.Select(kv => new CooldownView { teacher = kv.Key, until = kv.Value }).ToArray() });
                return;
            }
            if (!InLesson) return;
            if (request.action == 2)
            {
                if (rounds.TryGetValue(request.quiz, out var quiz)) quiz.Submit(uid, request.quiz, request.choice, Now);
                return;
            }
            if (!sender.IsTeacher || sender.IsDead || sender.IsStun || !sender.isActived || sender.BodyActionsBlocked) return;
            void Reject(string text) => ClassNetwork.Reply(connection, new LessonEvent { kind = "notice", text = text });
            if (!AllPlayersCompatible()) { Reject("请等待所有玩家安装相同版本并完成核对"); return; }
            if (request.action == 1)
            {
                if (!QuizEligibility.CanStart(rounds.Count, request.quiz, wordRevision)) { Reject(rounds.Count > 0 ? "已有老师正在提问，请等本题结束" : "词汇已更新，请重新完成板书"); return; }
                if (CurrentWord == null) { Reject("请等待本节课开始"); return; }
                if (Cooldowns.TryGetValue(uid, out var until) && Now < until) { Reject("点名技能冷却中"); return; }
                if (!writing.CanAsk(uid)) { Reject("请先完整写完一轮板书，再点名提问"); return; }
                var target = Find(request.target);
                if (target == null || !target.IsStudent || target.IsDead || !target.isActived || target.transform == null || IsPunished(target)) return;
                if (rounds.Values.Any(q => q.Student == target.UID) || pendingPunishments.Contains(target.UID)) { Reject("该同学正在回答或等待处罚"); return; }
                if (Vector3.Distance(sender.Position, target.Position) > 25f || !HasSight(sender, target)) { Reject("目标太远或被遮挡"); return; }
                // A school with no punishment pillar cannot implement this lesson rule.
                if (!Units.Any(u => u.isActived && u.GetComponent<PunishPillarComponent>() != null && SameFloor(target, u))) { Reject("当前教室没有可用的惩罚柱设施"); return; }
                var questionWord = lessonWords.Pick(random);
                if (questionWord == null) { Reject("本节课还没有完整写过的内容"); return; }
                var options = deck.Options(questionWord, out int correct);
                var round = new QuizRound { Id = ++serial, Teacher = uid, Student = target.UID, IsNpc = !target.isPlayer,
                    NpcCorrect = random.NextDouble() < Settings.npcCorrectRate, StartedAt = Now,
                    Deadline = Now + Settings.answerSeconds, CooldownUntil = Now + Settings.cooldownSeconds,
                    Word = questionWord.word, Meaning = questionWord.meaning, Reverse = false,
                    Prompt = questionWord.word, Options = options, CorrectIndex = correct };
                rounds.Add(round.Id, round);
                writing.Consume(uid);
                Cooldowns[uid] = round.CooldownUntil;
                ClassNetwork.Broadcast(new LessonEvent { kind = "quiz", quiz = QuizView.From(round), wordRevision = wordRevision });
                Log("点名开始 #" + round.Id + "; deadline=" + round.Deadline.ToString("F3"));
            }
            else if (request.action == 3)
            {
                if (rounds.Count > 0) { Reject("提问期间不能更换板书内容"); return; }
                if (request.quiz != wordRevision) { Reject("词汇已更新，请稍后再换词"); return; }
                if (Now < nextWordAllowed) { Reject("换词冷却 " + Math.Ceiling(nextWordAllowed - Now) + " 秒"); return; }
                var board = Find(request.target);
                if (board?.GetComponent<BlackBoardComponent>() == null || !board.isActived || Vector3.Distance(sender.Position, board.Position) > 6f || !SameFloor(sender, board)) return;
                ChangeWord(true);
            }
        }

        private void ChangeWord(bool notify)
        {
            writing.ChangeWord();
            wordRevision++;
            CurrentWord = deck.Next();
            nextWordAllowed = Now + Settings.wordCooldownSeconds;
            ClassNetwork.Broadcast(new LessonEvent { kind = "word", vocabulary = CurrentWord, wordRevision = wordRevision,
                nextWordAt = nextWordAllowed, learnedCount = lessonWords.Count,
                mistakes = mistakes.Snapshot(), text = notify ? (Settings.IsPoetry ? "老师已更换诗句！" : "老师已更换单词！") : null });
        }

        private void CancelRound(QuizRound quiz)
        {
            rounds.Remove(quiz.Id);
            ClassNetwork.Broadcast(new LessonEvent { kind = "result", quiz = QuizView.From(quiz), cancelled = true, text = "参与提问的老师或学生已离开，本题取消" });
        }

        private void Resolve(QuizRound quiz, bool passed)
        {
            rounds.Remove(quiz.Id);
            var student = Find(quiz.Student);
            bool cancelled = student == null || !student.isActived || !student.IsStudent || student.IsDead;
            if (!cancelled && !passed && !quiz.IsNpc) { mistakes.Record(quiz.Word, quiz.Meaning); deck.RecordMistake(quiz.Word); }
            ClassNetwork.Broadcast(new LessonEvent { kind = "result", quiz = QuizView.From(quiz), passed = passed,
                cancelled = cancelled, mistakes = mistakes.Snapshot(), answer = quiz.Word + " — " + quiz.Meaning,
                text = cancelled ? "本次提问已结束" : passed ? "回答正确！" : "回答错误！" });
            if (!cancelled && !passed && !IsPunished(student))
            {
                if (!TryPunish(student)) pendingPunishments.Add(student.UID);
            }
            Log("点名结算 #" + quiz.Id + "; elapsed=" + (Now - quiz.StartedAt).ToString("F3"));
        }

        private bool TryPunish(Unit student)
        {
            var pillar = Units.Where(u => u.isActived && u.transform != null && SameFloor(student, u))
                .Where(u => u.GetComponent<PunishPillarComponent>() is PunishPillarComponent p && p.bindStudent == null && p.BoundStudentUID == 0)
                .OrderBy(u => (u.Position - student.Position).sqrMagnitude).FirstOrDefault();
            if (pillar == null) return false;
            ClassNetwork.Broadcast(new LessonEvent { kind = "punish", student = student.UID, pillar = pillar.UID,
                bindingVersion = pillar.GetComponent<PunishPillarComponent>().BindingVersion + 1 });
            return true;
        }

        private void ApplyPunishment(LessonEvent evt)
        {
            var student = Find(evt.student); var pillar = Find(evt.pillar);
            var component = pillar?.GetComponent<PunishPillarComponent>();
            if (student == null || component == null || component.BindingVersion >= evt.bindingVersion) return;
            // Release only the carrier of this student; the questioning teacher may be holding someone else.
            var catcher = student.GetComponent<BeCatchedComponent>()?.catcher;
            if (catcher?.IsTeacher == true && catcher.CurrentCatchUnit == student)
            {
                catcher.GetComponent<CatchComponent>()?.ReleaseUnit(clearMount: false, sendMsg: false);
                if (catcher.CurState() == (int)EUnitFsmStateType.TeacherCatch)
                    catcher.GetComponent<FsmComponent>().ForceRestoreState((int)EUnitFsmStateType.PlayerIdle);
            }
            var stun = student.GetComponent<StudentStunComponent>();
            if (stun != null && stun.isStuned) stun.InterruptStun();
            // The native rescue prompt checks the target FSM on the rescuer's own client.
            student.releaseFromPillar = false;
            if (student.CurState() != (int)EUnitFsmStateType.StudentPunished)
                student.GetComponent<FsmComponent>().ForceRestoreState((int)EUnitFsmStateType.StudentPunished);
            student.GetComponent<BeCatchedComponent>()?.OnGetCatched(pillar, EUnitPartType.Part1, true);
            var mount = pillar.GetPartRoot(EUnitPartType.Part1);
            if (mount != null) student.GetComponent<SyncTransformComponet>()?.ApplyTransformImmediately(mount.position, mount.eulerAngles);
            component.OnResponseBindStudent(student, evt.bindingVersion);
            MonoSingletonT<ClassroomManager>.Instance.OnStudentGetCatched(student);
        }

        public void Apply(LessonEvent evt)
        {
            if (evt == null) return;
            switch (evt.kind)
            {
                case "hello":
                    HostCompatible = evt.passed && ProtocolVersion.Matches(evt.version, evt.dictionaryHash, dictionaryHash);
                    CompatibilityNotice = HostCompatible ? null : evt.text;
                    if (HostCompatible) { Settings = evt.settings; nextSnapshot = 0; ClassNetwork.Send(new ClassRequest { action = 0 }); }
                    break;
                case "reset": ResetLesson(); break;
                case "contentReset": ResetContent(); break;
                case "settings":
                    Settings = evt.settings ?? Settings;
                    if (!string.IsNullOrEmpty(evt.text)) Notify(evt.text);
                    break;
                case "word":
                    wordRevision = evt.wordRevision; showReview = false;
                    nextWordAllowed = evt.nextWordAt; learnedCount = evt.learnedCount;
                    reviewEntries = evt.mistakes ?? Array.Empty<MistakeEntry>();
                    CurrentWord = evt.vocabulary; readyTeachers.Clear(); BoardVisual.Invalidate();
                    ClearBlackboards();
                    if (!string.IsNullOrEmpty(evt.text)) Notify(evt.text);
                    break;
                case "snapshot":
                    wordRevision = evt.wordRevision;
                    nextWordAllowed = evt.nextWordAt; learnedCount = evt.learnedCount;
                    Settings = evt.settings ?? Settings;
                    reviewEntries = evt.mistakes ?? Array.Empty<MistakeEntry>();
                    bool changed = CurrentWord?.word != evt.vocabulary?.word;
                    CurrentWord = evt.vocabulary;
                    if (changed) BoardVisual.Invalidate();
                    VisibleQuizzes.Clear(); Cooldowns.Clear(); readyTeachers.Clear();
                    foreach (var q in evt.quizzes ?? Array.Empty<QuizView>()) VisibleQuizzes[q.id] = q;
                    foreach (var c in evt.cooldowns ?? Array.Empty<CooldownView>()) Cooldowns[c.teacher] = c.until;
                    foreach (var teacher in evt.readyTeachers ?? Array.Empty<ulong>()) readyTeachers.Add(teacher);
                    if (VisibleQuizzes.Count > 0) ClearBlackboards();
                    break;
                case "writingReady":
                    learnedCount = evt.learnedCount;
                    readyTeachers.Add(evt.teacher);
                    if (evt.teacher == Local?.UID) Notify("板书完成，可以点名提问！");
                    break;
                case "quiz":
                    SettingsUi?.Close();
                    wordRevision = evt.wordRevision;
                    ClearToast(); showReview = false;
                    VisibleQuizzes[evt.quiz.id] = evt.quiz; Cooldowns[evt.quiz.teacher] = evt.quiz.cooldownUntil;
                    readyTeachers.Remove(evt.quiz.teacher);
                    ClearBlackboards();
                    if (evt.quiz.student == Local?.UID) { SelectedChoice = -1; SubmittedQuiz = -1; }
                    break;
                case "result":
                    VisibleQuizzes.Remove(evt.quiz.id);
                    if (evt.mistakes != null) reviewEntries = evt.mistakes;
                    Notify(evt.cancelled ? evt.text : evt.text + "\n正确答案：" + evt.answer, 6f);
                    if (Local?.UID == evt.quiz.student) QuizUi.Close();
                    break;
                case "review":
                    reviewEntries = evt.mistakes ?? Array.Empty<MistakeEntry>(); showReview = true; reviewPage = 0;
                    break;
                case "punish": ApplyPunishment(evt); break;
                case "notice": Notify(evt.text); break;
            }
        }

        private void ResetContent()
        {
            // Keep session history so delayed writing from the previous subject cannot qualify.
            writing.ChangeWord(); readyTeachers.Clear(); lessonWords.Clear(); learnedCount = 0;
            CurrentWord = null; mistakes.Clear(); reviewEntries = Array.Empty<MistakeEntry>(); showReview = false;
            ClearBlackboards(); BoardVisual.Reset();
        }

        private void ResetLesson()
        {
            rounds.Clear(); VisibleQuizzes.Clear(); Cooldowns.Clear(); pendingPunishments.Clear(); snapshotTimes.Clear();
            writing.Reset(); readyTeachers.Clear();
            lessonWords.Clear(); learnedCount = 0;
            CurrentWord = null; nextWordAllowed = 0; nextSnapshot = 0;
            SelectedChoice = -1; SubmittedQuiz = -1; ClearToast();
            QuizUi?.Close(); BoardVisual.Reset();
        }

        public static bool IsPunished(Unit unit) => unit.CurState() == (int)EUnitFsmStateType.StudentPunished || unit.GetComponent<BeCatchedComponent>()?.catcher?.GetComponent<PunishPillarComponent>() != null;
        private static bool SameFloor(Unit a, Unit b) => Mathf.Abs(a.Position.y - b.Position.y) < 4f;
        private static bool HasSight(Unit a, Unit b) => !Physics.Linecast(a.Position + Vector3.up * 1.3f, b.Position + Vector3.up, LayerMask.GetMask("Wall", "Obstacle"));

        public static Unit AimStudent()
        {
            var camera = MonoSingletonT<SceneManager>.IsSingletonActive() ? MonoSingletonT<SceneManager>.Instance.MainCamera : null;
            if (camera == null) return null;
            var ray = camera.ViewportPointToRay(new Vector3(.5f, .5f));
            foreach (var hit in Physics.RaycastAll(ray, 25f, ~0, QueryTriggerInteraction.Collide).OrderBy(h => h.distance))
            {
                var model = hit.collider.GetComponentInParent<ObjectModel>();
                var unit = model != null ? Find(model.UID) : null;
                if (unit == Local) continue;
                if (unit?.IsStudent == true) return unit;
                int layer = hit.collider.gameObject.layer;
                if (layer == LayerMask.NameToLayer("Wall") || layer == LayerMask.NameToLayer("Obstacle")) break;
            }
            return null;
        }

        private void LateUpdate()
        {
            string status = null, notebookText = null;
            if (InLesson && Local?.IsTeacher == true)
            {
                double left = Cooldowns.TryGetValue(Local.UID, out double end) ? Math.Max(0, end - Now) : 0;
                var quiz = VisibleQuizzes.Values.FirstOrDefault(q => q.teacher == Local.UID);
                status = quiz != null ? "等待回答 " + Math.Max(0, Math.Ceiling(quiz.deadline - Now)) + " 秒 · 暂停板书"
                    : left > 0 ? "点名冷却 " + Math.Ceiling(left) + " 秒"
                    : readyTeachers.Contains(Local.UID) ? AskKey + " 点名回答" : "完整写完板书后可点名";
                var selected = Local.GetComponent<TargetComponent>()?.curSelectTarget;
                if (selected?.GetComponent<BlackBoardComponent>() != null)
                    status += "\n" + (Now < nextWordAllowed ? "换题冷却 " + Math.Ceiling(nextWordAllowed - Now) + " 秒" : NextWordKey + (Settings.IsPoetry ? " 更换诗句" : " 更换单词")) + " · 本节已学 " + learnedCount + (Settings.IsPoetry ? " 组" : " 词");
                status += " · F4 课堂设置";
            }
            if (showReview && VisibleQuizzes.Count == 0)
            {
                notebookText = "本局错题本 · " + reviewEntries.Length + " 题\n\n";
                notebookText += reviewEntries.Length == 0 ? "本局暂无错题" : string.Join("\n", reviewEntries.Skip(reviewPage * 4).Take(4).Select(e => e.word + "  ×" + e.count + "\n" + e.meaning));
                notebookText += "\n\nPgUp / PgDn 翻页 · " + ReviewKey + " 收起";
            }
            hud?.Refresh(status, CompatibilityNotice, notebookText);
        }
    }
}
