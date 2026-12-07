using System.Collections.Generic;
using System.Linq;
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
    /// Ветка поезда: отправление и продление (включается кнопкой «Маршрут» в окне станции).
    /// Поезд ездит только по своей ветке (её цвет — цвет поезда на карте).
    /// - Сразу выбран дальний конец ветки: «Отправить» — и поезд едет туда через все города по пути.
    /// - Нажатие на город ветки — ехать до него.
    /// - Нажатие на зелёный город (сосед конца ветки) — предложение продлить ветку; кнопка становится
    ///   «Построить N»: новая дорога, свободный путь (бесплатно) или ещё один путь на занятом участке (дороже).
    /// - «Цвет» — сменить цвет ветки, «Сбросить ветку» — оставить только город стоянки, «Отмена» — выйти.
    /// </summary>
    public class RoutePlanner : MonoBehaviour
    {
        public GameRoot root;
        public MapView map;
        public TrainSelection selection;
        public TMP_Text planText;
        [Tooltip("«Отправить» или «Построить N», если выбран город для продления ветки")]
        public Button sendButton;
        [Tooltip("Сбросить ветку до города стоянки")]
        public Button clearButton;
        public Button cancelButton;
        [Tooltip("Сменить цвет ветки (может быть пусто в старой сцене)")]
        public Button colorButton;

        private static readonly Color PathColor = new Color(1f, 0.85f, 0.2f);
        private static readonly Color ExtendColor = new Color(0.3f, 0.9f, 0.4f);
        private static readonly Color PendingColor = new Color(0.2f, 0.6f, 1f);
        private static readonly Color TrainCityColor = new Color(1f, 0.55f, 0.2f);

        private readonly List<CityData> plan = new List<CityData>();
        private string trainId;
        private string destinationId;
        private CityData pendingExtend;
        private TMP_Text sendLabel;
        private string lastSendText;

        public bool IsPlanning => gameObject.activeSelf && !string.IsNullOrEmpty(trainId);

        private void Awake()
        {
            if (sendButton != null)
            {
                sendButton.onClick.AddListener(OnMainButton);
                sendLabel = sendButton.GetComponentInChildren<TMP_Text>(true);
                // Надпись меняется на ходу («Отправить» / «Построить N») — постоянная локализация ей мешает
                var loc = sendLabel != null ? sendLabel.GetComponent<LocText>() : null;
                if (loc != null) loc.enabled = false;
            }
            if (clearButton != null) clearButton.onClick.AddListener(ResetBranch);
            if (cancelButton != null) cancelButton.onClick.AddListener(End);
            if (colorButton != null) colorButton.onClick.AddListener(() => root.Branches.CycleColor(Train));
        }

        /// <summary>Открыть ветку поезда.</summary>
        public void Begin(TrainInstance train)
        {
            if (train == null || train.IsMoving) return;

            trainId = train.instanceId;
            pendingExtend = null;
            destinationId = root.Branches.GetFarEnd(train, train.currentCityId);
            if (selection != null) selection.Select(train);
            gameObject.SetActive(true);
        }

        /// <summary>Выйти из режима и снять подсветку.</summary>
        public void End()
        {
            trainId = null;
            destinationId = null;
            pendingExtend = null;
            plan.Clear();
            if (map != null)
                foreach (StationView station in map.Stations)
                    station.SetHighlight(StationView.NormalColor);
            gameObject.SetActive(false);
        }

        private TrainInstance Train => root != null && root.IsReady ? root.State.FindTrain(trainId) : null;

        /// <summary>Нажата станция (вызывает MapInteraction, когда режим включён).</summary>
        public void OnStationClicked(StationView station)
        {
            TrainInstance train = Train;
            if (train == null || train.IsMoving) return;
            CityData city = station.city;

            if (root.Branches.Contains(train, city.cityId))
            {
                // Город своей ветки — ехать до него (нажатие на город стоянки ничего не делает)
                pendingExtend = null;
                if (city.cityId != train.currentCityId) destinationId = city.cityId;
                return;
            }

            // Соседний к концу ветки — предложить продление (повторное нажатие снимает выбор)
            if (IsExtendCandidate(train, city))
            {
                pendingExtend = pendingExtend == city ? null : city;
                return;
            }

            Debug.Log($"[Route] {city.Name}: можно продлить ветку только с её концов в соседний город");
        }

        private void OnMainButton()
        {
            TrainInstance train = Train;
            if (train == null) return;

            if (pendingExtend != null)
            {
                CityData target = pendingExtend;
                if (root.Branches.TryExtend(train, target))
                {
                    pendingExtend = null;
                    destinationId = target.cityId; // удобно сразу поехать на новый конец
                }
                return;
            }

            BuildPlan(train);
            if (root.Trains.TryStartTrip(train, plan))
                End();
        }

        private void ResetBranch()
        {
            TrainInstance train = Train;
            if (train == null || !root.Branches.TryReset(train)) return;
            pendingExtend = null;
            destinationId = null;
        }

        /// <summary>Город можно выбрать для продления (почему нельзя построить — покажет текст панели).</summary>
        private bool IsExtendCandidate(TrainInstance train, CityData city) => IsEndNeighbour(train, city);

        /// <summary>Город примыкает дорогой (купленной или нет) к концу ветки.</summary>
        private bool IsEndNeighbour(TrainInstance train, CityData city)
        {
            IReadOnlyList<string> branch = root.Branches.GetBranch(train);
            if (branch.Count == 0 || city == null || branch.Contains(city.cityId)) return false;
            CityData first = root.Database.GetCity(branch[0]);
            CityData last = root.Database.GetCity(branch[branch.Count - 1]);
            return root.Database.FindLine(first, city) != null || root.Database.FindLine(last, city) != null;
        }

        private void BuildPlan(TrainInstance train)
        {
            plan.Clear();
            if (string.IsNullOrEmpty(destinationId) || !root.Branches.Contains(train, destinationId)
                || destinationId == train.currentCityId)
                destinationId = root.Branches.GetFarEnd(train, train.currentCityId);
            if (string.IsNullOrEmpty(destinationId)) return;
            plan.AddRange(root.Branches.GetPath(train, train.currentCityId, destinationId));
        }

        private void Update()
        {
            TrainInstance train = Train;
            if (train == null || train.IsMoving)
            {
                End();
                return;
            }

            BuildPlan(train);
            UpdateHighlights(train);

            string mainText;
            bool mainEnabled;
            string extra = null;

            if (pendingExtend != null)
            {
                bool can = root.Branches.CanExtend(train, pendingExtend, out RailwayLineData line,
                    out BranchService.ExtendKind kind, out long price, out string reason);
                mainText = price > 0 ? Loc.T("branch.build", price) : Loc.T("branch.extend_free_btn");
                mainEnabled = can;
                extra = DescribeExtend(train, line, kind, price) +
                        (can || reason == null ? "" : "\n<color=#ff6060>" + reason + "</color>");
            }
            else
            {
                bool canSend = root.Trains.CanStartTrip(train, plan, out string reason);
                mainText = Loc.T("route.send");
                mainEnabled = canSend;
                if (!canSend && plan.Count >= 2 && reason != null
                    && root.Fuel.HasFuelFor(train, root.Trains.GetTripFuel(train, plan)))
                    extra = "<color=#ff6060>" + Loc.T("route.cant_send", reason) + "</color>";
            }

            if (sendButton != null) sendButton.interactable = mainEnabled;
            if (sendLabel != null && mainText != lastSendText)
            {
                lastSendText = mainText;
                sendLabel.text = mainText;
            }
            if (clearButton != null) clearButton.interactable = root.Branches.CanReset(train);
            if (planText != null)
            {
                string text = BuildText(train);
                if (!string.IsNullOrEmpty(extra)) text += "\n" + extra;
                planText.text = text;
            }
        }

        private void UpdateHighlights(TrainInstance train)
        {
            Color branchColor = root.Branches.GetColor(train);
            foreach (StationView station in map.Stations)
            {
                CityData city = station.city;
                Color color = StationView.NormalColor;
                if (city.cityId == train.currentCityId) color = TrainCityColor;
                else if (city == pendingExtend) color = PendingColor;
                else if (plan.Contains(city)) color = PathColor;
                else if (root.Branches.Contains(train, city.cityId)) color = branchColor;
                else if (IsEndNeighbour(train, city) && root.Network.IsCityAccessible(city)) color = ExtendColor;
                else if (!root.Network.IsCityAccessible(city)) color = MapNetworkView.LockedStationColor;
                station.SetHighlight(color);
            }
        }

        private string DescribeExtend(TrainInstance train, RailwayLineData line, BranchService.ExtendKind kind, long price)
        {
            if (line == null || pendingExtend == null) return "";
            string from = line.cityA == pendingExtend ? CityName(line.cityB) : CityName(line.cityA);
            string what = kind switch
            {
                BranchService.ExtendKind.BuildRoad => Loc.T("branch.kind_road", price),
                BranchService.ExtendKind.NewTrack => Loc.T("branch.kind_track", price, root.Network.GetTrackCount(line) + 1),
                _ => Loc.T("branch.kind_free")
            };
            return Loc.T("branch.extend_to", from, pendingExtend.Name, line.distance) + " · " + what;
        }

        private string BuildText(TrainInstance train)
        {
            string hex = root.Branches.GetColorHex(train);
            string who = Loc.T("route.for", root.Trains.GetDisplayName(train), train.instanceId);
            string branch = $"<color={hex}>■</color> " + Loc.T("branch.label", root.Branches.Describe(train));

            if (plan.Count < 2)
                return who + "\n" + branch + "\n" + Loc.T("branch.hint_extend");

            var ids = new List<string>(plan.Count);
            foreach (CityData c in plan) ids.Add(c.cityId);

            float distance = root.Trains.GetTripDistance(plan);
            float seconds = root.Trains.GetTripSeconds(train, plan);
            float need = root.Trains.GetTripFuel(train, plan);
            string fuelText = root.Fuel.HasFuelFor(train, need)
                ? Loc.T("route.fuel_ok", need, train.fuel)
                : "<color=#ff6060>" + Loc.T("route.fuel_short", need, train.fuel) + "</color>";
            float electric = root.Trains.GetElectrifiedDistance(plan);
            TrainData model = root.Trains.GetModel(train);
            string electricText = electric > 0f
                ? (model != null && model.isElectric
                    ? " · " + Loc.T("route.electric_yes", electric)
                    : " · " + Loc.T("route.electric_no", electric))
                : "";
            return $"{who}: {root.Trains.DescribeStops(ids)}\n" + branch + "\n" +
                   Loc.T("route.summary", distance, seconds, fuelText, root.Fuel.GetPushFuel(train)) +
                   electricText;
        }

        private static string CityName(CityData city) => city != null ? city.Name : "?";
    }
}
