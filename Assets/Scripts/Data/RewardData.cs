using System;
using System.Collections.Generic;

namespace TrainManager.Data
{
    /// <summary>
    /// Универсальная награда (задания, достижения, позже реклама): любые валюты и ресурсы сразу.
    /// Пустые поля = 0. Вагоны в награду — позже (нужно решить, куда и с каким городом назначения).
    /// </summary>
    [Serializable]
    public class RewardData
    {
        public long coins;
        public long dollars;
        public long scrap;
        [UnityEngine.Tooltip("Боксы в награду (boxId из GameDatabase.boxes или box_maglev_РЕГИОН) — кладутся игроку, открываются за доллары")]
        public List<string> boxIds = new List<string>();
        [UnityEngine.Tooltip("Детали поездов: trainId")]
        public string partsTrainId;
        public int partsCount;

        public bool IsEmpty => coins <= 0 && dollars <= 0 && scrap <= 0 && (boxIds == null || boxIds.Count == 0) &&
                               (string.IsNullOrEmpty(partsTrainId) || partsCount <= 0);
    }

    /// <summary>Тип задания. Новый тип = новое значение + проверка в EventService.</summary>
    public enum QuestKind
    {
        /// <summary>Привезти N вагонов в город (вагоны с назначением в этот город).</summary>
        DeliverTo,
        /// <summary>Увезти N вагонов из города (купленные в этом городе и доставленные куда угодно).</summary>
        TakeFrom
    }

    /// <summary>
    /// Вкладка задания в окне «Задания» (пакет 5, Ф-5). Timed = 0, чтобы старые шаблоны в базе остались ивентами.
    /// </summary>
    public enum QuestCategory
    {
        /// <summary>Ивент: с таймером, исчезает по сроку.</summary>
        Timed = 0,
        /// <summary>Побочное: без срока, висит, пока не выполнено.</summary>
        Side = 1,
        /// <summary>Сюжетное (задел: главы и персонажи).</summary>
        Story = 2
    }

    /// <summary>Шаблон задания-события. Список — GameDatabase.questTemplates.</summary>
    [Serializable]
    public class QuestTemplate
    {
        public string templateId;
        public QuestKind kind;
        [UnityEngine.Tooltip("Вкладка: Timed — ивент с таймером, Side — побочное без срока, Story — сюжет")]
        public QuestCategory category = QuestCategory.Timed;
        [UnityEngine.Min(1)] public int minWagons = 2;
        [UnityEngine.Min(1)] public int maxWagons = 4;
        [UnityEngine.Tooltip("Сколько реальных минут даётся на задание (только для Timed; у Side срока нет)")]
        [UnityEngine.Min(1)] public int durationMinutes = 120;
        public RewardData reward = new RewardData();
    }

    /// <summary>Что считает достижение.</summary>
    public enum AchievementStat
    {
        RegionsUnlocked,  // открыто регионов (кроме стартового)
        LinesBought,      // куплено линий
        WagonsDelivered,  // доставлено вагонов
        TrainsAssembled,  // собрано поездов
        DistanceKm,       // проехано км (всеми поездами)
        QuestsCompleted,  // выполнено заданий
        // ---- Пакет 6 ----
        CoinsEarned,      // заработано монет доставкой
        WagonsBought,     // куплено вагонов
        MetrosBuilt,      // построено метро
        TrainsOwned,      // поездов у игрока сейчас
        ChaptersOpened,   // открыто глав (материков из очереди)
        DialoguesSeen     // разговоров с персонажами
    }

    [Serializable]
    public class AchievementData
    {
        public string achievementId;
        public string displayName;
        /// <summary>Название на языке игрока (Assets/Resources/Localization/names.txt, ключ «achievement.ID»). Нет перевода — displayName.</summary>
        public string Name => TrainManager.Localization.Loc.Name("achievement." + achievementId, displayName);
        public AchievementStat stat;
        [UnityEngine.Min(1)] public long target = 1;
        public RewardData reward = new RewardData();
    }
}
