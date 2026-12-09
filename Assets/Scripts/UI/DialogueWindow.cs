using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Окно сюжетного диалога (пакет 5, Ф-9): затемнение, внизу плашка — портрет, имя, реплика, кнопка «Далее» / «Понятно».
    /// Сам объект всегда активен и ждёт диалог из очереди StoryService; плашка (panel) показывается поверх всех окон.
    /// После «Понятно» диалог отмечается показанным; если у диалога есть подсветка — открывает окно поезда
    /// и мигает кнопкой ТО.
    /// </summary>
    public class DialogueWindow : MonoBehaviour
    {
        public GameRoot root;
        public GameObject panel;
        public Image portrait;
        public TMP_Text portraitLetter;
        public TMP_Text speakerName;
        public TMP_Text lineText;
        public TMP_Text counterText;
        public Button nextButton;
        public TMP_Text nextLabel;
        public TrainWindow trainWindow;

        private StoryService.Request current;
        private bool showing;
        private int lineIndex;

        private void Awake()
        {
            if (panel != null) panel.SetActive(false);
            if (nextButton != null) nextButton.onClick.AddListener(Next);
        }

        private void Update()
        {
            if (showing || root == null || !root.IsReady || root.Story == null) return;
            if (root.Story.TryTake(out StoryService.Request request) && request.dialogue != null) Show(request);
        }

        private void Show(StoryService.Request request)
        {
            current = request;
            showing = true;
            lineIndex = 0;

            DialogueData d = request.dialogue;
            string name = Loc.T(d.speakerKey);
            if (speakerName != null) speakerName.text = name;

            Sprite sprite = LoadPortrait(d.portrait);
            if (portrait != null)
            {
                portrait.sprite = sprite;
                portrait.color = sprite != null ? Color.white : new Color(0.35f, 0.45f, 0.6f);
            }
            if (portraitLetter != null) portraitLetter.text = sprite != null || string.IsNullOrEmpty(name) ? "" : name.Substring(0, 1);

            if (panel != null)
            {
                panel.SetActive(true);
                panel.transform.SetAsLastSibling();
            }
            transform.SetAsLastSibling(); // поверх окон, открытых позже сборки сцены
            ShowLine();
        }

        private void ShowLine()
        {
            DialogueData d = current.dialogue;
            int count = d.lineKeys != null ? d.lineKeys.Length : 0;
            if (lineText != null) lineText.text = count > 0 ? Loc.T(d.lineKeys[lineIndex]) : "";
            if (counterText != null) counterText.text = count > 1 ? $"{lineIndex + 1}/{count}" : "";
            if (nextLabel != null) nextLabel.text = lineIndex + 1 < count ? Loc.T("dialogue.next") : Loc.T("dialogue.ok");
        }

        public void Next()
        {
            if (!showing) return;
            DialogueData d = current.dialogue;
            int count = d.lineKeys != null ? d.lineKeys.Length : 0;
            if (lineIndex + 1 < count)
            {
                lineIndex++;
                ShowLine();
                return;
            }
            Finish();
        }

        private void Finish()
        {
            showing = false;
            if (panel != null) panel.SetActive(false);
            DialogueData d = current.dialogue;
            if (!current.replay)
            {
                root.Story.MarkSeen(d.id);
                if (root.Achievements != null) root.Achievements.CheckAll(); // «Разговоры» в достижениях
                root.RequestSave();
            }

            if (d.highlight == DialogueData.HighlightMaintenance && trainWindow != null)
            {
                TrainManager.Core.TrainInstance train = null;
                if (!string.IsNullOrEmpty(current.trainId))
                    foreach (TrainManager.Core.TrainInstance t in root.State.trains)
                        if (t != null && t.instanceId == current.trainId) { train = t; break; }
                if (train != null) trainWindow.Open(train);
                else trainWindow.gameObject.SetActive(true);
                trainWindow.Highlight("maintain");
            }
        }

        private static Sprite LoadPortrait(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            Sprite sprite = Resources.Load<Sprite>("Portraits/" + id);
            if (sprite != null) return sprite;
            Texture2D tex = Resources.Load<Texture2D>("Portraits/" + id);
            return tex != null ? Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f)) : null;
        }
    }
}
