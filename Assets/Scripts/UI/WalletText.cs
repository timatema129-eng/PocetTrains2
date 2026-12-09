using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Баланс игрока на экране: монеты и доллары.
    /// Если заданы значки (coinIcon / dollarIcon), рисуется «[монета] 1 234   [доллары] 56»: значки и числа
    /// создаются из кода внутри прямоугольника текста, сам текст остаётся пустым. Без значков — прежняя
    /// строка «Монеты: …    Доллары: …».
    /// </summary>
    public class WalletText : MonoBehaviour
    {
        public GameRoot root;
        public TMP_Text text;
        [Tooltip("Значок монет (Assets/Art/UI/Currency/coin.png). Пусто — баланс текстом")]
        public Sprite coinIcon;
        [Tooltip("Значок долларов (Assets/Art/UI/Currency/dollar.png). Пусто — баланс текстом")]
        public Sprite dollarIcon;
        [Tooltip("Размер значков на экране")]
        public float iconSize = 56f;

        private long shownCoins = -1, shownDollars = -1;
        private TMP_Text coinsText, dollarsText;
        private double displayCoins = -1, displayDollars = -1;
        private static float rollUntil;

        /// <summary>Куда летят монеты/доллары награды (пакет 6, Ф-7): значки в верхней панели или сам текст.</summary>
        public RectTransform CoinTarget { get; private set; }
        public RectTransform DollarTarget { get; private set; }

        /// <summary>Следующие секунды баланс не прыгает, а «прокручивается» к новому числу (награда достижения).</summary>
        public static void RollFor(float seconds) => rollUntil = Time.unscaledTime + seconds;

        private bool UseIcons => coinIcon != null && dollarIcon != null && text != null;

        private void Awake()
        {
            if (UseIcons) BuildIconRow();
        }

        private void OnEnable() => Loc.Changed += ForceRefresh;
        private void OnDisable() => Loc.Changed -= ForceRefresh;
        private void ForceRefresh() => shownCoins = -1;

        private void Start()
        {
            DevModeButton.CreateIfNeeded(); // ВРЕМЕННО: кнопка режима разработчика под валютой
        }

        private void Update()
        {
            if (root == null || text == null || !root.IsReady) return;

            long targetCoins = root.Wallet.Coins, targetDollars = root.Wallet.Dollars;
            bool roll = Time.unscaledTime < rollUntil && displayCoins >= 0;
            displayCoins = roll ? Approach(displayCoins, targetCoins) : targetCoins;
            displayDollars = roll ? Approach(displayDollars, targetDollars) : targetDollars;
            long coins = (long)System.Math.Round(displayCoins), dollars = (long)System.Math.Round(displayDollars);
            if (coins == shownCoins && dollars == shownDollars) return;

            shownCoins = coins;
            shownDollars = dollars;
            if (coinsText != null)
            {
                coinsText.text = Format(coins);
                dollarsText.text = Format(dollars);
            }
            else text.text = Loc.T("wallet.balance", coins, dollars);
        }

        private static double Approach(double shown, long target)
        {
            double next = shown + (target - shown) * System.Math.Min(1.0, Time.unscaledDeltaTime * 5.0);
            return System.Math.Abs(target - next) < 1.0 ? target : next;
        }

        /// <summary>1234567 → «1 234 567» (одинаково на всех языках).</summary>
        private static string Format(long value) =>
            value.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');

        /// <summary>Строка «значок — число — значок — число», прижатая к правому краю прямоугольника текста.</summary>
        private void BuildIconRow()
        {
            text.text = "";
            var rowGo = new GameObject("WalletIcons", typeof(RectTransform));
            rowGo.transform.SetParent(text.transform, false);
            var row = (RectTransform)rowGo.transform;
            row.anchorMin = Vector2.zero;
            row.anchorMax = Vector2.one;
            row.offsetMin = row.offsetMax = Vector2.zero;
            var layout = rowGo.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.spacing = 10f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            CoinTarget = AddIcon(row, "CoinIcon", coinIcon);
            coinsText = AddNumber(row, "Coins");
            AddSpacer(row, 30f);
            DollarTarget = AddIcon(row, "DollarIcon", dollarIcon);
            dollarsText = AddNumber(row, "Dollars");
        }

        private RectTransform AddIcon(RectTransform row, string name, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(row, false);
            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = le.minWidth = iconSize;
            le.preferredHeight = le.minHeight = iconSize;
            return (RectTransform)go.transform;
        }

        private TMP_Text AddNumber(RectTransform row, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(row, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = text.font;
            t.fontSharedMaterial = text.fontSharedMaterial;
            t.fontSize = text.fontSize;
            t.fontStyle = text.fontStyle;
            t.color = text.color;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.enableWordWrapping = false;
            t.raycastTarget = false;
            t.text = "0";
            return t;
        }

        private static void AddSpacer(RectTransform row, float width)
        {
            var go = new GameObject("Gap", typeof(RectTransform));
            go.transform.SetParent(row, false);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = le.minWidth = width;
        }
    }
}
