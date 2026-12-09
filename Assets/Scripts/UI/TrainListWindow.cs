using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Map;
using TrainManager.Trains;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Список всех поездов игрока: где каждый и что делает. «Показать» — выбрать поезд,
    /// навести на него карту и (если он стоит) открыть окно его станции.
    /// «Разобрать» — разобрать поезд в лом (только стоящий, без вагонов, не последний).
    /// Открывается кнопкой «Поезда».
    /// </summary>
    public class TrainListWindow : MonoBehaviour
    {
        public GameRoot root;
        public TrainSelection selection;
        public MapNavigator navigator;
        public StationWindow stationWindow;
        [Tooltip("Окно поезда (пакет 4): «Поезд» в строке открывает его")]
        public TrainWindow trainWindow;
        public Button toggleButton;
        public RectTransform listContainer;
        public ListRow rowTemplate;

        private readonly List<ListRow> rows = new List<ListRow>();
        private readonly List<string> rowTrainIds = new List<string>();
        private string signature;
        private float nextRefresh;

        // Окно создаётся скрытым (сборщик сцены); Awake срабатывает при первом открытии
        private void Awake()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            if (toggleButton != null) toggleButton.onClick.AddListener(Toggle);
        }

        // Открыто кнопкой нижней панели — перестроить список
        private void OnEnable() { signature = null; }

        public void Toggle()
        {
            gameObject.SetActive(!gameObject.activeSelf);
            signature = null;
        }

        private void Update()
        {
            if (root == null || !root.IsReady) return;
            // Подпись списка (строка из всех поездов) раньше строилась каждый кадр — при 40 поездах это мусор
            // в памяти на каждом кадре. Теперь — 2 раза в секунду, этого хватает, чтобы заметить новый поезд.
            if (signature != null && Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.5f;

            var sb = new StringBuilder();
            foreach (TrainInstance t in root.State.trains) sb.Append(t.instanceId).Append(':').Append(t.state == TrainState.Stranded).Append(t.IsMoving).Append(t.inDepot).Append(',');
            string sig = sb.ToString();
            if (sig != signature)
            {
                signature = sig;
                Rebuild();
            }

            for (int i = 0; i < rows.Count; i++)
            {
                TrainInstance train = root.State.FindTrain(rowTrainIds[i]);
                if (train != null && rows[i].label != null) rows[i].label.text = Describe(train);
                if (train != null && rows[i].button2 != null)
                {
                    if (train.IsMoving)
                    {
                        rows[i].button2.interactable = root.Trains.CanSkipTrip(train, out _);
                        if (rows[i].button2Label != null) rows[i].button2Label.text = SkipLabel(train);
                    }
                    else
                        rows[i].button2.interactable = train.state == TrainState.Stranded
                            ? root.Maintenance.CanTow(train, out _)
                            : root.Parts.CanDisassemble(train, out _);
                }
            }
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();
            rowTrainIds.Clear();

            foreach (TrainInstance train in root.State.trains)
            {
                string id = train.instanceId;
                ListRow row = Instantiate(rowTemplate, listContainer);
                row.gameObject.SetActive(true);
                row.Set(Describe(train), Loc.T(trainWindow != null ? "trains.open_train" : "common.show"), () => Show(id));
                if (train.IsMoving)
                {
                    // Мгновенно доехать за доллары (1 $ за минуту пути)
                    row.SetSecond(SkipLabel(train), () => root.Trains.TrySkipTrip(root.State.FindTrain(id)));
                    if (row.button2Label != null)
                    {
                        row.button2Label.enableAutoSizing = true;
                        row.button2Label.fontSizeMin = 12f;
                        row.button2Label.fontSizeMax = 20f;
                    }
                }
                else if (train.state == TrainState.Stranded)
                    row.SetSecond(Loc.T("trains.tow", root.Maintenance.GetTowPrice(train)), () => root.Maintenance.TryTow(root.State.FindTrain(id)));
                else
                    row.SetSecond(Loc.T("trains.disassemble"), () => root.Parts.TryDisassemble(root.State.FindTrain(id)));
                rows.Add(row);
                rowTrainIds.Add(id);
            }
        }

        private void Show(string trainId)
        {
            TrainInstance train = root.State.FindTrain(trainId);
            if (train == null) return;

            if (selection != null) selection.Select(train);

            root.Trains.GetPosition(train, out string fromId, out string toId, out float t);
            CityData from = root.Database.GetCity(fromId);
            CityData to = root.Database.GetCity(toId);
            if (navigator != null && from != null)
                navigator.CenterOn(to != null ? Vector2.Lerp(from.mapPosition, to.mapPosition, t) : from.mapPosition);

            if (trainWindow != null)
            {
                trainWindow.Open(train); // окно поезда; из него — на станцию
                return;
            }
            if (!train.IsMoving && train.state != TrainState.Stranded && from != null && stationWindow != null)
                stationWindow.Open(from);

            gameObject.SetActive(false);
        }

        /// <summary>Подпись кнопки мгновенного прибытия: «Сразу 3 $» (кнопка узкая).</summary>
        private string SkipLabel(TrainInstance train) => Loc.T("trains.skip_short", root.Trains.GetSkipPrice(train));

        private string Describe(TrainInstance train)
        {
            string name = $"<color={root.Branches.GetColorHex(train)}>■</color> " +
                          Loc.T("common.quoted", root.Trains.GetDisplayName(train));
            string where;
            if (train.state == TrainState.Stranded)
            {
                root.Trains.GetPosition(train, out string aId, out string bId, out _);
                CityData a = root.Database.GetCity(aId);
                CityData b = root.Database.GetCity(bId);
                where = "<color=#ff6060>" + Loc.T("trains.stranded", a != null ? a.Name : "?", b != null ? b.Name : "?") + "</color>";
            }
            else if (train.IsMoving)
            {
                root.Trains.GetPosition(train, out _, out string nextId, out _);
                CityData next = root.Database.GetCity(nextId);
                where = Loc.T("trains.moving", next != null ? next.Name : "?", root.Trains.GetTripProgress(train) * 100f);
            }
            else if (train.inDepot)
            {
                where = Loc.T("depot.in_depot");
            }
            else
            {
                CityData city = root.Database.GetCity(train.currentCityId);
                where = $"{(city != null ? city.Name : "?")}, {(train.state == TrainState.OutOfFuel ? Loc.T("train_state.OutOfFuel") : Loc.T("train_state.Idle"))}";
            }
            TrainData model = root.Trains.GetModel(train);
            return $"{name} · {TrainStats.QualityLabel(train, model)}\n{TrainStats.Describe(train, model)} · " +
                   Loc.T("trains.condition", train.condition, MaintenanceService.Describe(train.breakdown), root.Parts.GetScrapFor(train)) +
                   "\n" + where + " · " + Loc.T("trains.wagons", root.Wagons.GetTrainUsedSlots(train), root.Wagons.GetTrainCapacity(train));
        }
    }
}
