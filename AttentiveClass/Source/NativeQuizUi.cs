using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace AttentiveClass
{
    public sealed class VocabularyQuestionParam : IUIParam { }

    public sealed class NativeQuizUi
    {
        private readonly ClassroomMod mod;
        private UIQuestionView view;
        private bool opening;
        internal bool IsOpening => opening;
        private int generation;
        private int quizId = -1;
        private GameObject panel, originalSelection;
        private readonly List<GameObject> hiddenChildren = new List<GameObject>();
        private readonly Button[] choices = new Button[4];
        private readonly Outline[] selectionBorders = new Outline[4];
        private Text prompt;
        private static Font font;
        private static UICommonPopupView buttonStyle;
        public static async UniTask<UICommonPopupView> LoadStyle()
        {
            if (buttonStyle == null)
            {
                var prefab = await AssetsMgr.LoadAssetAsync<GameObject>("Assets/Pack/UI/Prefabs/CommonPopup/UI_CommonPopup_p.prefab");
                buttonStyle = prefab?.GetComponent<UICommonPopupView>();
                if (buttonStyle?.contentTxt?.font != null) font = buttonStyle.contentTxt.font;
            }
            return buttonStyle;
        }
        public static Font GameFont
        {
            get
            {
                if (font == null)
                    font = Resources.FindObjectsOfTypeAll<Text>().FirstOrDefault(t => t.font != null && t.font.HasCharacter('课'))?.font;
                if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Arial" }, 28);
                return font;
            }
        }

        public NativeQuizUi(ClassroomMod owner) { mod = owner; }
        public bool Owns(UIQuestionView candidate) => candidate != null && candidate == view;

        public void Tick()
        {
            var quiz = mod.VisibleQuizzes.Values.FirstOrDefault(q => q.student == ClassroomMod.Local?.UID);
            if (quiz == null) { Close(); return; }
            if (view == null && !opening && ClassroomMod.Now < quiz.deadline) Open(quiz);
            if (view == null) return;
            string time = Math.Max(0, Math.Ceiling(quiz.deadline - ClassroomMod.Now)).ToString();
            bool submitted = mod.SubmittedQuiz == quiz.id;
            prompt.text = time + " 秒\n" + (submitted ? "已选择，等待判定" : quiz.options.Length == 3 ? "接出下一句 · 点击或按 1—3" : "选择单词的中文释义 · 点击或按 1—4");
            for (int i = 0; i < quiz.options.Length; i++)
            {
                choices[i].interactable = !submitted && ClassroomMod.Now < quiz.deadline;
                selectionBorders[i].enabled = submitted && mod.SelectedChoice == i;
            }
        }

        private async void Open(QuizView quiz)
        {
            if (SingletonT<UIManager>.Instance.IsUIOpen(EUIWindowType.Question)) return;
            opening = true;
            int token = ++generation;
            try
            {
                // Use the game's common confirmation button, including its sprite, font and transitions.
                var style = await LoadStyle();
                if (token != generation || ClassroomMod.Now >= quiz.deadline) return;
                if (style?.confirmBtn == null) throw new InvalidOperationException("无法加载原版按钮样式");
                if (SingletonT<UIManager>.Instance.IsUIOpen(EUIWindowType.Question)) return;
                var window = await SingletonT<UIManager>.Instance.ShowUI(EUIWindowType.Question, new VocabularyQuestionParam());
                if (token != generation || !mod.VisibleQuizzes.ContainsKey(quiz.id) || ClassroomMod.Now >= quiz.deadline)
                {
                    window?.CloseWindow();
                    return;
                }
                view = window as UIQuestionView;
                if (view == null) return;
                quizId = quiz.id;
                view.answerer = quiz.student;
                originalSelection = view.defaultSelectedObject;
                foreach (Transform child in view.transform)
                {
                    if (!child.gameObject.activeSelf) continue;
                    hiddenChildren.Add(child.gameObject); child.gameObject.SetActive(false);
                }
                BuildBottomPanel(style, quiz);
                view.defaultSelectedObject = choices[0].gameObject;
            }
            catch (Exception ex) { mod.Log("答题面板打开失败：" + ex.Message); Close(); }
            finally { opening = false; }
        }

        private void BuildBottomPanel(UICommonPopupView style, QuizView quiz)
        {
            panel = new GameObject("VocabularyAnswers", typeof(RectTransform));
            var fullRect = panel.GetComponent<RectTransform>(); fullRect.SetParent(view.transform, false);
            fullRect.anchorMin = Vector2.zero; fullRect.anchorMax = Vector2.one; fullRect.offsetMin = fullRect.offsetMax = Vector2.zero;
            var wordObject = new GameObject("QuestionWord", typeof(RectTransform), typeof(Text), typeof(Shadow));
            wordObject.transform.SetParent(fullRect, false);
            var word = wordObject.GetComponent<Text>(); word.text = quiz.word; word.font = GameFont; word.fontSize = 64;
            word.resizeTextForBestFit = true; word.resizeTextMinSize = 28; word.resizeTextMaxSize = 64;
            word.color = Color.white; word.alignment = TextAnchor.MiddleCenter; word.supportRichText = false; word.raycastTarget = false;
            word.rectTransform.anchorMin = word.rectTransform.anchorMax = new Vector2(.5f, .5f);
            word.rectTransform.anchoredPosition = Vector2.zero; word.rectTransform.sizeDelta = new Vector2(1100, 140);
            wordObject.GetComponent<Shadow>().effectDistance = new Vector2(2, -2);
            var row = new GameObject("AnswerRow", typeof(RectTransform));
            var rect = row.GetComponent<RectTransform>(); rect.SetParent(fullRect, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = new Vector2(1, 0);
            rect.pivot = new Vector2(.5f, 0); rect.anchoredPosition = new Vector2(0, 36); rect.sizeDelta = new Vector2(-96, 220);
            var heading = new GameObject("Question", typeof(RectTransform), typeof(Text), typeof(Shadow));
            heading.transform.SetParent(rect, false);
            prompt = heading.GetComponent<Text>(); prompt.font = GameFont;
            prompt.fontSize = 30; prompt.alignment = TextAnchor.MiddleCenter; prompt.color = Color.white;
            prompt.supportRichText = false; prompt.raycastTarget = false;
            var titleRect = prompt.rectTransform; titleRect.anchorMin = new Vector2(0, 1); titleRect.anchorMax = Vector2.one;
            titleRect.pivot = new Vector2(.5f, 1); titleRect.anchoredPosition = Vector2.zero; titleRect.sizeDelta = new Vector2(0, 90);
            heading.GetComponent<Shadow>().effectDistance = new Vector2(2, -2);
            for (int i = 0; i < quiz.options.Length; i++)
            {
                var button = UnityEngine.Object.Instantiate(style.confirmBtn, rect, false);
                choices[i] = button; button.name = "Option" + (i + 1); button.gameObject.SetActive(true);
                button.transform.localScale = Vector3.one;
                var br = (RectTransform)button.transform;
                br.anchorMin = new Vector2(i / (float)quiz.options.Length, 0); br.anchorMax = new Vector2((i + 1) / (float)quiz.options.Length, 0);
                br.pivot = new Vector2(.5f, 0); br.anchoredPosition = Vector2.zero; br.sizeDelta = new Vector2(-16, 112);
                var originalCaption = button.GetComponentInChildren<Text>(true);
                // The native caption lives inside a controller-key layout. Use a full button caption for long answers.
                foreach (Transform child in button.transform) child.gameObject.SetActive(false);
                var captionObject = new GameObject("AnswerText", typeof(RectTransform), typeof(Text));
                captionObject.transform.SetParent(button.transform, false);
                var caption = captionObject.GetComponent<Text>();
                caption.font = originalCaption.font; caption.color = originalCaption.color; caption.fontStyle = originalCaption.fontStyle;
                caption.raycastTarget = false;
                caption.text = (i + 1) + "  " + quiz.options[i]; caption.supportRichText = false;
                caption.resizeTextForBestFit = true; caption.resizeTextMinSize = 20; caption.resizeTextMaxSize = 32;
                caption.alignment = TextAnchor.MiddleCenter; caption.horizontalOverflow = HorizontalWrapMode.Wrap;
                var cr = caption.rectTransform; cr.anchorMin = Vector2.zero; cr.anchorMax = Vector2.one;
                cr.offsetMin = new Vector2(18, 10); cr.offsetMax = new Vector2(-18, -10);
                button.onClick = new Button.ButtonClickedEvent();
                int index = i; button.onClick.AddListener(() => Choose(index));
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                var border = button.gameObject.AddComponent<Outline>(); selectionBorders[i] = border;
                border.effectColor = new Color(1, .84f, .25f, 1); border.effectDistance = new Vector2(3, -3); border.enabled = false;
            }
        }

        public void Choose(int index)
        {
            if (mod.VisibleQuizzes.TryGetValue(quizId, out var quiz)) mod.Submit(quiz, index);
        }

        public void Close()
        {
            if (opening) ++generation;
            if (view == null) return;
            if (panel != null) { panel.SetActive(false); UnityEngine.Object.Destroy(panel); panel = null; }
            foreach (var child in hiddenChildren) if (child != null) child.SetActive(true);
            hiddenChildren.Clear();
            view.defaultSelectedObject = originalSelection;
            view.CloseWindow(); view = null; quizId = -1;
        }
    }
}
