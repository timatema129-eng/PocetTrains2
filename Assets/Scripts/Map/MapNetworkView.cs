using UnityEngine;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.UI;

namespace TrainManager.Map
{
    /// <summary>
    /// Раскраска сети на карте: участки красят ветки поездов (цвет ветки; несколько веток — параллельные полосы),
    /// купленная дорога без веток серая, некупленная тусклая;
    /// станции закрытых регионов серые. Пока идёт составление маршрута, станции красит RoutePlanner.
    /// Видимость (07.12): на карте только города и пути открытых регионов. Из закрытых видны лишь «пограничные»
    /// города материка, который можно открыть следующим (связаны дорогой с открытым городом), и дороги к ним —
    /// серыми, чтобы было куда нажать и купить регион. Остальные закрытые регионы спрятаны целиком.
    /// </summary>
    public class MapNetworkView : MonoBehaviour
    {
        public GameRoot root;
        public MapView map;
        public RoutePlanner planner;

        public static readonly Color LockedStationColor = new Color(0.45f, 0.45f, 0.5f);

        private LineView[] lines;
        private readonly System.Collections.Generic.List<Color> branchColors = new System.Collections.Generic.List<Color>();
        private float nextRefresh;
        private float lastZoom = -1f;
        private int visibilityKey = -1;
        private GameState visibilityState;
        private readonly System.Collections.Generic.HashSet<string> visibleCities = new System.Collections.Generic.HashSet<string>();

        /// <summary>Все линии на карте.</summary>
        public LineView[] Lines => lines ??= GetComponentsInChildren<LineView>(true);

        private void Start()
        {
            lines ??= GetComponentsInChildren<LineView>(true);
        }

        private void LateUpdate()
        {
            // Полоса нажатия по линии держит удобную для пальца ширину на экране при любом масштабе
            float zoom = transform.localScale.x;
            if (lines == null || Mathf.Abs(zoom - lastZoom) < 0.001f) return;
            lastZoom = zoom;
            foreach (LineView view in lines)
                if (view != null) view.SetZoom(zoom);
        }

        private void Update()
        {
            if (root == null || !root.IsReady || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.25f;

            RefreshVisibility();

            // Участок красят ветки поездов, которые по нему проходят (несколько веток — параллельные полосы)
            foreach (LineView view in lines)
            {
                if (!view.gameObject.activeSelf) continue;
                branchColors.Clear();
                foreach (TrainInstance train in root.Branches.GetTrainsOnLine(view.line))
                    branchColors.Add(root.Branches.GetColor(train));
                view.ApplyBranches(root.Network.IsLineOwned(view.line), branchColors, root.Network.IsElectrified(view.line));
            }

            if (planner != null && planner.IsPlanning) return;

            foreach (StationView station in map.Stations)
                if (station.gameObject.activeSelf) station.SetHighlight(root.Network.IsCityAccessible(station.city)
                    ? StationView.NormalColor
                    : LockedStationColor);
        }

        // ================= Видимость открытых регионов =================

        /// <summary>Пересчитать, какие города и дороги видны. Только когда изменился список открытых регионов.</summary>
        private void RefreshVisibility()
        {
            int key = root.State.unlockedRegionIds.Count;
            if (key == visibilityKey && ReferenceEquals(root.State, visibilityState)) return;
            visibilityKey = key;
            visibilityState = root.State;

            NetworkService net = root.Network;
            visibleCities.Clear();
            foreach (StationView station in map.Stations)
            {
                CityData city = station.city;
                if (net.IsCityAccessible(city)) { visibleCities.Add(city.cityId); continue; }
                // Закрытый город виден, только если его материк можно открыть сейчас и до него есть дорога из открытого города
                if (net.GetOrderBlocker(city.region) != null) continue;
                foreach (RailwayLineData line in root.Database.GetLines(city))
                {
                    CityData other = line.cityA == city ? line.cityB : line.cityA;
                    if (net.IsCityAccessible(other)) { visibleCities.Add(city.cityId); break; }
                }
            }

            foreach (StationView station in map.Stations)
                station.SetVisible(visibleCities.Contains(station.city.cityId));

            // Дорога видна, если видны оба её города и хотя бы один открыт (между двумя закрытыми — не видна)
            foreach (LineView view in Lines)
            {
                RailwayLineData line = view.line;
                bool visible = line != null && line.cityA != null && line.cityB != null &&
                               visibleCities.Contains(line.cityA.cityId) && visibleCities.Contains(line.cityB.cityId) &&
                               (net.IsCityAccessible(line.cityA) || net.IsCityAccessible(line.cityB));
                view.SetVisible(visible);
            }
        }
    }
}
