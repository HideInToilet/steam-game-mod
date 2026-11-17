using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AttentiveClass
{
    // Uses the native popup window for cursor ownership, back navigation and modal input.
    public sealed class NativeLessonSettingsUi
    {
        private readonly ClassroomMod mod;
        private UICommonPopupView view;
        private GameObject panel, previousSelection;
        private readonly List<GameObject> hidden = new List<GameObject>();
        private readonly List<Action> refresh = new List<Action>();
        private LessonSettings draft;
        private bool opening;
        private int generation;
        public bool IsOpen => opening || view != null;
        public NativeLessonSettingsUi(ClassroomMod owner) { mod = owner; }

        public void Tick()
        {
            if (view != null && (ClassroomMod.Local == null || mod.VisibleQuizzes.Count > 0)) Close();
            if (!Application.isFocused || !Input.GetKeyDown(KeyCode.F4)) return;
            if (IsOpen) { Close(); return; }
            if (ClassroomMod.Local == null || !MonoSingletonT<InputManager>.Instance.CanReadGameplayInput) return;
            Open();
        }

        public async void Open()
        {
            if (IsOpen || mod.VisibleQuizzes.Count > 0 || SingletonT<UIManager>.Instance.IsUIOpen(EUIWindowType.CommonPopup)) return;
            opening = true;
            int token = ++generation;
            try
            {
                var style = await NativeQuizUi.LoadStyle();
                if (token != generation || ClassroomMod.Local == null || mod.VisibleQuizzes.Count > 0) return;
                if (SingletonT<UIManager>.Instance.IsUIOpen(EUIWindowType.CommonPopup)) return;
                var window = await SingletonT<UIManager>.Instance.ShowUI(EUIWindowType.CommonPopup);
                if (token != generation || ClassroomMod.Local == null || mod.VisibleQuizzes.Count > 0) { window?.CloseWindow(); return; }
                view = window as UICommonPopupView;
                if (view == null) return;
                draft = mod.Settings.Copy();
                view.SetInfo("", null, null, null, null);
                // Disable the generic confirm shortcut: only the explicit Save button commits a draft.
                view.UnregisterAction();
                previousSelection = view.defaultSelectedObject;
                foreach (Transform child in view.transform)
                    if (child.gameObject.activeSelf) { hidden.Add(child.gameObject); child.gameObject.SetActive(false); }
                Build(style);
                view.Closed += Cleanup;
            }
            catch (Exception ex) { mod.Log("课堂设置界面打开失败：" + ex); Close(); }
            finally { opening = false; }
        }

        private void Build(UICommonPopupView style)
        {
            var background = UnityEngine.Object.Instantiate(style.bg, view.transform, false);
            panel = background.gameObject; panel.name = "ClassroomSettings"; panel.SetActive(true);
            foreach (Transform child in panel.transform) child.gameObject.SetActive(false);
            var rect = (RectTransform)panel.transform;
            rect.localScale = Vector3.one; rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero; rect.sizeDelta = new Vector2(1080, 900);
            Label("Title", "认真听讲！ · 课堂设置", new Vector2(0, 382), new Vector2(940, 65), 42, TextAnchor.MiddleCenter, style);
            Label("Subtitle", mod.CanEditSettings ? "房主设置 · 保存后全班同步" : "当前房主设置 · 仅房主可以修改",
                new Vector2(0, 324), new Vector2(940, 42), 25, TextAnchor.MiddleCenter, style);

            Row(0, "课堂内容", () => draft.IsPoetry ? "古诗词 · 三选一" : "四六级词汇 · 四选一",
                _ => draft.contentMode = draft.IsPoetry ? "English" : "Poetry", style);
            Row(1, "词汇难度", () => draft.IsPoetry ? "古诗词模式无需选择" : draft.difficulty == "CET4" ? "只考四级" : draft.difficulty == "CET6" ? "只考六级" : "四级 + 六级",
                direction => { var values = new[] { "Mixed", "CET4", "CET6" }; draft.difficulty = values[(Array.IndexOf(values, draft.difficulty) + direction + 3) % 3]; }, style, () => !draft.IsPoetry);
            Row(2, "写完板书", () => draft.writingSeconds.ToString("0.#") + " 秒", d => draft.writingSeconds = Mathf.Clamp(draft.writingSeconds + d, 1, 30), style);
            Row(3, "答题时间", () => draft.answerSeconds.ToString("0.#") + " 秒", d => {
                draft.answerSeconds = Math.Max(2, Math.Min(60, draft.answerSeconds + d));
                draft.cooldownSeconds = Math.Max(draft.cooldownSeconds, draft.answerSeconds);
            }, style);
            Row(4, "点名冷却", () => draft.cooldownSeconds.ToString("0.#") + " 秒", d => draft.cooldownSeconds = Math.Max(draft.answerSeconds, Math.Min(300, draft.cooldownSeconds + d)), style);
            Row(5, "更换板书冷却", () => draft.wordCooldownSeconds.ToString("0.#") + " 秒", d => draft.wordCooldownSeconds = Math.Max(1, Math.Min(300, draft.wordCooldownSeconds + d)), style);
            Row(6, "人机正确率", () => (draft.npcCorrectRate * 100).ToString("0") + "%", d => draft.npcCorrectRate = Math.Max(0, Math.Min(1, Math.Round(draft.npcCorrectRate + .05 * d, 2))), style);
            Row(7, "错题复习频率", () => draft.wrongWordWeight == 1 ? "普通随机" : draft.wrongWordWeight + " 级", d => draft.wrongWordWeight = Math.Max(1, Math.Min(10, draft.wrongWordWeight + d)), style);
            Label("Hint", "切换内容或难度后，重新积累本节已学内容。\n古诗词：板书学习上下句，提问时选出下一句。",
                new Vector2(0, -280), new Vector2(940, 74), 24, TextAnchor.MiddleCenter, style);
            var save = Button(style, "Save", "保存设置", new Vector2(-195, -371), new Vector2(325, 78), () => { if (mod.SaveSettings(draft)) Close(); });
            save.interactable = mod.CanEditSettings;
            save.gameObject.SetActive(mod.CanEditSettings);
            var cancel = Button(style, "Close", "关闭 · F4 / Esc", new Vector2(mod.CanEditSettings ? 195 : 0, -371), new Vector2(325, 78), Close);
            view.defaultSelectedObject = (mod.CanEditSettings ? save : cancel).gameObject;
            foreach (var update in refresh) update();
        }

        private void Row(int index, string name, Func<string> value, Action<int> change, UICommonPopupView style, Func<bool> enabled = null)
        {
            float y = 208 - index * 61;
            Label("Label" + index, name, new Vector2(-272, y), new Vector2(370, 54), 29, TextAnchor.MiddleLeft, style);
            var caption = Label("Value" + index, "", new Vector2(191, y), new Vector2(380, 54), 28, TextAnchor.MiddleCenter, style);
            void Adjust(int direction) { if (!mod.CanEditSettings) return; change(direction); foreach (var update in refresh) update(); }
            var left = Button(style, "Previous" + index, "‹", new Vector2(-42, y), new Vector2(72, 54), () => Adjust(-1));
            var right = Button(style, "Next" + index, "›", new Vector2(424, y), new Vector2(72, 54), () => Adjust(1));
            refresh.Add(() => {
                caption.text = value();
                left.interactable = right.interactable = mod.CanEditSettings && (enabled == null || enabled());
                left.gameObject.SetActive(left.interactable); right.gameObject.SetActive(right.interactable);
            });
        }

        private Text Label(string name, string content, Vector2 position, Vector2 size, int fontSize, TextAnchor align, UICommonPopupView style)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Text)); obj.transform.SetParent(panel.transform, false);
            var text = obj.GetComponent<Text>(); text.text = content; text.font = NativeQuizUi.GameFont;
            text.fontSize = fontSize; text.resizeTextForBestFit = true; text.resizeTextMinSize = fontSize - 3; text.resizeTextMaxSize = fontSize;
            text.color = style.contentTxt.color; text.alignment = align; text.supportRichText = false; text.raycastTarget = false;
            Place(text.rectTransform, position, size); return text;
        }

        private Button Button(UICommonPopupView style, string name, string content, Vector2 position, Vector2 size, Action action)
        {
            var button = UnityEngine.Object.Instantiate(style.confirmBtn, panel.transform, false);
            button.name = name; button.gameObject.SetActive(true); button.transform.localScale = Vector3.one;
            var originalCaption = button.GetComponentInChildren<Text>(true);
            foreach (Transform child in button.transform) child.gameObject.SetActive(false);
            Place((RectTransform)button.transform, position, size);
            var obj = new GameObject("Caption", typeof(RectTransform), typeof(Text)); obj.transform.SetParent(button.transform, false);
            var text = obj.GetComponent<Text>(); text.text = content; text.font = originalCaption.font; text.color = originalCaption.color;
            text.fontSize = 28; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            button.onClick = new Button.ButtonClickedEvent(); button.onClick.AddListener(() => action());
            button.navigation = new Navigation { mode = Navigation.Mode.None }; return button;
        }

        private static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }

        public void Close()
        {
            ++generation;
            var old = view;
            Cleanup();
            if (old != null) old.CloseWindow();
        }

        private void Cleanup()
        {
            if (view != null) { view.Closed -= Cleanup; view.defaultSelectedObject = previousSelection; }
            if (panel != null) { panel.SetActive(false); UnityEngine.Object.Destroy(panel); }
            foreach (var child in hidden) if (child != null) child.SetActive(true);
            hidden.Clear(); refresh.Clear(); view = null; panel = null;
        }
    }
}
