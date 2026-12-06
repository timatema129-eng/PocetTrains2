using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;

namespace TrainManager.UI
{
    /// <summary>
    /// ВРЕМЕННО, ДЛЯ ТЕСТА. Кнопка «DEV» слева вверху: включает и выключает режим разработчика (DevMode).
    /// Создаёт себя сама при запуске сцены — в сцене и в сборщике сцены ничего менять не нужно.
    /// Удалить вместе с папкой Assets/Scripts/Dev.
    /// </summary>
    public class DevModeButton : MonoBehaviour
    {
        private static readonly Color OffColor = new Color(0.2f, 0.2f, 0.22f, 0.75f);
        private static readonly Color OnColor = new Color(0.85f, 0.2f, 0.55f, 0.95f);

        private Image background;
        private TMP_Text label;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateOnStart()
        {
            if (FindAnyObjectByType<GameRoot>() == null) return; // не игровая сцена
            if (FindAnyObjectByType<DevModeButton>() != null) return;

            // Отдельный Canvas поверх всего, чтобы кнопку не закрывали окна
            var canvasGo = new GameObject("DevModeCanvas", typeof(RectTransform));
            DontDestroyOnLoad(canvasGo);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var buttonGo = new GameObject("DevModeButton", typeof(RectTransform));
            buttonGo.transform.SetParent(canvasGo.transform, false);
            var rect = (RectTransform)buttonGo.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(30f, -200f); // под верхней панелью и под летящим призом
            rect.sizeDelta = new Vector2(170f, 56f);

            var self = buttonGo.AddComponent<DevModeButton>();
            self.background = buttonGo.AddComponent<Image>();
            var button = buttonGo.AddComponent<Button>();
            button.targetGraphic = self.background;
            button.onClick.AddListener(self.Toggle);

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(buttonGo.transform, false);
            var textRect = (RectTransform)textGo.transform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
            self.label = textGo.AddComponent<TextMeshProUGUI>();
            // Шрифт берём у любого текста на сцене (там Nunito с кириллицей)
            foreach (TMP_Text sceneText in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            {
                if (sceneText == self.label || sceneText.font == null) continue;
                self.label.font = sceneText.font;
                break;
            }
            self.label.fontSize = 24;
            self.label.alignment = TextAlignmentOptions.Center;
            self.label.color = Color.white;
            self.label.raycastTarget = false;

            self.Refresh();
        }

        private void Toggle()
        {
            DevMode.SetEnabled(!DevMode.Enabled);

            // Поезда, которые стояли «без топлива», сразу оживают (и наоборот при выключении)
            GameRoot root = FindAnyObjectByType<GameRoot>();
            if (root != null && root.IsReady)
            {
                foreach (TrainInstance train in root.State.trains)
                    root.Fuel.UpdateOutOfFuel(train);
                root.Save();
            }
            Refresh();
        }

        private void Refresh()
        {
            bool on = DevMode.Enabled;
            background.color = on ? OnColor : OffColor;
            label.text = on ? "DEV: ВКЛ" : "DEV: выкл";
        }
    }
}
