using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TrainManager.Core;

namespace TrainManager.UI
{
    /// <summary>
    /// ВРЕМЕННО, ДЛЯ ТЕСТА. Кнопка «DEV» справа вверху, под валютой: включает и выключает режим разработчика (DevMode).
    /// Создаёт себя сама при запуске сцены — в сцене и в сборщике сцены ничего менять не нужно.
    /// Удалить вместе с папкой Assets/Scripts/Dev.
    /// </summary>
    public class DevModeButton : MonoBehaviour
    {
        private static readonly Color OffColor = new Color(1f, 0.55f, 0.05f, 1f);   // ярко-оранжевая
        private static readonly Color OnColor = new Color(0.85f, 0.1f, 0.55f, 1f);   // ярко-розовая

        private Image background;
        private TMP_Text label;

        // Подписываемся до загрузки сцены: кнопка появится при загрузке любой сцены, где есть GameRoot
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Subscribe()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => CreateIfNeeded();

        // Запасной путь — на случай, если сцена уже была загружена к моменту подписки
        // Ещё один путь — из WalletText.Start (текст валюты точно есть на экране)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void CreateIfNeeded()
        {
            if (FindAnyObjectByType<DevModeButton>() != null) return;
            if (FindAnyObjectByType<GameRoot>(FindObjectsInactive.Include) == null)
            {
                Debug.Log("[Dev] Кнопка DEV не создана: на сцене нет GameRoot");
                return;
            }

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
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-210f, -106f); // справа, прямо под строкой с монетами и долларами
            rect.sizeDelta = new Vector2(200f, 64f);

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
            self.label.fontSize = 28;
            self.label.fontStyle = FontStyles.Bold;
            self.label.alignment = TextAlignmentOptions.Center;
            self.label.color = Color.white;
            self.label.raycastTarget = false;

            self.Refresh();
            Debug.Log("[Dev] Кнопка DEV создана (справа вверху, под монетами и долларами)");
        }

        private void Toggle()
        {
            DevMode.SetEnabled(!DevMode.Enabled);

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
