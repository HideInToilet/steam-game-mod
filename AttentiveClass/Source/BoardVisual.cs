using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace AttentiveClass
{
    // Draws into the game's existing board writing surface, preserving its shader and geometry.
    public static class BoardVisual
    {
        private sealed class BoardState
        {
            public BlackboardConfig config;
            public Material chinese, math, english, replacement;
            public List<BlackboardConfig.WritingRegion> regions, mathRegions, englishRegions;
        }
        private static readonly Dictionary<int, BoardState> boards = new Dictionary<int, BoardState>();
        private static RenderTexture texture;
        private static GameObject root;
        private static Camera camera;
        private static Text wordText, phoneticText, meaningText;
        private static Font phoneticFont;
        private static string renderedWord;
        private static bool dirty = true;
        private static readonly FieldInfo levelWriting = typeof(BlackboardConfig).GetField("levelWriting", BindingFlags.Instance | BindingFlags.NonPublic);
        public static void Invalidate() { dirty = true; }

        // Map-specific content takes precedence over subject materials in game 1.1.
        // Scope the override to ShowWriting so the game's map selection stays intact.
        public static object BeginLevelOverride(BlackboardConfig config)
        {
            if (levelWriting == null || !ClassroomMod.InLesson || ClassroomMod.Instance?.CurrentWord == null || !boards.ContainsKey(config.GetInstanceID())) return null;
            var saved = levelWriting.GetValue(config);
            if (saved != null) levelWriting.SetValue(config, null);
            return saved;
        }

        public static void EndLevelOverride(BlackboardConfig config, object saved)
        {
            if (saved != null && config != null) levelWriting.SetValue(config, saved);
        }

        public static void BeforeShow(BlackboardConfig config, ref float progress, ref float opacity)
        {
            var vocabulary = ClassroomMod.Instance?.CurrentWord;
            if (!ClassroomMod.InLesson || vocabulary == null || config.writingRenderer == null) return;
            if (texture == null) CreateRenderer();
            if (dirty || renderedWord != vocabulary.word)
            {
                bool hasPhonetic = !string.IsNullOrWhiteSpace(vocabulary.phonetic);
                wordText.text = vocabulary.word;
                meaningText.text = vocabulary.meaning;
                phoneticText.gameObject.SetActive(hasPhonetic);
                if (hasPhonetic)
                {
                    phoneticText.text = "/" + vocabulary.phonetic + "/";
                    wordText.rectTransform.anchoredPosition = new Vector2(0, 118);
                    wordText.rectTransform.sizeDelta = new Vector2(920, 128);
                    wordText.resizeTextMaxSize = 88;
                    meaningText.rectTransform.anchoredPosition = new Vector2(0, -108);
                    meaningText.rectTransform.sizeDelta = new Vector2(900, 136);
                    meaningText.resizeTextMaxSize = 48;
                }
                else
                {
                    phoneticText.text = "";
                    wordText.rectTransform.anchoredPosition = new Vector2(0, 60);
                    wordText.rectTransform.sizeDelta = new Vector2(920, 160);
                    wordText.resizeTextMaxSize = vocabulary.level == "Poetry" ? 76 : 96;
                    meaningText.rectTransform.anchoredPosition = new Vector2(0, -105);
                    meaningText.rectTransform.sizeDelta = new Vector2(900, 150);
                    meaningText.resizeTextMaxSize = vocabulary.level == "Poetry" ? 76 : 52;
                }
                Canvas.ForceUpdateCanvases();
                camera.Render();
                renderedWord = vocabulary.word; dirty = false;
            }
            int id = config.GetInstanceID();
            if (!boards.TryGetValue(id, out var board))
            {
                var materials = config.writingRenderer.sharedMaterials;
                if (config.writingMaterialIndex < 0 || config.writingMaterialIndex >= materials.Length) return;
                var original = config.englishWritingMaterial != null ? config.englishWritingMaterial : materials[config.writingMaterialIndex];
                if (original == null) return;
                board = new BoardState { config = config, chinese = config.chineseWritingMaterial, math = config.mathWritingMaterial,
                    english = config.englishWritingMaterial, regions = config.writingRegions, mathRegions = config.mathWritingRegions,
                    englishRegions = config.englishWritingRegions, replacement = new Material(original) };
                foreach (string name in board.replacement.GetTexturePropertyNames())
                {
                    if (name.IndexOf("normal", StringComparison.OrdinalIgnoreCase) < 0 && name.IndexOf("bump", StringComparison.OrdinalIgnoreCase) < 0)
                        board.replacement.SetTexture(name, texture);
                }
                ClassroomMod.Instance.Log("板书材质纹理：" + string.Join(",", board.replacement.GetTexturePropertyNames()));
                var areas = new List<BlackboardConfig.WritingRegion> {
                    new BlackboardConfig.WritingRegion("Vocabulary", new Rect(0, 0, 1, 1), 1)
                };
                config.chineseWritingMaterial = config.mathWritingMaterial = config.englishWritingMaterial = board.replacement;
                config.writingRegions = config.mathWritingRegions = config.englishWritingRegions = areas;
                boards.Add(id, board);
            }
            // Native progress and fading remain authoritative; questions mask the entire answer.
            opacity = BoardVisibility.Opacity(opacity, ClassroomMod.Instance.VisibleQuizzes.Count > 0);
        }

        private static void CreateRenderer()
        {
            texture = new RenderTexture(1024, 512, 16, RenderTextureFormat.ARGB32) { name = "AttentiveClassBoard" };
            texture.Create();
            root = new GameObject("AttentiveClassBoardCamera");
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.transform.position = new Vector3(10000, 10000, 10000);
            camera = root.AddComponent<Camera>(); camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
            camera.orthographic = true; camera.orthographicSize = 256;
            camera.nearClipPlane = .1f; camera.farClipPlane = 25; camera.cullingMask = 1 << 31;
            camera.targetTexture = texture;
            var canvasObject = new GameObject("BoardCanvas", typeof(RectTransform), typeof(Canvas));
            canvasObject.layer = 31;
            canvasObject.transform.SetParent(root.transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 10;
            wordText = AddText(canvasObject.transform, new Vector2(0, 60), new Vector2(920, 160), 96, NativeQuizUi.GameFont, Color.white, 28);
            phoneticText = AddText(canvasObject.transform, new Vector2(0, 14), new Vector2(900, 68), 44, PhoneticFont, new Color(.88f, .93f, .98f, .95f), 24);
            phoneticText.gameObject.SetActive(false);
            meaningText = AddText(canvasObject.transform, new Vector2(0, -105), new Vector2(900, 150), 52, NativeQuizUi.GameFont, Color.white, 28);
        }

        private static Font PhoneticFont => phoneticFont ?? (phoneticFont =
            Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Calibri", "Microsoft YaHei" }, 44) ?? NativeQuizUi.GameFont);

        private static Text AddText(Transform parent, Vector2 position, Vector2 size, int fontSize, Font font, Color color, int minSize)
        {
            var obj = new GameObject("ChalkText", typeof(RectTransform), typeof(Text)); obj.layer = 31;
            obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<Text>(); text.font = font;
            text.fontSize = fontSize; text.resizeTextForBestFit = true; text.resizeTextMinSize = minSize; text.resizeTextMaxSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter; text.color = color; text.raycastTarget = false;
            text.supportRichText = false;
            text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(.5f, .5f);
            text.rectTransform.anchoredPosition = position; text.rectTransform.sizeDelta = size;
            return text;
        }

        public static void Reset()
        {
            foreach (var board in boards.Values)
            {
                if (board.config != null)
                {
                    board.config.chineseWritingMaterial = board.chinese; board.config.mathWritingMaterial = board.math; board.config.englishWritingMaterial = board.english;
                    board.config.writingRegions = board.regions; board.config.mathWritingRegions = board.mathRegions; board.config.englishWritingRegions = board.englishRegions;
                }
                if (board.replacement != null) UnityEngine.Object.Destroy(board.replacement);
            }
            boards.Clear(); dirty = true; renderedWord = null;
        }
    }
}
