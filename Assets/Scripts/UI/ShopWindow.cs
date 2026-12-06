using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Магазин: курс и обмен $ → монеты, боксы, реклама (серия дня и «реклама за $»),
    /// место под покупки за реальные деньги (заглушка).
    /// Открывается кнопкой «Магазин». Расширение склада — в окне станции (оно своё у каждой станции).
    /// </summary>
    public class ShopWindow : MonoBehaviour
    {
        public GameRoot root;
        public Button toggleButton;
        public RectTransform listContainer;
        public ListRow rowTemplate;

        [Tooltip("Сколько долларов меняет каждая кнопка обмена (0 — «все»)")]
        public int[] exchangeAmounts = { 1, 5, 10, 0 };

        private readonly List<ListRow> rows = new List<ListRow>();
        private readonly List<int> rowAmounts = new List<int>();
        private readonly List<BoxConfig> rowBoxes = new List<BoxConfig>();
        private ListRow rateRow;
        private float nextRefresh;

        // Окно создаётся скрытым (сборщик сцены); Awake срабатывает при первом открытии
        private void Awake()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            if (toggleButton != null) toggleButton.onClick.AddListener(Toggle);
        }

        // Открыто кнопкой нижней панели — перестроить список
        private void OnEnable() { if (root != null && root.IsReady) Rebuild(); }

        public void Toggle()
        {
            gameObject.SetActive(!gameObject.activeSelf);
            if (gameObject.activeSelf && root != null && root.IsReady) Rebuild();
        }

        private void Update()
        {
            if (root == null || !root.IsReady) return;
            if (rows.Count == 0 || builtLanguage != Loc.Current) Rebuild();
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.5f;
            RefreshLive();
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();
            rowAmounts.Clear();
            rowBoxes.Clear();
            builtLanguage = Loc.Current;

            rateRow = AddRow("");
            AddRow(Loc.T("shop.exchange_header"));
            foreach (int amount in exchangeAmounts)
            {
                int captured = amount;
                ListRow row = AddRow("", Loc.T("shop.exchange"), () => root.Exchange.TryExchange(Amount(captured)));
                rowAmounts.Add(amount);
                rowBoxes.Add(null);
                row.action = "exchange";
            }

            AddRow(Loc.T("shop.boxes_header"));
            foreach (BoxConfig box in root.Database.boxes)
            {
                if (box == null) continue;
                BoxConfig captured = box;
                ListRow row = AddRow($"  {box.Name}", root.Parts.GetOwnedBoxes(box.boxId) > 0 ? Loc.T("boxes.open_free") : Loc.T("boxes.open_price", box.priceDollars),
                    () => root.Parts.TryOpenBox(captured, out _));
                row.SetIcon(box.icon);
                rowAmounts.Add(0);
                rowBoxes.Add(box);
                row.action = "box";
            }

            AddRow(Loc.T("shop.ads_header"));
            AddRow("", Loc.T("ad.watch"), () => root.Ads.WatchSeries()).action = "series";
            AddRow("", Loc.T("ad.watch"), () => root.Ads.WatchForDollars()).action = "dollarAd";

            AddRow(Loc.T("shop.iap_header"));
            ListRow iap = AddRow("  " + Loc.T("shop.soon"), "—");
            iap.button.interactable = false;

            RefreshLive();
        }

        private string builtLanguage;

        private long Amount(int amount) => amount > 0 ? amount : root.Wallet.Dollars;

        private void RefreshLive()
        {
            ExchangeService ex = root.Exchange;
            int s = Mathf.CeilToInt(ex.SecondsToNextStep);
            if (rateRow != null && rateRow.label != null)
                rateRow.label.text =
                    Loc.T("shop.rate", ex.CurrentRate) + " " +
                    (ex.IsRising ? "<color=#6fdc6f>" + Loc.T("shop.rising") + "</color>" : "<color=#ff6060>" + Loc.T("shop.falling") + "</color>") + "\n  " +
                    Loc.T("shop.rate_cycle", ex.CycleDay, root.Database.exchangeCycleDays, FormatTime(s), root.Wallet.Dollars);

            int k = 0;
            foreach (ListRow row in rows)
            {
                if (row.action == "exchange")
                {
                    long dollars = Amount(rowAmounts[k]);
                    if (row.label != null)
                        row.label.text = rowAmounts[k] > 0
                            ? "  " + Loc.T("shop.exchange_row", dollars, dollars * ex.CurrentRate)
                            : "  " + Loc.T("shop.exchange_all", dollars, dollars * ex.CurrentRate);
                    row.button.interactable = ex.CanExchange(dollars, out _);
                    k++;
                }
                else if (row.action == "series")
                {
                    AdsService ads = root.Ads;
                    if (row.label != null)
                        row.label.text = ads.SeriesDone
                            ? "  " + Loc.T("shop.series_done", ads.SeriesWatched, ads.SeriesLength, FormatTime(ads.SecondsToNewDay))
                            : "  " + Loc.T("shop.series", ads.SeriesWatched, ads.SeriesLength, ads.Describe(ads.NextSeriesReward)) +
                              (ads.SeriesWatched == ads.SeriesLength - 1 ? " <color=#ffd24a>" + Loc.T("shop.superbonus") + "</color>" : "");
                    row.button.interactable = !ads.SeriesDone;
                }
                else if (row.action == "dollarAd")
                {
                    if (row.label != null)
                        row.label.text = "  " + Loc.T("ad.offer", root.Database.adDollarReward) + " · " + Loc.T("shop.ads_left", root.Ads.DollarAdsLeft);
                    row.button.interactable = root.Ads.DollarAdsLeft > 0;
                }
                else if (row.action == "box")
                {
                    row.button.interactable = root.Parts.CanOpenBox(rowBoxes[k], out _);
                    k++;
                }
            }
        }

        private static string FormatTime(float seconds)
        {
            int s = Mathf.CeilToInt(seconds);
            return $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}";
        }

        private ListRow AddRow(string text, string buttonText = null, UnityEngine.Events.UnityAction onClick = null)
        {
            ListRow row = Instantiate(rowTemplate, listContainer);
            row.gameObject.SetActive(true);
            row.Set(text, buttonText, onClick);
            rows.Add(row);
            return row;
        }
    }
}
