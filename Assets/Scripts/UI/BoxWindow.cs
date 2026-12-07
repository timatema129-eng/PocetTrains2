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
    /// Окно «Боксы»: открыть бокс за доллары, посмотреть детали и собрать поезд.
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
            sb.Append('|').Append(root.State.wallet.boxes.Count);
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
            foreach (BoxConfig box in root.Database.boxes)
            {
                if (box == null) continue;
                BoxConfig captured = box;
                int owned = root.Parts.GetOwnedBoxes(box.boxId);
                ListRow row = AddRow($"  {box.Name} ({RarityName(box.rarity)}){(owned > 0 ? " · " + Loc.T("boxes.owned", owned) : "")}",
                    owned > 0 ? Loc.T("boxes.open_free") : Loc.T("boxes.open_price", box.priceDollars),
                    () => Open(captured));
                row.SetIcon(box.icon);
                row.button.interactable = root.Parts.CanOpenBox(box, out _);
            }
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
                case TrainRarity.Epic: return Loc.T("rarity.epic");
                default: return Loc.T("rarity.common");
            }
        }
    }
}
