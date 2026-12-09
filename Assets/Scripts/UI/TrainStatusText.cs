using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using TrainManager.Map;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Trains;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Текст со статусом выбранного поезда (верхняя панель): цвет, «Стандарт №2», состояние.
    /// Нажатие — карта плавно едет к этому поезду.
    /// </summary>
    public class TrainStatusText : MonoBehaviour, IPointerClickHandler
    {
        public GameRoot root;
        public TMP_Text text;

        public TrainSelection selection;
        [Tooltip("Карта: по нажатию на текст едет к выбранному поезду")]
        public MapNavigator navigator;
        [Tooltip("По нажатию на текст открывается окно выбранного поезда")]
        public TrainWindow trainWindow;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (selection == null) return;
            if (navigator != null) navigator.FlyToTrain(selection.Selected);
            if (trainWindow != null) trainWindow.Open(selection.Selected);
        }

        private float nextRefresh;

        private void Update()
        {
            if (root == null || text == null || !root.IsReady) return;
            // Текст меняется в десятых долях секунды — 5 раз в секунду достаточно. Каждая смена текста
            // пересобирает общий Canvas и создаёт мусор (сборщик мусора на телефоне даёт рывки).
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.2f;

            TrainInstance train = selection != null ? selection.Selected : root.Trains.GetTrainByIndex(0);
            if (train == null)
            {
                text.text = Loc.T("status.no_train");
                return;
            }

            string line;
            switch (train.state)
            {
                case TrainState.Moving:
                    root.Trains.GetPosition(train, out _, out string nextId, out _);
                    line = Loc.T("status.moving", root.Trains.DescribeStops(train.trip.stopIds),
                               root.Trains.GetTripProgress(train) * 100f, CityName(nextId),
                               root.Trains.GetSecondsLeft(train), root.Trains.GetSkipPrice(train));
                    break;
                case TrainState.Arrived:
                    line = Loc.T("status.arrived", CityName(train.currentCityId));
                    break;
                case TrainState.Stranded:
                    line = Loc.T("status.stranded");
                    break;
                case TrainState.OutOfFuel:
                    line = Loc.T("status.out_of_fuel", CityName(train.currentCityId));
                    break;
                default:
                    line = Loc.T("status.idle", CityName(train.currentCityId));
                    break;
            }

            TrainData model = root.Trains.GetModel(train);
            text.text = $"<color={root.Branches.GetColorHex(train)}>■</color> " + Loc.T("status.train", root.Trains.GetDisplayName(train), train.instanceId, TrainStats.Describe(train, model)) + "\n" +
                        Loc.T("status.details", Loc.T("train_state." + train.state),
                            root.Wagons.GetTrainUsedSlots(train), root.Wagons.GetTrainCapacity(train),
                            train.fuel, root.Fuel.GetCapacity(train),
                            train.condition, MaintenanceService.Describe(train.breakdown)) + "\n" + line;
        }

        private string CityName(string cityId)
        {
            CityData city = root.Database.GetCity(cityId);
            return city != null ? city.Name : "?";
        }
    }
}
