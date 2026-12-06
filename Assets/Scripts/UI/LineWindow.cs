using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Map;

namespace TrainManager.UI
{
    /// <summary>
    /// Окно дороги. Открывается нажатием на линию на карте (через MapInteraction).
    /// Здесь всё про дорогу: покупка, пути (+путь), цвет линии, электрификация.
    /// Раньше это было списком в окне станции — теперь только по нажатию на саму дорогу.
    /// </summary>
    public class LineWindow : MonoBehaviour
    {
        public GameRoot root;
        public TMP_Text titleText;
        public RectTransform listContainer;
        public ListRow rowTemplate;

        public RailwayLineData Line { get; private set; }

        private LineView view;
        private readonly List<ListRow> rows = new List<ListRow>();
        private ListRow infoRow, buyRow, trackRow, colorRow, electricRow;
        private string signature;
        private float nextRefresh;

        private void Awake()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
        }

        public void Open(LineView lineView)
        {
            if (lineView == null || lineView.line == null) return;

            if (view != null) view.SetSelected(false);
            view = lineView;
            Line = lineView.line;
            view.SetSelected(true);
            signature = null;
            gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            if (view != null) view.SetSelected(false);
        }

        private void OnEnable()
        {
            if (view != null) view.SetSelected(true);
        }

        private void Update()
        {
            if (root == null || !root.IsReady || Line == null) return;

            string sig = BuildSignature();
            if (sig != signature)
            {
                signature = sig;
                Rebuild();
            }

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.5f;
                RefreshLive();
            }
        }

        /// <summary>Меняется, когда надо пересобрать строки (куплена, пути, цвет, ток, регион).</summary>
        private string BuildSignature()
        {
            root.Network.TryGetCustomColor(Line, out Color color);
            return $"{Line.lineId}|{root.Network.IsLineOwned(Line)}|{root.Network.GetTrackCount(Line)}|" +
                   $"{ColorUtility.ToHtmlStringRGB(color)}|{root.Network.IsElectrified(Line)}|{root.State.unlockedRegionIds.Count}";
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();
            infoRow = buyRow = trackRow = colorRow = electricRow = null;

            if (titleText != null)
                titleText.text = $"{CityName(Line.cityA)} — {CityName(Line.cityB)}";

            RailwayLineData line = Line;
            bool owned = root.Network.IsLineOwned(line);
            infoRow = AddRow("");

            if (!owned)
            {
                if (!root.Network.CanBuyLine(line, out string why) && why.StartsWith("нужен регион"))
                    AddRow($"Сначала откройте регион: {why}");
                else
                    buyRow = AddRow("Дорога не куплена. Поезда по ней не ходят.",
                        $"Купить {root.Network.GetLinePrice(line)}", () => root.Network.TryBuyLine(line));
            }
            else
            {
                trackRow = AddRow("", TrackButtonText(line), () => root.Network.TryAddTrack(line));
                colorRow = AddRow("", "Цвет", () => root.Network.CycleLineColor(line));
                if (root.Network.IsElectrified(line))
                    AddRow("<color=#ffe14a>Под током</color>: электропоезда здесь не тратят топливо");
                else
                    electricRow = AddRow("Провести электричество: электропоезда не будут тратить топливо",
                        $"Ток {root.Network.GetElectrifyPrice(line)}", () => root.Network.TryElectrify(line));
            }

            RefreshLive();
        }

        private void RefreshLive()
        {
            RailwayLineData line = Line;
            bool owned = root.Network.IsLineOwned(line);

            if (infoRow != null)
                infoRow.Set($"<b>{line.distance:0} км</b>" +
                            (line.region != null ? $" · регион «{line.region.displayName}»" : "") +
                            (owned ? " · <color=#7ee07e>куплена</color>" : " · <color=#b0b4bc>не куплена</color>"));

            if (buyRow != null && buyRow.button != null)
                buyRow.button.interactable = root.Network.CanBuyLine(line, out _);

            if (trackRow != null)
            {
                int tracks = root.Network.GetTrackCount(line);
                int busy = root.Trains.GetBusyTracks(line);
                if (trackRow.label != null)
                    trackRow.label.text = $"Путей <b>{tracks}</b> · сейчас занято {busy}";
                if (trackRow.button != null) trackRow.button.interactable = root.Network.CanAddTrack(line, out _);
            }

            if (colorRow != null && colorRow.label != null)
            {
                root.Network.TryGetCustomColor(line, out Color color);
                colorRow.label.text = $"Цвет линии <color=#{ColorUtility.ToHtmlStringRGB(color)}>■■■</color>";
            }

            if (electricRow != null && electricRow.button != null)
                electricRow.button.interactable = root.Network.CanElectrify(line, out _);
        }

        private string TrackButtonText(RailwayLineData line) =>
            root.Network.GetTrackCount(line) >= root.Database.maxTracksPerLine
                ? "Путей макс."
                : $"+путь {root.Network.GetTrackPrice(line)}";

        private ListRow AddRow(string text, string buttonText = null, UnityEngine.Events.UnityAction onClick = null)
        {
            ListRow row = Instantiate(rowTemplate, listContainer);
            row.gameObject.SetActive(true);
            row.Set(text, buttonText, onClick);
            rows.Add(row);
            return row;
        }

        private static string CityName(CityData city) => city != null ? city.displayName : "?";
    }
}
