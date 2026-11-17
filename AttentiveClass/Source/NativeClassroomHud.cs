using System;
using UnityEngine;
using UnityEngine.UI;

namespace AttentiveClass
{
    public sealed class NativeClassroomHud
    {
        private readonly ClassroomMod mod;
        private GameObject root, notebook;
        private Text status, compatibility, review;
        private bool loading;
        public NativeClassroomHud(ClassroomMod owner) { mod = owner; }

        public void Refresh(string teacherStatus, string notice, string notebookText)
        {
            if (root == null) { if (!loading && (teacherStatus != null || notice != null || notebookText != null)) Create(); return; }
            status.text = teacherStatus ?? ""; compatibility.text = notice ?? "";
            notebook.SetActive(notebookText != null);
            if (notebookText != null) review.text = notebookText;
        }

        private async void Create()
        {
            loading = true;
            try
            {
                var style = await NativeQuizUi.LoadStyle();
                if (style?.bg == null) throw new InvalidOperationException("无法加载原版面板样式");
                root = new GameObject("VocabularyHud", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                root.layer = 5;
                UnityEngine.Object.DontDestroyOnLoad(root);
                var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 450;
                var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
                status = Label(root.transform, "TeacherStatus", Color.white, 26);
                Place(status.rectTransform, new Vector2(.5f, 1), new Vector2(0, -190), new Vector2(860, 84));
                compatibility = Label(root.transform, "Compatibility", Color.white, 26);
                Place(compatibility.rectTransform, new Vector2(.5f, 1), new Vector2(0, -275), new Vector2(1000, 80));
                notebook = new GameObject("MistakeNotebook", typeof(RectTransform), typeof(Image));
                notebook.transform.SetParent(root.transform, false);
                var background = notebook.GetComponent<Image>(); background.sprite = style.bg.sprite; background.type = style.bg.type;
                background.color = style.bg.color; background.raycastTarget = false;
                var rect = (RectTransform)notebook.transform;
                Place(rect, new Vector2(1, .5f), new Vector2(-355, 0), new Vector2(650, 480));
                review = Label(rect, "Mistakes", style.contentTxt.color, 26);
                review.fontStyle = style.contentTxt.fontStyle;
                review.rectTransform.anchorMin = Vector2.zero; review.rectTransform.anchorMax = Vector2.one;
                review.rectTransform.offsetMin = new Vector2(38, 34); review.rectTransform.offsetMax = new Vector2(-38, -34);
                notebook.SetActive(false);
            }
            catch (Exception ex) { mod.Log("课堂界面加载失败：" + ex.Message); }
            finally { loading = false; }
        }

        private static Text Label(Transform parent, string name, Color color, int size)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
            obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<Text>(); text.font = NativeQuizUi.GameFont; text.fontSize = size;
            text.color = color; text.alignment = TextAnchor.MiddleCenter; text.supportRichText = false; text.raycastTarget = false;
            obj.GetComponent<Shadow>().effectDistance = new Vector2(1, -1);
            return text;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor; rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }
    }
}
