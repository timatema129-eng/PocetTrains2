using System;
using System.Collections.Generic;

namespace TrainManager.Data
{
    /// <summary>
    /// Один шаг в очереди открытия материков (список GameDatabase → Continents, по порядку).
    /// Материк из списка можно открыть, только когда открыты все материки выше него.
    /// Материк, которого нет в списке, открывается в любой момент (как раньше).
    /// Цена открытия — в файле карты (строка «region» в Assets/Data/MapSource/*.txt).
    /// </summary>
    [Serializable]
    public class ContinentStep
    {
        [UnityEngine.Tooltip("ID региона из файла карты: europe, asia, africa, south_america, oceania, north_america")]
        public string regionId;

        [UnityEngine.Tooltip("Название главы (для окон и будущего сюжета)")]
        public string chapterName;

        [UnityEngine.Tooltip("Что даёт открытие, текстом для игрока (видно в окне закрытой станции)")]
        public string rewardText;

        /// <summary>Название главы и награда на языке игрока (names.txt: chapter.ID и chapter_reward.ID).</summary>
        public string ChapterName => TrainManager.Localization.Loc.Name("chapter." + regionId, chapterName);
        public string RewardText => TrainManager.Localization.Loc.Name("chapter_reward." + regionId, rewardText);

        [UnityEngine.Tooltip("Крючки: ID механик, которые включаются вместе с материком. " +
                             "Код механики спрашивает root.Network.HasFeature(\"teleport\")")]
        public List<string> unlocksFeatures = new List<string>();

        [UnityEngine.Tooltip("Если не пусто: материк нельзя открыть, пока у игрока нет этой механики " +
                             "(например, её даст сюжет через Network.GrantFeature). Пусто — только очередь и цена")]
        public string requiresFeature;
    }

    /// <summary>ID механик-крючков. Строки, чтобы их можно было писать в списке в Inspector.</summary>
    public static class ContinentFeatures
    {
        public const string WideGauge = "wide_gauge";       // Россия/Азия: широкие пути (загрузка вагона)
        public const string CargoTypes = "cargo_types";     // Африка: ценный и срочный груз
        public const string Teleport = "teleport";          // Южная Америка: телепорт
        public const string UnderseaLine = "undersea_line"; // Океания: подводный путь в Америку
        public const string StoryFinale = "story_finale";   // Северная Америка: финал сюжета
        public const string Metro = "metro";                // Россия/Азия: метро (сначала в Москве, пакет 5, Ф-10)
    }
}
