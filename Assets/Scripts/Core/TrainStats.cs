using UnityEngine;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.Core
{
    /// <summary>
    /// Характеристики конкретного поезда: модель (TrainData) × личный разброс экземпляра (TrainInstance).
    /// Два «Стандарта» не одинаковые: один чуть быстрее, у другого бак побольше, третий меньше изнашивается.
    /// Разброс выпадает один раз, когда поезд появляется (сборка, коробка, старт), и сохраняется навсегда.
    /// Все места, где нужны скорость / запас топлива / износ, берут их отсюда, а не напрямую из модели.
    /// </summary>
    public static class TrainStats
    {
        /// <summary>Выдать поезду личный разброс по настройкам модели (если ещё не выдан).</summary>
        public static void Roll(TrainInstance train, TrainData model)
        {
            if (train == null || model == null || train.statsRolled) return;
            train.speedFactor = 1f + Random.Range(-model.speedSpread, model.speedSpread);
            train.fuelFactor = 1f + Random.Range(-model.fuelSpread, model.fuelSpread);
            // Износ: меньше — лучше
            train.wearFactor = 1f + Random.Range(-model.wearSpread, model.wearSpread);
            train.statsRolled = true;
        }

        private static float Factor(float f) => f > 0f ? f : 1f;

        /// <summary>Скорость этого поезда.</summary>
        public static float Speed(TrainInstance train, TrainData model) =>
            model == null ? 0f : model.baseSpeed * Factor(train != null ? train.speedFactor : 1f);

        /// <summary>Свой бак этого поезда (без топливных вагонов).</summary>
        public static float BaseFuel(TrainInstance train, TrainData model) =>
            model == null ? 0f : Mathf.Max(1f, Mathf.Round(model.maxFuel * Factor(train != null ? train.fuelFactor : 1f)));

        /// <summary>Износ за 1 км у этого поезда.</summary>
        public static float WearPerKm(TrainInstance train, TrainData model) =>
            model == null ? 0f : model.wearPerKm * Factor(train != null ? train.wearFactor : 1f);

        /// <summary>
        /// Насколько экземпляр удачный: от −1 (всё хуже среднего) до +1 (всё лучше). 0 — средний.
        /// </summary>
        public static float Quality(TrainInstance train, TrainData model)
        {
            if (train == null || model == null) return 0f;
            float s = Part(train.speedFactor, model.speedSpread);
            float f = Part(train.fuelFactor, model.fuelSpread);
            float w = -Part(train.wearFactor, model.wearSpread);
            return (s + f + w) / 3f;
        }

        private static float Part(float factor, float spread) =>
            spread > 0f ? Mathf.Clamp((Factor(factor) - 1f) / spread, -1f, 1f) : 0f;

        /// <summary>Короткая оценка экземпляра: «★ отличный», «обычный»…</summary>
        public static string QualityLabel(TrainInstance train, TrainData model)
        {
            float q = Quality(train, model);
            if (q >= 0.5f) return Loc.T("quality.excellent");
            if (q >= 0.15f) return Loc.T("quality.good");
            if (q > -0.15f) return Loc.T("quality.average");
            if (q > -0.5f) return Loc.T("quality.mediocre");
            return Loc.T("quality.weak");
        }

        /// <summary>Строка характеристик: «скорость 54 (+8%) · бак 23 (−8%) · износ −12%».</summary>
        public static string Describe(TrainInstance train, TrainData model)
        {
            if (train == null || model == null) return "";
            return Loc.T("stats.line", Speed(train, model), Pct(train.speedFactor),
                BaseFuel(train, model), Pct(train.fuelFactor), Pct(train.wearFactor));
        }

        private static string Pct(float factor)
        {
            int p = Mathf.RoundToInt((Factor(factor) - 1f) * 100f);
            return p > 0 ? $"+{p}%" : p < 0 ? $"−{-p}%" : "±0%";
        }
    }
}
