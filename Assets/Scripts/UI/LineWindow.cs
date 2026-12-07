using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Map;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Окно дороги. Открывается нажатием на линию на карте (через MapInteraction).
    /// Здесь всё про дорогу: покупка, пути (+путь — место для ещё одной ветки), какие ветки идут по участку, электрификация.
    /// С 07.12 цвет участку дают ветки поездов, поэтому кнопки «Цвет» у дороги нет (цвет меняется у ветки).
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
        private ListRow infoRow, buyRow, trackRow, electricRow, sellRow;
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
            var sb = new System.Text.StringBuilder();
            foreach (TrainInstance t in root.Branches.GetTrainsOnLine(Line))
                sb.Append(t.instanceId).Append(t.branchColorIndex).Append(',');
            return $"{Line.lineId}|{root.Network.IsLineOwned(Line)}|{root.Network.GetTrackCount(Line)}|" +
                   $"{sb}|{root.Network.IsElectrified(Line)}|{root.State.unlockedRegionIds.Count}|{Loc.Current}";
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();
            infoRow = buyRow = trackRow = electricRow = sellRow = null;

            if (titleText != null)
                titleText.text = $"{CityName(Line.cityA)} — {CityName(Line.cityB)}";

            RailwayLineData line = Line;
            bool owned = root.Network.IsLineOwned(line);
            infoRow = AddRow("");

            if (!owned)
            {
                CityData locked = !root.Network.IsCityAccessible(line.cityA) ? line.cityA
                    : !root.Network.IsCityAccessible(line.cityB) ? line.cityB : null;
                if (locked != null)
                    AddRow(Loc.T("line.need_region", locked.region != null ? locked.region.Name : "?"));
                else
                    buyRow = AddRow(Loc.T("line.not_owned"),
                        Loc.T("common.buy_price", root.Network.GetLinePrice(line)), () => root.Network.TryBuyLine(line));
            }
            else
            {
                trackRow = AddRow("", TrackButtonText(line), () => root.Network.TryAddTrack(line));
                IReadOnlyList<TrainInstance> onLine = root.Branches.GetTrainsOnLine(line);
                if (onLine.Count == 0)
                    AddRow(Loc.T("line.no_branches"));
                foreach (TrainInstance t in onLine)
                    AddRow($"<color={root.Branches.GetColorHex(t)}>■■</color> " +
                           Loc.T("common.quoted", root.Trains.GetDisplayName(t)) + ": " + root.Branches.Describe(t));
                if (root.Network.IsElectrified(line))
                    AddRow(Loc.T("line.electrified"));
                else
                    electricRow = AddRow(Loc.T("line.electrify_hint"),
                        Loc.T("line.electrify", root.Network.GetElectrifyPrice(line)), () => root.Network.TryElectrify(line));
                sellRow = AddRow(Loc.T("line.sell_hint"), Loc.T("line.sell", root.Network.GetSellPrice(line)),
                    () => root.Branches.TrySellRoad(line));
            }

            RefreshLive();
        }

        private void RefreshLive()
        {
            RailwayLineData line = Line;
            bool owned = root.Network.IsLineOwned(line);

            if (infoRow != null)
                infoRow.Set(Loc.T("line.distance", line.distance) +
                            (line.region != null ? " · " + Loc.T("line.region", line.region.Name) : "") +
                            (owned ? " · <color=#7ee07e>" + Loc.T("line.owned") + "</color>" : " · <color=#b0b4bc>" + Loc.T("line.not_owned_short") + "</color>"));

            if (buyRow != null && buyRow.button != null)
                buyRow.button.interactable = root.Network.CanBuyLine(line, out _);

            if (trackRow != null)
            {
                int tracks = root.Network.GetTrackCount(line);
                int used = root.Branches.CountBranchesOn(line);
                if (trackRow.label != null)
                    trackRow.label.text = Loc.T("line.tracks_branches", tracks, used);
                if (trackRow.button != null) trackRow.button.interactable = root.Network.CanAddTrack(line, out _);
            }

            if (sellRow != null && sellRow.button != null)
            {
                bool canSell = root.Branches.CanSellRoad(line, out string why);
                sellRow.button.interactable = canSell;
                if (sellRow.label != null)
                    sellRow.label.text = Loc.T("line.sell_hint") + (canSell ? "" : $"\n<color=#b0b4bc>{why}</color>");
            }

            if (electricRow != null && electricRow.button != null)
                electricRow.button.interactable = root.Network.CanElectrify(line, out _);
        }

        private string TrackButtonText(RailwayLineData line) =>
            root.Network.GetTrackCount(line) >= root.Database.maxTracksPerLine
                ? Loc.T("line.tracks_max")
                : Loc.T("line.add_track", root.Network.GetTrackPrice(line));

        private ListRow AddRow(string text, string buttonText = null, UnityEngine.Events.UnityAction onClick = null)
        {
            ListRow row = Instantiate(rowTemplate, listContainer);
            row.gameObject.SetActive(true);
            row.Set(text, buttonText, onClick);
            rows.Add(row);
            return row;
        }

        private static string CityName(CityData city) => city != null ? city.Name : "?";
    }
}
