using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Окно «Боксы»: найденные боксы (открыть за доллары), детали и сборка поезда.
    /// Боксы не продаются (07.12): где их взять — подсказка вверху, боксы в городах — окно «Задания».
    /// Открывается кнопкой «Боксы».
    /// </summary>
    public class BoxWindow : MonoBehaviour
    {
        public GameRoot root;
        public Button toggleButton;
        public RectTransform listContainer;
        public ListRow rowTemplate;

        private readonly List<ListRow> rows = new List<ListRow>();
        private readonly List<BoxConfig> rowBoxes = new List<BoxConfig>();
        private readonly List<TrainData> rowModels = new List<TrainData>();
        private string signature;
        private string lastDrop;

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
            sb.Append(Loc.Current).Append('|').Append(root.Wallet.Dollars).Append('|').Append(root.Parts.Scrap).Append('|').Append(lastDrop);
            foreach (PartStack s in root.Parts.AllParts) sb.Append('|').Append(s.trainId).Append(':').Append(s.count);
            sb.Append('|').Append(root.State.wallet.boxes.Count).Append('|').Append(root.State.unlockedRegionIds.Count);
            string sig = sb.ToString();
            if (sig == signature) return;
            signature = sig;
            Rebuild();
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();

            AddRow(Loc.T("boxes.header", root.Wallet.Dollars, root.Parts.Scrap));
            int shown = 0;
            foreach (BoxConfig box in root.Database.GetAllBoxes())
            {
                int owned = root.Parts.GetOwnedBoxes(box.boxId);
                if (owned == 0) continue;
                shown++;
                BoxConfig captured = box;
                RegionData lockRegion = root.Parts.GetLockRegion(box);
                string text = $"  {box.Name} ({RarityName(box.rarity)}) · " + Loc.T("boxes.owned", owned);
                if (lockRegion != null) text += "\n  <color=#ff8080>" + Loc.T("boxes.err_region", lockRegion.Name) + "</color>";
                ListRow row = AddRow(text, Loc.T("boxes.open_price", box.priceDollars), () => Open(captured));
                row.SetIcon(box.icon);
                row.button.interactable = root.Parts.CanOpenBox(box, out _);
            }
            if (shown == 0) AddRow("  " + Loc.T("boxes.none"));
            AddRow("  <size=80%>" + Loc.T("boxes.where_from", Mathf.RoundToInt(root.Database.commonBoxDropChance * 100f),
                Mathf.RoundToInt(root.Database.rareBoxDropChance * 100f), RegionName(root.Database.rareBoxRegionId),
                root.Database.maglevBoxEveryWagons) + "</size>");
            if (!string.IsNullOrEmpty(lastDrop)) AddRow($"  <color=#ffd24a>{lastDrop}</color>");

            AddRow(Loc.T("boxes.parts_header"));
            foreach (TrainData model in root.Database.trains)
            {
                if (model == null) continue;
                TrainData captured = model;
                ListRow row = AddRow(
                    "  " + Loc.T("boxes.parts_row", model.Name, RarityName(model.rarity), root.Parts.GetParts(model.trainId), model.partsRequiredForAssembly),
                    Loc.T("boxes.assemble"), () => root.Parts.TryAssemble(captured));
                row.button.interactable = root.Parts.CanAssemble(model, out _);
            }
            if (root.Database.startCity != null)
                AddRow("  " + Loc.T("boxes.assembled_where", root.Database.startCity.Name));
        }

        private void Open(BoxConfig box)
        {
            if (root.Parts.TryOpenBox(box, out TrainData dropped))
                lastDrop = Loc.T("boxes.dropped", dropped.Name, root.Parts.GetParts(dropped.trainId), dropped.partsRequiredForAssembly);
        }

        private string RegionName(string regionId)
        {
            RegionData r = root.Database.GetRegion(regionId);
            return r != null ? r.Name : regionId;
        }

        private ListRow AddRow(string text, string buttonText = null, UnityEngine.Events.UnityAction onClick = null)
        {
            ListRow row = Instantiate(rowTemplate, listContainer);
            row.gameObject.SetActive(true);
            row.Set(text, buttonText, onClick);
            rows.Add(row);
            return row;
        }

        public static string RarityName(TrainRarity rarity)
        {
            switch (rarity)
            {
                case TrainRarity.Rare: return Loc.T("rarity.rare");
                case TrainRarity.Maglev: return Loc.T("rarity.maglev");
                case TrainRarity.Legendary: return Loc.T("rarity.legendary");
                default: return Loc.T("rarity.common");
            }
        }
    }
}
