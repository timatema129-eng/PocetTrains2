using System.Collections.Generic;

namespace TrainManager.Data
{
    /// <summary>
    /// Сюжетный диалог (пакет 5, Ф-9): кто говорит, портрет, реплики. Тексты — в strings.txt
    /// (ключи lineKeys и speakerKey), чтобы переводились вместе с интерфейсом.
    /// Новый диалог = новая запись в Dialogues.All + строки + триггер в StoryService.
    /// </summary>
    public class DialogueData
    {
        public string id;
        /// <summary>Ключ имени персонажа в strings.txt (character.ID).</summary>
        public string speakerKey;
        /// <summary>Портрет: Assets/Resources/Portraits/{portrait}.png (заглушка до арта из artist/pack_01).</summary>
        public string portrait;
        public string[] lineKeys;
        /// <summary>Что подсветить после «Понятно»: HighlightMaintenance — кнопку ТО в окне поезда.</summary>
        public string highlight;

        public const string HighlightMaintenance = "train_window.maintain";
    }

    public static class Dialogues
    {
        /// <summary>Дядя Стен после первой поломки объясняет ТО.</summary>
        public const string StenMaintenance = "sten_maintenance";
        /// <summary>Дядя: в Москве открылось метро.</summary>
        public const string UncleMetro = "uncle_metro";

        public static readonly List<DialogueData> All = new List<DialogueData>
        {
            new DialogueData
            {
                id = StenMaintenance, speakerKey = "character.sten", portrait = "sten",
                lineKeys = new[]
                {
                    "dialogue.sten_maintenance.1", "dialogue.sten_maintenance.2", "dialogue.sten_maintenance.3",
                    "dialogue.sten_maintenance.4", "dialogue.sten_maintenance.5"
                },
                highlight = DialogueData.HighlightMaintenance
            },
            new DialogueData
            {
                id = UncleMetro, speakerKey = "character.uncle", portrait = "uncle",
                lineKeys = new[] { "dialogue.uncle_metro.1", "dialogue.uncle_metro.2" }
            },
        };

        public static DialogueData Get(string id)
        {
            foreach (DialogueData d in All)
                if (d.id == id) return d;
            return null;
        }
    }
}
