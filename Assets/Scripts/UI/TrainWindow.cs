using System.Collections.Generic;
using System.Text;
using UnityEngine;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Map;
using TrainManager.Trains;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Окно поезда (пакет 4, П-6): всё про один поезд в одном месте.
    /// - имя, модель, где сейчас; характеристики (скорость, вагоны, топливо, состояние);
    /// - заправка (если стоит в городе);
    /// - служебные вагоны: топливные и двигатели — прицеплено/максимум, купить и прицепить, отцепить;
    /// - состояние: ТО, ремонт за монеты или лом, буксир при сходе в пути;
    /// - цвет ветки и цвет корпуса.
    /// Открывается: кнопкой «Поезд» в списке поездов, строкой в окне станции, нажатием на статус в верхней панели.
    /// Показывает выбранный поезд (TrainSelection).
    /// </summary>
    public class TrainWindow : MonoBehaviour
    {
        public GameRoot root;
        public TrainSelection selection;
        public MapNavigator navigator;
        public StationWindow stationWindow;
        public RectTransform listContainer;
        public ListRow rowTemplate;

        private readonly List<ListRow> rows = new List<ListRow>();
        private string signature;
        private float nextRefresh;
        private string highlightAction;
        private float highlightUntil;

        private const float HighlightSeconds = 8f;
        private static readonly Color HighlightColor = new Color(1f, 0.82f, 0.25f);

        private TrainInstance Train => selection != null ? selection.Selected : null;

        private void Awake()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
        }

        private void OnEnable() { signature = null; }

        /// <summary>Открыть окно для поезда (он же становится выбранным).</summary>
        public void Open(TrainInstance train)
        {
            if (train != null && selection != null) selection.Select(train);
            signature = null;
            gameObject.SetActive(true);
        }

        public void Close() => gameObject.SetActive(false);

        /// <summary>
        /// Подсветить кнопки состояния (пакет 5, Ф-9: после рассказа Дяди Стена про ТО): мигают несколько секунд.
        /// action "maintain" подсвечивает ТО, а если поезд сломан — ещё ремонт и буксир.
        /// </summary>
        public void Highlight(string action)
        {
            highlightAction = action;
            highlightUntil = Time.unscaledTime + HighlightSeconds;
        }

        private void UpdateHighlight()
        {
            if (highlightAction == null) return;
            bool on = Time.unscaledTime < highlightUntil;
            float k = on ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f) : 0f;
            foreach (ListRow row in rows)
            {
                if (row == null || row.button == null) continue;
                bool target = row.action == highlightAction ||
                              (highlightAction == "maintain" && (row.action == "repair" || row.action == "tow"));
                if (!target || row.button.image == null) continue;
                row.button.image.color = Color.Lerp(Color.white, HighlightColor, k);
                if (row.button2 != null && row.button2.image != null)
                    row.button2.image.color = row.button.image.color;
            }
            if (!on) highlightAction = null;
        }

        private void Update()
        {
            if (root == null || !root.IsReady) return;
            UpdateHighlight();
            if (signature != null && Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.3f;

            string sig = BuildSignature();
            if (sig != signature)
            {
                signature = sig;
                Rebuild();
            }
            RefreshButtons();
        }

        /// <summary>Меняется — окно пересобирается. Числа (топливо, состояние) входят округлёнными.</summary>
        private string BuildSignature()
        {
            TrainInstance t = Train;
            if (t == null) return Loc.Current + "|none";
            var sb = new StringBuilder();
            sb.Append(Loc.Current).Append('|').Append(t.instanceId).Append('|').Append(t.state).Append('|')
              .Append(t.currentCityId).Append('|').Append(t.IsMoving).Append('|').Append(string.Join(",", t.wagonIds)).Append('|')
              .Append(Mathf.FloorToInt(t.fuel)).Append('|').Append(Mathf.FloorToInt(t.condition)).Append('|').Append(t.breakdown).Append('|')
              .Append(t.branchColorIndex).Append(':').Append(t.bodyColorIndex).Append('|')
              .Append(root.Wallet.Coins).Append(':').Append(root.Parts.Scrap);
            if (t.IsMoving) sb.Append('|').Append(Mathf.FloorToInt(root.Trains.GetTripProgress(t) * 20f)); // шаг 5 %
            return sb.ToString();
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();

            TrainInstance train = Train;
            if (train == null)
            {
                AddRow(Loc.T("status.no_train"));
                return;
            }
            TrainData model = root.Trains.GetModel(train);
            bool inCity = !train.IsMoving && !train.inDepot && train.state != TrainState.Stranded &&
                          !string.IsNullOrEmpty(train.currentCityId);
            CityData city = inCity ? root.Database.GetCity(train.currentCityId) : null;

            // ---- Шапка ----
            string where;
            if (train.inDepot) where = Loc.T("train_window.in_depot");
            else if (train.IsMoving)
            {
                root.Trains.GetPosition(train, out _, out string nextId, out _);
                where = Loc.T("trains.moving", CityName(nextId), root.Trains.GetTripProgress(train) * 100f);
            }
            else if (train.state == TrainState.Stranded) where = "<color=#ff6060>" + Loc.T("status.stranded") + "</color>";
            else where = Loc.T("train_window.in_city", CityName(train.currentCityId));
            AddRow($"<size=120%><color={root.Branches.GetColorHex(train)}>■</color> <b>{root.Trains.GetDisplayName(train)}</b></size>\n" + where,
                navigator != null ? Loc.T("common.show") : null, () => { if (navigator != null) navigator.FlyToTrain(Train); });
            if (city != null && stationWindow != null)
            {
                CityData captured = city;
                AddRow("  " + Loc.T("train_window.station_hint"), Loc.T("train_window.to_station"), () => stationWindow.Open(captured));
            }

            // ---- Характеристики ----
            AddRow("<b>" + Loc.T("train_window.stats") + "</b>");
            if (model != null)
                AddRow("  " + TrainStats.Describe(train, model));
            AddRow("  " + Loc.T("train_window.wagons", root.Wagons.GetTrainUsedSlots(train), root.Wagons.GetTrainCapacity(train)));

            // ---- Топливо ----
            ListRow fuelRow = AddRow("  " + Loc.T("train_window.fuel", train.fuel, root.Fuel.GetCapacity(train)),
                inCity ? Loc.T("train_window.refuel") : null, () => root.Fuel.TryRefuel(Train));
            fuelRow.action = "refuel";

            // ---- Служебные вагоны ----
            if (model != null)
            {
                AddRow("<b>" + Loc.T("station.service_header",
                    root.Fuel.CountWagons(train, WagonKind.Fuel), model.maxFuelWagons,
                    root.Fuel.CountWagons(train, WagonKind.Engine), model.maxExtraEngines) + "</b>");
                foreach (WagonInstance w in root.Wagons.GetTrainWagons(train))
                {
                    WagonData type = root.Wagons.GetWagonType(w);
                    if (type == null || type.kind == WagonKind.Cargo) continue;
                    WagonInstance captured = w;
                    ListRow r = AddRow("  " + type.Name, inCity ? Loc.T("station.detach") : null,
                        () => root.Wagons.TryDetach(Train, captured));
                    r.wagon = w;
                    r.action = "detach";
                }
                if (inCity)
                {
                    AddServiceRow(WagonKind.Fuel, Loc.T("station.fuel_wagon_effect", model.fuelPerFuelWagon));
                    AddServiceRow(WagonKind.Engine, Loc.T("station.engine_effect", model.wagonsPerExtraEngine));
                }
            }

            // ---- Состояние и ремонт ----
            AddRow("<b>" + Loc.T("train_window.condition_header") + "</b>");
            ListRow cond = AddRow("  " + Loc.T("station.condition", train.condition, MaintenanceService.Describe(train.breakdown),
                                      root.Maintenance.GetBreakdownChance(train) * 100f),
                inCity ? Loc.T("common.service_price", root.Maintenance.GetMaintenancePrice(train)) : null,
                () => root.Maintenance.TryMaintain(Train));
            cond.action = "maintain";
            if (inCity && train.breakdown != BreakdownState.None)
            {
                string hint = train.breakdown == BreakdownState.Light ? Loc.T("station.light_hint") : Loc.T("station.broken_hint");
                ListRow repair = AddRow("  " + hint, Loc.T("station.repair", root.Maintenance.GetRepairCoins(train)),
                    () => root.Maintenance.TryRepair(Train, false));
                repair.action = "repair";
                repair.SetSecond(Loc.T("station.repair_scrap", root.Maintenance.GetRepairScrap(train)),
                    () => root.Maintenance.TryRepair(Train, true));
            }
            if (DevMode.Enabled && train.breakdown == BreakdownState.None)
                AddRow("  <color=#ff66cc>DEV</color>", "DEV: сломать", () => root.Maintenance.DevBreak(Train));
            if (train.state == TrainState.Stranded)
            {
                ListRow tow = AddRow("  " + Loc.T("station.broken_hint"), Loc.T("trains.tow", root.Maintenance.GetTowPrice(train)),
                    () => root.Maintenance.TryTow(Train));
                tow.action = "tow";
            }

            // ---- Цвета ----
            AddRow("<b>" + Loc.T("train_window.colors") + "</b>");
            if (!train.inDepot)
                AddRow($"  <color={root.Branches.GetColorHex(train)}>■■■</color> " + Loc.T("train_window.branch_color"),
                    Loc.T("train_window.next_color"), () => root.Branches.CycleColor(Train));
            string bodyHex = "#" + ColorUtility.ToHtmlStringRGB(root.Branches.GetBodyColor(train));
            string bodyNote = train.bodyColorIndex < 0 ? " " + Loc.T("train_window.body_as_branch") : "";
            AddRow($"  <color={bodyHex}>■■■</color> " + Loc.T("train_window.body_color") + bodyNote,
                Loc.T("train_window.next_color"), () => root.Branches.CycleBodyColor(Train));

            RefreshButtons();
        }

        /// <summary>Доступность кнопок (деньги, место) — без пересборки окна.</summary>
        private void RefreshButtons()
        {
            TrainInstance train = Train;
            if (train == null) return;
            foreach (ListRow row in rows)
            {
                if (row == null || row.button == null || !row.button.gameObject.activeSelf) continue;
                switch (row.action)
                {
                    case "refuel":
                        root.Fuel.GetRefuelQuote(train, out float amount, out _);
                        row.button.interactable = amount > 0.01f && root.Wallet.CanAfford(Currency.Coins, 1);
                        break;
                    case "maintain":
                        row.button.interactable = root.Maintenance.CanMaintain(train, out _);
                        break;
                    case "repair":
                        row.button.interactable = root.Maintenance.CanRepair(train, false, out _);
                        if (row.button2 != null) row.button2.interactable = root.Maintenance.CanRepair(train, true, out _);
                        break;
                    case "tow":
                        row.button.interactable = root.Maintenance.CanTow(train, out _);
                        break;
                    case "detach":
                        row.button.interactable = row.wagon != null && !string.IsNullOrEmpty(train.currentCityId) &&
                                                  root.Wagons.GetStationFreeSlots(train.currentCityId) > 0 &&
                                                  root.Wagons.CanDetach(train, row.wagon, out _);
                        break;
                    case "service":
                        row.button.interactable = root.Wagons.CanBuyService(row.serviceType, train, out _);
                        break;
                }
            }
        }

        private void AddServiceRow(WagonKind kind, string effect)
        {
            WagonData type = root.Database.FirstWagonOfKind(kind);
            if (type == null) return;
            ListRow row = AddRow($"  + {type.Name}: {effect}", Loc.T("common.buy_price", type.fixedPriceCoins),
                () => root.Wagons.TryBuyService(type, Train));
            row.serviceType = type;
            row.action = "service";
        }

        private ListRow AddRow(string text, string buttonText = null, UnityEngine.Events.UnityAction onClick = null)
        {
            ListRow row = Instantiate(rowTemplate, listContainer);
            row.gameObject.SetActive(true);
            row.Set(text, buttonText, onClick);
            rows.Add(row);
            return row;
        }

        private string CityName(string cityId)
        {
            CityData c = root.Database.GetCity(cityId);
            return c != null ? c.Name : "?";
        }
    }
}
