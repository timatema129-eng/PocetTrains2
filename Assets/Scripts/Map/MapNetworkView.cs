using UnityEngine;
using TrainManager.Core;
using TrainManager.UI;

namespace TrainManager.Map
{
    /// <summary>
    /// Раскраска сети на карте: участки красят ветки поездов (цвет ветки; несколько веток — параллельные полосы),
    /// купленная дорога без веток серая, некупленная тусклая;
    /// станции закрытых регионов серые. Пока идёт составление маршрута, станции красит RoutePlanner.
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

            // Участок красят ветки поездов, которые по нему проходят (несколько веток — параллельные полосы)
            foreach (LineView view in lines)
            {
                branchColors.Clear();
                foreach (TrainInstance train in root.Branches.GetTrainsOnLine(view.line))
                    branchColors.Add(root.Branches.GetColor(train));
                view.ApplyBranches(root.Network.IsLineOwned(view.line), branchColors, root.Network.IsElectrified(view.line));
            }

            if (planner != null && planner.IsPlanning) return;

            foreach (StationView station in map.Stations)
                station.SetHighlight(root.Network.IsCityAccessible(station.city)
                    ? StationView.NormalColor
                    : LockedStationColor);
        }
    }
}
