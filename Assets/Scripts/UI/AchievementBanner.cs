using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Анимация достижений (пакет 6, Ф-7).
    /// - Ступень достигнута → сверху выезжает баннер «Достижение!» с «пружинкой» и бликом; несколько подряд — по очереди.
    ///   Нажатие на баннер открывает окно достижений на нужной вкладке.
    /// - Награда забрана → значки монет/долларов летят от кнопки «Забрать» к кошельку, баланс «прокручивается».
    /// Сам объект всегда активен; баннер (banner) скрыт, пока нечего показывать. Звук — позже.
    /// </summary>
    public class AchievementBanner : MonoBehaviour
    {
        public GameRoot root;
        public RectTransform banner;
        public TMP_Text titleText;
        public TMP_Text nameText;
        public Image shine;
        public Button bannerButton;
        public AchievementWindow window;
        public WalletText wallet;
        [Tooltip("Слой поверх всего, где летят значки награды (обычно сам Canvas)")]
        public RectTransform flyLayer;
        public Sprite boxIcon;

        private readonly Queue<AchievementStep> queue = new Queue<AchievementStep>();
        private GameEvents subscribed;
        private bool showing;
        private AchievementStep current;
        private Vector2 shownPos;

        private const float HiddenOffset = 260f;
        private const float HoldSeconds = 2.4f;

        private void Awake()
        {
            if (banner != null)
            {
                shownPos = banner.anchoredPosition;
                banner.gameObject.SetActive(false);
            }
            if (bannerButton != null) bannerButton.onClick.AddListener(OnBannerClick);
        }

        private void Update()
        {
            if (root == null || !root.IsReady) return;
            if (subscribed != root.Events)
            {
                if (subscribed != null)
                {
                    subscribed.AchievementReady -= OnReady;
                    subscribed.AchievementClaimed -= OnClaimed;
                }
                subscribed = root.Events;
                subscribed.AchievementReady += OnReady;
                subscribed.AchievementClaimed += OnClaimed;
            }
            if (!showing && queue.Count > 0) StartCoroutine(Show(queue.Dequeue()));
        }

        private void OnDestroy()
        {
            if (subscribed == null) return;
            subscribed.AchievementReady -= OnReady;
            subscribed.AchievementClaimed -= OnClaimed;
        }

        private void OnReady(AchievementStep step) => queue.Enqueue(step);

        /// <summary>DEV: показать баннер без достижения (проверка очереди).</summary>
        public void Enqueue(AchievementStep step) { if (step != null) queue.Enqueue(step); }

        private void OnBannerClick()
        {
            if (current != null && window != null) window.Open(current.card.group);
        }

        private IEnumerator Show(AchievementStep step)
        {
            showing = true;
            current = step;
            if (titleText != null) titleText.text = Loc.T("ach.banner");
            if (nameText != null)
                nameText.text = root.Achievements.GetName(step.card) + " · " + root.Achievements.DescribeReward(step);
            banner.gameObject.SetActive(true);
            banner.SetAsLastSibling();

            // Выезд сверху с пружинкой
            Vector2 hidden = shownPos + new Vector2(0f, HiddenOffset);
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.45f)
            {
                banner.anchoredPosition = Vector2.LerpUnclamped(hidden, shownPos, BackOut(t));
                banner.localScale = Vector3.one * Mathf.LerpUnclamped(0.8f, 1f, BackOut(t));
                yield return null;
            }
            banner.anchoredPosition = shownPos;
            banner.localScale = Vector3.one;

            // Блик слева направо
            if (shine != null)
            {
                RectTransform sr = shine.rectTransform;
                float width = banner.rect.width;
                shine.gameObject.SetActive(true);
                for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.6f)
                {
                    sr.anchoredPosition = new Vector2(Mathf.Lerp(-width * 0.6f, width * 0.6f, t), 0f);
                    yield return null;
                }
                shine.gameObject.SetActive(false);
            }

            for (float t = 0f; t < HoldSeconds; t += Time.unscaledDeltaTime) yield return null;

            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.3f)
            {
                banner.anchoredPosition = Vector2.Lerp(shownPos, hidden, t * t);
                yield return null;
            }
            banner.gameObject.SetActive(false);
            current = null;
            showing = false;
        }

        private static float BackOut(float t)
        {
            t = Mathf.Clamp01(t) - 1f;
            const float s = 1.70158f;
            return t * t * ((s + 1f) * t + s) + 1f;
        }

        // ================= Полёт награды =================

        private void OnClaimed(AchievementStep step)
        {
            if (step == null || step.reward == null || flyLayer == null || wallet == null) return;
            Vector3 from = StartPoint();
            RewardData r = step.reward;
            WalletText.RollFor(1.6f);
            if (r.coins > 0) StartCoroutine(Fly(wallet.coinIcon, from, Target(wallet.CoinTarget), 6));
            if (r.dollars > 0) StartCoroutine(Fly(wallet.dollarIcon, from, Target(wallet.DollarTarget), 4));
            if (r.boxIds != null && r.boxIds.Count > 0 && boxIcon != null)
                StartCoroutine(Fly(boxIcon, from, Target(wallet.CoinTarget), 1));
        }

        private Vector3 Target(RectTransform icon) =>
            icon != null ? icon.position : (wallet.text != null ? wallet.text.rectTransform.position : flyLayer.position);

        /// <summary>Откуда летит: нажатая кнопка «Забрать», иначе центр экрана.</summary>
        private Vector3 StartPoint()
        {
            GameObject pressed = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            return pressed != null ? pressed.transform.position : flyLayer.position;
        }

        private IEnumerator Fly(Sprite sprite, Vector3 from, Vector3 to, int count)
        {
            if (sprite == null) yield break;
            for (int i = 0; i < count; i++)
            {
                StartCoroutine(FlyOne(sprite, from + (Vector3)(Random.insideUnitCircle * 40f), to));
                yield return new WaitForSecondsRealtime(0.07f);
            }
        }

        private IEnumerator FlyOne(Sprite sprite, Vector3 from, Vector3 to)
        {
            var go = new GameObject("FlyingReward", typeof(RectTransform));
            go.transform.SetParent(flyLayer, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(64f, 64f);
            Vector3 control = (from + to) * 0.5f + new Vector3(0f, Mathf.Abs(to.y - from.y) * 0.3f + 120f, 0f);
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.75f)
            {
                float e = t * t * (3f - 2f * t);
                Vector3 a = Vector3.Lerp(from, control, e), b = Vector3.Lerp(control, to, e);
                rect.position = Vector3.Lerp(a, b, e);
                rect.localScale = Vector3.one * Mathf.Lerp(1.2f, 0.6f, e);
                yield return null;
            }
            Destroy(go);
        }
    }
}
