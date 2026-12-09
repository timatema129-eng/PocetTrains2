using System;
using System.Collections.Generic;

namespace TrainManager.Data
{
    /// <summary>Группа (вкладка) в окне достижений (пакет 6, Ф-6).</summary>
    public enum AchievementGroup
    {
        Logistics = 0,
        Network = 1,
        Trains = 2,
        World = 3,
        Story = 4
    }

    /// <summary>Ступень достижения: цель и награда. ID ступени = lineId + "_" + target (например delivered_100).</summary>
    [Serializable]
    public class AchievementTier
    {
        public long target = 1;
        public RewardData reward = new RewardData();
    }

    /// <summary>
    /// Достижение со ступенями (пакет 6): одна карточка «Доставить вагоны» со ступенями 10 → 100 → 500 → 1000.
    /// Список — GameDatabase.achievementLines. Название — strings.txt «ach.ID» (описание «ach.ID.desc», {0} — цель).
    /// Достижения «Чудеса мира» строятся сами из GameDatabase.cityLandmarks.
    /// </summary>
    [Serializable]
    public class AchievementLine
    {
        public string lineId;
        public AchievementGroup group;
        public AchievementStat stat;
        public List<AchievementTier> tiers = new List<AchievementTier>();

        public static AchievementLine Make(string id, AchievementGroup group, AchievementStat stat, params AchievementTier[] tiers) =>
            new AchievementLine { lineId = id, group = group, stat = stat, tiers = new List<AchievementTier>(tiers) };

        public static AchievementTier Coins(long target, long coins) =>
            new AchievementTier { target = target, reward = new RewardData { coins = coins } };

        public static AchievementTier Dollars(long target, long dollars) =>
            new AchievementTier { target = target, reward = new RewardData { dollars = dollars } };

        public static AchievementTier Box(long target, string boxId, long dollars = 0) =>
            new AchievementTier { target = target, reward = new RewardData { dollars = dollars, boxIds = new List<string> { boxId } } };
    }
}
