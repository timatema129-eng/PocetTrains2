using System.Collections.Generic;
using System.Text;
using UnityEngine;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Окно «Регионы» (08.12): список материков по очереди открытия и кнопка «Открыть» у следующего.
    /// Закрытые регионы на карте не видны (MapNetworkView), поэтому купить регион можно только здесь.
    /// Открывается кнопкой «Регионы» нижней панели.
    /// </summary>
    public class RegionWindow : MonoBehaviour
    {
        public GameRoot root;
        public RectTransform listContainer;
        public ListRow rowTemplate;

        private readonly List<ListRow> rows = new List<ListRow>();
        private string signature;

        // Окно создаётся скрытым (сборщик сцены); Awake срабатывает при первом открытии
        private void Awake()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
        }

        private void OnEnable() { signature = null; }

        private void Update()
        {
            if (root == null || !root.IsReady) return;

            var sb = new StringBuilder();
            sb.Append(Loc.Current).Append('|').Append(root.State.unlockedRegionIds.Count)
              .Append('|').Append(root.State.grantedFeatures != null ? root.State.grantedFeatures.Count : 0);
            string sig = sb.ToString();
            if (sig != signature)
            {
                signature = sig;
                Rebuild();
            }

            // Хватает ли монет — меняется каждую секунду, поэтому кнопки проверяются без пересборки
            foreach (ListRow row in rows)
                if (row != null && row.region != null && row.button != null)
                    row.button.interactable = root.Network.CanUnlockRegion(row.region, out _);
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();

            AddRow(Loc.T("regions.header"));

            // Сначала материки по очереди, потом регионы вне очереди (если такие есть в карте)
            var shown = new HashSet<string>();
            if (root.Database.continentOrder != null)
                foreach (ContinentStep step in root.Database.continentOrder)
                {
                    RegionData region = step != null ? root.Database.GetRegion(step.regionId) : null;
                    if (region == null || !shown.Add(region.regionId)) continue;
                    AddRegion(region, step);
                }
            foreach (RegionData region in root.Database.regions)
                if (region != null && shown.Add(region.regionId))
                    AddRegion(region, null);
        }

        private void AddRegion(RegionData region, ContinentStep step)
        {
            string name = step != null && !string.IsNullOrEmpty(step.ChapterName) ? step.ChapterName : region.Name;
            string text = $"<b>{name}</b>";
            if (step != null && !string.IsNullOrEmpty(step.RewardText))
                text += "\n<size=85%>" + Loc.T("station.region_gives", step.RewardText) + "</size>";

            if (root.Network.IsRegionUnlocked(region))
            {
                AddRow(text + "\n<color=#8fe08f>" + Loc.T("regions.opened") + "</color>");
                return;
            }

            RegionData blocker = root.Network.GetOrderBlocker(region);
            if (blocker != null)
            {
                AddRow(text + "\n<color=#ff8080>" + Loc.T("region.open_first", blocker.Name) + "</color>");
                return;
            }
            if (!root.Network.CanUnlockRegion(region, out string why) && why == Loc.T("region.story_locked"))
                text += $"\n<color=#ff8080>{why}</color>";

            RegionData captured = region;
            ListRow row = AddRow(text, Loc.T("station.unlock", region.priceCoins),
                () => root.Network.TryUnlockRegion(captured));
            row.region = region;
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
