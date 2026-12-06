using UnityEngine;
using TrainManager.Map;

namespace TrainManager.UI
{
    /// <summary>
    /// Куда идёт нажатие на карте:
    /// • станция — в режиме маршрута в RoutePlanner, иначе открывается окно станции;
    /// • дорога — окно дороги (покупка, пути, цвет, ток). Пока составляется маршрут, нажатия на дороги не мешают.
    /// Висит на всегда активном объекте (карте), потому что окна и панель маршрута бывают скрыты.
    /// </summary>
    public class MapInteraction : MonoBehaviour
    {
        public MapView map;
        public RoutePlanner planner;
        public StationWindow stationWindow;
        [Tooltip("Окно дороги (открывается нажатием на линию)")]
        public LineWindow lineWindow;
        [Tooltip("Сеть на карте — откуда брать линии")]
        public MapNetworkView network;

        private void Start()
        {
            if (map != null)
                foreach (StationView station in map.Stations)
                    station.Clicked += OnStationClicked;

            if (network != null)
                foreach (LineView line in network.Lines)
                    line.Clicked += OnLineClicked;
        }

        private void OnStationClicked(StationView station)
        {
            if (planner != null && planner.IsPlanning)
                planner.OnStationClicked(station);
            else if (stationWindow != null)
                stationWindow.Open(station.city);
        }

        private void OnLineClicked(LineView line)
        {
            if (planner != null && planner.IsPlanning) return;
            if (lineWindow != null) lineWindow.Open(line);
        }
    }
}
