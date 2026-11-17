using System;
using Mirror;
using Newtonsoft.Json;

namespace AttentiveClass
{
    public struct ClassRequest : NetworkMessage
    {
        public byte action; // 0 snapshot; 1 nominate; 2 answer; 3 next word
        public ulong target;
        public int quiz;
        public int choice;
    }

    public struct ClassEvent : NetworkMessage { public string json; }
    // Keep this small handshake stable across future releases.
    public struct ClassHello : NetworkMessage { public string version; public string dictionaryHash; }

    [Serializable]
    public sealed class LessonEvent
    {
        public string kind;
        public Vocabulary vocabulary;
        public QuizView quiz;
        public QuizView[] quizzes;
        public CooldownView[] cooldowns;
        public ulong[] readyTeachers;
        public ulong teacher;
        public string text;
        public ulong student;
        public ulong pillar;
        public uint bindingVersion;
        public bool passed;
        public bool cancelled;
        public int wordRevision;
        public double nextWordAt;
        public int learnedCount;
        public string version, dictionaryHash;
        public LessonSettings settings;
        public MistakeEntry[] mistakes;
        public string answer;
    }

    [Serializable]
    public sealed class QuizView
    {
        public int id;
        public ulong teacher, student;
        public double deadline, cooldownUntil;
        public string word;
        public string prompt;
        public bool reverse;
        public string[] options;
        public static QuizView From(QuizRound round) => new QuizView {
            id = round.Id, teacher = round.Teacher, student = round.Student,
            deadline = round.Deadline, cooldownUntil = round.CooldownUntil,
            word = round.Word, prompt = round.Prompt, reverse = round.Reverse, options = round.Options
        };
    }

    [Serializable]
    public sealed class CooldownView { public ulong teacher; public double until; }

    public static class ClassNetwork
    {
        // Unity JsonUtility omits nested types from dynamically loaded mod assemblies.
        public static string Serialize(LessonEvent evt) => JsonConvert.SerializeObject(evt);
        public static LessonEvent Deserialize(string json) => JsonConvert.DeserializeObject<LessonEvent>(json);
        public static void InitializeSerializers()
        {
            Writer<ClassRequest>.write = (w, m) => {
                w.WriteByte(m.action); w.WriteULong(m.target); w.WriteInt(m.quiz); w.WriteInt(m.choice);
            };
            Reader<ClassRequest>.read = r => new ClassRequest {
                action = r.ReadByte(), target = r.ReadULong(), quiz = r.ReadInt(), choice = r.ReadInt()
            };
            Writer<ClassEvent>.write = (w, m) => w.WriteString(m.json);
            Reader<ClassEvent>.read = r => new ClassEvent { json = r.ReadString() };
            Writer<ClassHello>.write = (w, m) => { w.WriteString(m.version); w.WriteString(m.dictionaryHash); };
            Reader<ClassHello>.read = r => new ClassHello { version = r.ReadString(), dictionaryHash = r.ReadString() };
        }

        public static void RegisterServer()
        {
            NetworkServer.ReplaceHandler<ClassRequest>((connection, request) => ClassroomMod.Instance?.HandleRequest(connection, request));
            NetworkServer.ReplaceHandler<ClassHello>((connection, hello) => ClassroomMod.Instance?.AcceptHello(connection, hello));
        }

        public static void RegisterClient() => NetworkClient.ReplaceHandler<ClassEvent>(message => {
            if (!NetworkServer.active && message.json != null && message.json.Length <= 24000)
                ClassroomMod.Instance?.Apply(Deserialize(message.json));
        });

        public static void Send(ClassRequest request)
        {
            if (NetworkServer.active) ClassroomMod.Instance?.HandleRequest(NetworkServer.localConnection, request);
            else if (NetworkClient.isConnected && ClassroomMod.Instance?.HostCompatible == true) NetworkClient.Send(request);
        }

        public static void Broadcast(LessonEvent evt)
        {
            ClassroomMod.Instance.Apply(evt);
            var message = new ClassEvent { json = Serialize(evt) };
            foreach (var connection in NetworkServer.connections.Values)
                if (connection != NetworkServer.localConnection && ClassroomMod.Instance.IsPeerCompatible(connection)) connection.Send(message);
        }

        public static void Reply(NetworkConnectionToClient connection, LessonEvent evt)
        {
            if (connection == null || connection == NetworkServer.localConnection) ClassroomMod.Instance.Apply(evt);
            else connection.Send(new ClassEvent { json = Serialize(evt) });
        }
    }
}
