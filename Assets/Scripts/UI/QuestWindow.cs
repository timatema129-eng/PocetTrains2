using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Map;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Окно «Задания»: активные задания-события (с таймером и наградой), боксы в городах,
    /// работа в регионах (кампания → легендарный поезд, маглев-боксы) и достижения с прогрессом.
    /// «Показать» наводит карту на город задания и открывает окно станции.
    /// </summary>
    public class QuestWindow : MonoBehaviour
    {
        public GameRoot root;
        public Button toggleButton;
        public RectTransform listContainer;
        public ListRow rowTemplate;
        public MapNavigator navigator;
        public StationWindow stationWindow;

        private readonly List<ListRow> rows = new List<ListRow>();
        private readonly List<QuestInstance> rowQuests = new List<QuestInstance>();
        private readonly List<BoxDrop> rowDrops = new List<BoxDrop>();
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

            var sb = new StringBuilder();
            foreach (QuestInstance q in root.Quests.Active) sb.Append(q.questId).Append(':').Append(q.progress).Append(',');
            sb.Append('|').Append(root.State.claimedAchievementIds.Count).Append('|').Append(Loc.Current);
            foreach (BoxDrop d in root.BoxDrops.Drops) sb.Append('|').Append(d.dropId).Append(':').Append(d.progress);
            foreach (RegionProgress p in root.State.regionProgress)
                sb.Append('|').Append(p.regionId).Append(':').Append(p.campaignProgress).Append(':').Append(p.wagonsSinceMaglevBox);
            sb.Append('|').Append(root.State.unlockedRegionIds.Count);
            string sig = sb.ToString();
            if (sig != signature)
            {
                signature = sig;
                Rebuild();
            }

            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 1f;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].label == null) continue;
                if (rowQuests[i] != null) rows[i].label.text = QuestText(rowQuests[i]);
                else if (rowDrops[i] != null) rows[i].label.text = DropText(rowDrops[i]);
            }
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();
            rowQuests.Clear();
            rowDrops.Clear();

            AddRow(Loc.T("quests.header"), null);
            if (root.Quests.Active.Count == 0) AddRow("  " + Loc.T("quests.none"), null);
            foreach (QuestInstance q in root.Quests.Active)
            {
                string cityId = q.cityId;
                ListRow row = AddRow(QuestText(q), q);
                row.Set(QuestText(q), Loc.T("common.show"), () => Show(cityId));
            }

            // ---- Боксы в городах ----
            AddRow(Loc.T("drop.header"), null);
            if (root.BoxDrops.Drops.Count == 0) AddRow("  " + Loc.T("drop.none"), null);
            foreach (BoxDrop d in root.BoxDrops.Drops)
            {
                string cityId = d.cityId;
                ListRow row = AddRow(DropText(d), null, d);
                row.Set(DropText(d), Loc.T("common.show"), () => Show(cityId));
                BoxConfig box = root.BoxDrops.GetBox(d);
                if (box != null) row.SetIcon(box.icon);
            }

            // ---- Работа в регионах ----
            AddRow(Loc.T("region_work.header"), null);
            foreach (RegionData region in root.Database.regions)
            {
                if (region == null || !root.Network.IsRegionUnlocked(region)) continue;
                AddRow("  " + RegionWorkText(region), null);
            }

            AddRow(Loc.T("quests.achievements_header"), null);
            foreach (AchievementData a in root.Database.achievements)
            {
                if (a == null) continue;
                bool done = root.Achievements.IsClaimed(a);
                long value = System.Math.Min(root.Achievements.GetValue(a.stat), a.target);
                AddRow(done
                    ? $"  <color=#6fdc6f>✓ {a.Name}</color> · {root.Achievements.DescribeReward(a)}"
                    : "  " + Loc.T("quests.achievement_row", a.Name, value, a.target, root.Achievements.DescribeReward(a)), null);
            }
        }

        private string DropText(BoxDrop d) => "  <color=#7fd0ff>■</color> " + root.BoxDrops.Describe(d);

        /// <summary>«Африка · Помоги Африке: довези лекарства 37/100 → легендарный поезд» или «… до маглев-бокса 12/50».</summary>
        private string RegionWorkText(RegionData region)
        {
            RegionProgress p = root.BoxDrops.GetProgress(region.regionId);
            RegionCampaign c = root.Database.GetCampaign(region.regionId);
            int maglevEvery = root.Database.maglevBoxEveryWagons;
            if (c != null && (p == null || !p.campaignDone))
            {
                TrainData reward = root.BoxDrops.GetCampaignTrain(c);
                return Loc.T("region_work.campaign", region.Name, c.Name, p != null ? p.campaignProgress : 0, c.wagonsRequired,
                    reward != null ? reward.Name : "—");
            }
            return Loc.T("region_work.maglev", region.Name, p != null ? p.wagonsSinceMaglevBox : 0, maglevEvery,
                p != null ? p.maglevBoxesEarned : 0);
        }

        private string QuestText(QuestInstance q)
        {
            int s = Mathf.CeilToInt(root.Quests.GetSecondsLeft(q));
            return $"  <color=#ffd24a>!</color> {root.Quests.Describe(q)}\n" +
                   "  " + Loc.T("quests.time_left", $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}", root.Quests.DescribeReward(q));
        }

        private void Show(string cityId)
        {
            CityData city = root.Database.GetCity(cityId);
            if (city == null) return;
            if (navigator != null) navigator.CenterOn(city.mapPosition);
            if (stationWindow != null) stationWindow.Open(city);
            gameObject.SetActive(false);
        }

        private ListRow AddRow(string text, QuestInstance quest, BoxDrop drop = null)
        {
            ListRow row = Instantiate(rowTemplate, listContainer);
            row.gameObject.SetActive(true);
            row.Set(text);
            rows.Add(row);
            rowQuests.Add(quest);
            rowDrops.Add(drop);
            return row;
        }
    }
}
