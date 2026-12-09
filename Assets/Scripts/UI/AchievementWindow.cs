using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Окно достижений (пакет 6, Ф-6): вкладки Логистика / Сеть / Поезда / Мир / Сюжет, на вкладке — число наград,
    /// которые ждут «Забрать». Карточка: название, ступени (●), описание текущей цели, полоска прогресса, награда.
    /// «Мир» — чудеса света из cityLandmarks: ещё не увиденные — «? ? ?» с подсказкой, через какой город проехать.
    /// </summary>
    public class AchievementWindow : MonoBehaviour
    {
        public GameRoot root;
        public RectTransform listContainer;
        public ListRow rowTemplate;
        public Button[] tabButtons;
        public TMP_Text[] tabLabels;

        private static readonly string[] TabKeys = { "ach.tab_logistics", "ach.tab_network", "ach.tab_trains", "ach.tab_world", "ach.tab_story" };
        private static readonly Color TabOn = new Color(1f, 0.82f, 0.25f);
        private static readonly Color TabOff = new Color(0.75f, 0.78f, 0.85f);
        private const int BarCells = 10;

        private readonly List<ListRow> rows = new List<ListRow>();
        private int tab;
        private string signature;
        private float nextRefresh;

        private void Awake()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            if (tabButtons != null)
                for (int i = 0; i < tabButtons.Length; i++)
                {
                    int index = i;
                    if (tabButtons[i] != null) tabButtons[i].onClick.AddListener(() => SelectTab(index));
                }
        }

        private void OnEnable() { signature = null; }

        public void SelectTab(int index)
        {
            tab = Mathf.Clamp(index, 0, TabKeys.Length - 1);
            signature = null;
        }

        /// <summary>Открыть на вкладке группы (по нажатию на баннер).</summary>
        public void Open(AchievementGroup group)
        {
            SelectTab((int)group);
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (root == null || !root.IsReady || root.Achievements == null) return;
            if (signature != null && Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.5f;

            var sb = new StringBuilder();
            sb.Append(Loc.Current).Append('|').Append(DevMode.Enabled).Append('|').Append(tab).Append('|').Append(root.State.claimedAchievementIds.Count);
            foreach (AchievementCard c in root.Achievements.Cards)
                if ((int)c.group == tab) sb.Append(',').Append(root.Achievements.GetValue(c));
            for (int g = 0; g < TabKeys.Length; g++) sb.Append('|').Append(root.Achievements.ReadyCount((AchievementGroup)g));
            string sig = sb.ToString();
            if (sig == signature) return;
            signature = sig;
            Rebuild();
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows) if (r != null) Destroy(r.gameObject);
            rows.Clear();

            if (tabLabels != null)
                for (int i = 0; i < tabLabels.Length && i < TabKeys.Length; i++)
                {
                    if (tabLabels[i] == null) continue;
                    int ready = root.Achievements.ReadyCount((AchievementGroup)i);
                    tabLabels[i].text = Loc.T(TabKeys[i]) + (ready > 0 ? $" <color=#ff5050>({ready})</color>" : "");
                }
            if (tabButtons != null)
                for (int i = 0; i < tabButtons.Length; i++)
                    if (tabButtons[i] != null && tabButtons[i].image != null)
                        tabButtons[i].image.color = i == tab ? TabOn : TabOff;

            AchievementService a = root.Achievements;
            int shown = 0, done = 0;
            foreach (AchievementCard card in a.Cards)
            {
                if ((int)card.group != tab) continue;
                shown++;
                if (a.CurrentStep(card) == null) done++;
            }
            AddRow(Loc.T("ach.progress", done, shown));
            if (DevMode.Enabled)
                AddRow("<color=#ff66cc>DEV</color>", "DEV: чудо +1", () => root.Achievements.DevReachNext());

            // Сначала карточки с наградой, потом в процессе, в конце завершённые
            var ordered = new List<AchievementCard>();
            foreach (AchievementCard card in a.Cards) if ((int)card.group == tab) ordered.Add(card);
            ordered.Sort((x, y) => Rank(x).CompareTo(Rank(y)));
            foreach (AchievementCard card in ordered) AddCard(card);
        }

        private int Rank(AchievementCard card)
        {
            AchievementStep s = root.Achievements.CurrentStep(card);
            if (s == null) return 2;
            return root.Achievements.IsReady(s) ? 0 : 1;
        }

        private void AddCard(AchievementCard card)
        {
            AchievementService a = root.Achievements;
            AchievementStep step = a.CurrentStep(card);
            long value = a.GetValue(card);
            string stars = Stars(card);

            // Чудо света, через которое ещё не проезжали, — «силуэтом»
            if (card.IsLandmark && value <= 0)
            {
                CityData city = root.Database.GetCity(card.landmark.cityId);
                AddRow($"<color=#8a8f99><b>? ? ?</b></color>\n  <color=#8a8f99>{Loc.T("ach.landmark.hidden", city != null ? city.Name : card.landmark.cityId)}" +
                       $" · {Loc.T("ach.reward", a.DescribeReward(step))}</color>");
                return;
            }

            if (step == null)
            {
                AddRow($"<color=#6fdc6f><b>{a.GetName(card)}</b></color> {stars}\n  <color=#a0a0a0>{Loc.T("ach.all_done")}</color>");
                return;
            }

            long shown = System.Math.Min(value, step.target);
            int filled = step.target > 0 ? Mathf.Clamp(Mathf.FloorToInt(BarCells * (float)shown / step.target), 0, BarCells) : BarCells;
            string bar = "<color=#ffd24a>" + new string('■', filled) + "</color><color=#555b66>" + new string('■', BarCells - filled) + "</color>";
            string text = $"<b>{a.GetName(card)}</b> {stars}\n  {a.GetDescription(card, step)}\n  {bar} " +
                          $"{AchievementService.FormatNumber(shown)}/{AchievementService.FormatNumber(step.target)} · " +
                          Loc.T("ach.reward", a.DescribeReward(step));
            bool ready = a.IsReady(step);
            AchievementStep captured = step;
            ListRow row = AddRow(text, ready ? Loc.T("ach.claim") : null, () => a.Claim(captured));
            if (ready && row.button != null && row.button.image != null) row.button.image.color = new Color(1f, 0.82f, 0.29f);
        }

        /// <summary>«●●○» (серым — не забранные): сколько ступеней забрано из всех (у одноступенчатых — пусто).</summary>
        private string Stars(AchievementCard card)
        {
            if (card.steps.Count < 2) return "";
            int got = root.Achievements.ClaimedSteps(card);
            return "<color=#ffd24a>" + new string('●', got) + "</color><color=#555b66>" + new string('●', card.steps.Count - got) + "</color>";
        }

        private ListRow AddRow(string text, string buttonText = null, UnityEngine.Events.UnityAction onClick = null)
        {
            ListRow row = Instantiate(rowTemplate, listContainer);
            row.gameObject.SetActive(true);
            row.Set(text, buttonText, onClick);
            if (row.button != null && row.button.image != null) row.button.image.color = Color.white;
            rows.Add(row);
            return row;
        }
    }
}
