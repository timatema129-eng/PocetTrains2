using System.Collections.Generic;
using System.Text;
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
    /// Окно «Задания» с тремя вкладками (пакет 5, Ф-5):
    /// - Сюжет: глава сейчас и следующая, метро, кампании регионов (→ легендарный поезд), разговоры персонажей (перечитать);
    /// - Побочные: задания без срока, маглев-боксы регионов, достижения (уйдут в свою таблицу в пакете 6);
    /// - Ивенты: задания с таймером и боксы в городах.
    /// На вкладках — счётчики. «Показать» наводит карту на город задания и открывает окно станции.
    /// </summary>
    public class QuestWindow : MonoBehaviour
    {
        public GameRoot root;
        public Button toggleButton;
        public RectTransform listContainer;
        public ListRow rowTemplate;
        public MapNavigator navigator;
        public StationWindow stationWindow;
        [Tooltip("Кнопки вкладок: Сюжет, Побочные, Ивенты")]
        public Button[] tabButtons;
        public TMP_Text[] tabLabels;

        public const int TabStory = 0, TabSide = 1, TabTimed = 2;
        private static readonly string[] TabKeys = { "quests.tab_story", "quests.tab_side", "quests.tab_timed" };
        private static readonly Color TabOn = new Color(1f, 0.82f, 0.25f);
        private static readonly Color TabOff = new Color(0.75f, 0.78f, 0.85f);
        private int tab = TabTimed;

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
            if (tabButtons != null)
                for (int i = 0; i < tabButtons.Length; i++)
                {
                    int index = i;
                    if (tabButtons[i] != null) tabButtons[i].onClick.AddListener(() => SelectTab(index));
                }
        }

        public void SelectTab(int index)
        {
            tab = Mathf.Clamp(index, 0, 2);
            signature = null;
        }

        /// <summary>Счётчики вкладок (и значок на кнопке «Задания», QuestBadge).</summary>
        public static void Count(GameRoot root, out int story, out int side, out int timed)
        {
            story = side = timed = 0;
            if (root == null || !root.IsReady) return;
            foreach (RegionData region in root.Database.regions)
            {
                if (region == null || !root.Network.IsRegionUnlocked(region)) continue;
                RegionProgress p = root.BoxDrops.GetProgress(region.regionId);
                if (root.Database.GetCampaign(region.regionId) != null && (p == null || !p.campaignDone)) story++;
            }
            side = root.Quests.Count(QuestCategory.Side);
            timed = root.Quests.Count(QuestCategory.Timed) + root.BoxDrops.Drops.Count;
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
            sb.Append('|').Append(root.State.unlockedRegionIds.Count).Append('|').Append(tab)
              .Append('|').Append(root.State.seenDialogues != null ? root.State.seenDialogues.Count : 0);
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

            Count(root, out int story, out int side, out int timed);
            int[] counts = { story, side, timed };
            if (tabLabels != null)
                for (int i = 0; i < tabLabels.Length && i < TabKeys.Length; i++)
                    if (tabLabels[i] != null)
                        tabLabels[i].text = Loc.T(TabKeys[i]) + (counts[i] > 0 ? $" ({counts[i]})" : "");
            if (tabButtons != null)
                for (int i = 0; i < tabButtons.Length; i++)
                    if (tabButtons[i] != null && tabButtons[i].image != null)
                        tabButtons[i].image.color = i == tab ? TabOn : TabOff;

            if (tab == TabStory) BuildStory();
            else if (tab == TabSide) BuildSide();
            else BuildTimed();
        }

        // ---- Сюжет: главы, метро, кампании регионов, разговоры ----
        private void BuildStory()
        {
            AddRow(Loc.T("quests.chapter_header"), null);
            ContinentStep current = null, next = null;
            foreach (ContinentStep step in root.Database.continentOrder)
            {
                if (step == null) continue;
                if (root.State.unlockedRegionIds.Contains(step.regionId)) current = step;
                else if (next == null) next = step;
            }
            if (current != null) AddRow("  " + Loc.T("quests.chapter_now", current.ChapterName), null);
            if (next != null)
                AddRow("  " + Loc.T("quests.chapter_next", next.ChapterName, next.RewardText), null);

            CityData firstMetro = root.Database.GetCity(root.Database.metroFirstCityId);
            if (firstMetro != null && root.Metro.IsMetroCity(firstMetro))
                AddRow("  " + (root.Metro.CanHaveMetro(firstMetro)
                    ? Loc.T("quests.metro_open", firstMetro.Name)
                    : Loc.T("station.metro_button") + ": " + root.Metro.LockHint(firstMetro)), null);

            AddRow(Loc.T("quests.campaigns_header"), null);
            int campaigns = 0;
            foreach (RegionData region in root.Database.regions)
            {
                if (region == null || !root.Network.IsRegionUnlocked(region)) continue;
                RegionProgress p = root.BoxDrops.GetProgress(region.regionId);
                if (root.Database.GetCampaign(region.regionId) == null || (p != null && p.campaignDone)) continue;
                AddRow("  " + RegionWorkText(region), null);
                campaigns++;
            }
            if (campaigns == 0) AddRow("  " + Loc.T("quests.none_story"), null);

            if (root.State.seenDialogues != null && root.State.seenDialogues.Count > 0)
            {
                AddRow(Loc.T("quests.talks_header"), null);
                foreach (string id in root.State.seenDialogues)
                {
                    DialogueData d = Dialogues.Get(id);
                    if (d == null) continue;
                    string dialogueId = id;
                    ListRow row = AddRow("  " + Loc.T(d.speakerKey) + ": " + Loc.T("dialogue." + id + ".title"), null);
                    row.Set(row.label.text, Loc.T("quests.replay"), () => root.Story.Replay(dialogueId));
                }
            }
        }

        // ---- Побочные: без срока, маглев-боксы, достижения ----
        private void BuildSide()
        {
            AddRow(Loc.T("quests.side_header"), null);
            int n = 0;
            foreach (QuestInstance q in root.Quests.Active)
            {
                if (root.Quests.GetCategory(q) != QuestCategory.Side) continue;
                string cityId = q.cityId;
                ListRow row = AddRow(QuestText(q), q);
                row.Set(QuestText(q), Loc.T("common.show"), () => Show(cityId));
                n++;
            }
            if (n == 0) AddRow("  " + Loc.T("quests.none"), null);

            AddRow(Loc.T("region_work.header"), null);
            foreach (RegionData region in root.Database.regions)
            {
                if (region == null || !root.Network.IsRegionUnlocked(region)) continue;
                RegionProgress p = root.BoxDrops.GetProgress(region.regionId);
                if (root.Database.GetCampaign(region.regionId) != null && (p == null || !p.campaignDone)) continue; // кампания — во вкладке «Сюжет»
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

        // ---- Ивенты: задания с таймером и боксы в городах ----
        private void BuildTimed()
        {
            AddRow(Loc.T("quests.header"), null);
            int n = 0;
            foreach (QuestInstance q in root.Quests.Active)
            {
                if (root.Quests.GetCategory(q) != QuestCategory.Timed) continue;
                string cityId = q.cityId;
                ListRow row = AddRow(QuestText(q), q);
                row.Set(QuestText(q), Loc.T("common.show"), () => Show(cityId));
                n++;
            }
            if (n == 0) AddRow("  " + Loc.T("quests.none"), null);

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
            string when = QuestService.HasDeadline(q)
                ? Loc.T("quests.time_left", $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}", root.Quests.DescribeReward(q))
                : Loc.T("quests.no_deadline", root.Quests.DescribeReward(q));
            return $"  <color=#ffd24a>!</color> {root.Quests.Describe(q)}\n  " + when;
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
