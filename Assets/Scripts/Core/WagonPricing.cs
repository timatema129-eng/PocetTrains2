using UnityEngine;
using TrainManager.Data;

namespace TrainManager.Core
{
    /// <summary>
    /// Цены и доход вагонов из списка станции (пакет 3, наброски Артема 08.12). Только формулы, без состояния:
    /// ими пользуются WagonService и проверка в редакторе (Tools → Train Manager → Check Wagon Economy).
    ///
    /// Правила:
    /// - норма цены = wagonBasePrice + wagonPricePerKm × км (чем дальше, тем дороже);
    /// - вагон «по линии» (город назначения на ветке поезда, которая проходит через этот город) дешевле нормы,
    ///   вагон «вне линии» дороже (wagonOnLinePriceMultiplier / wagonOffLinePriceMultiplier);
    /// - разброс цены ±wagonPriceSpread (30 %);
    /// - правило «в ноль»: даже самый дорогой вагон (вне линии, +30 %), которого поезд везёт один,
    ///   окупает свою цену и топливо по цене заправки. Доход не опускается ниже этой границы.
    /// </summary>
    public static class WagonPricing
    {
        /// <summary>Норма цены для расстояния (по прямой между городами).</summary>
        public static float NormPrice(GameDatabase db, WagonData type, float km)
        {
            float mult = type != null ? type.priceMultiplier : 1f;
            return (db.wagonBasePrice + db.wagonPricePerKm * km) * mult;
        }

        /// <summary>Цена в монетах: норма × по линии/вне линии × (1 + разброс). spread — от −1 до 1.</summary>
        public static long Price(GameDatabase db, WagonData type, float km, bool onLine, float spread)
        {
            float lineMult = onLine ? db.wagonOnLinePriceMultiplier : db.wagonOffLinePriceMultiplier;
            float price = NormPrice(db, type, km) * lineMult * (1f + Mathf.Clamp(spread, -1f, 1f) * db.wagonPriceSpread);
            return (long)Mathf.Max(1f, Mathf.Round(price));
        }

        /// <summary>Самая высокая цена, какая может выпасть на это расстояние (вне/по линии — что дороже, +30 %).</summary>
        public static float MaxPrice(GameDatabase db, WagonData type, float km)
        {
            float lineMult = Mathf.Max(db.wagonOnLinePriceMultiplier, db.wagonOffLinePriceMultiplier);
            return NormPrice(db, type, km) * lineMult * (1f + db.wagonPriceSpread);
        }

        /// <summary>
        /// Худшее топливо на один вагон, в монетах: поезд везёт его один (весь расход и толчок — на него),
        /// путь по рельсам длиннее прямой в wagonRouteDetour раз.
        /// </summary>
        public static float WorstFuelCost(GameDatabase db, float km)
        {
            float fuel = db.fuelPerKm * km * db.wagonRouteDetour + db.fuelPushBase + db.fuelPushPerWagon;
            return fuel * db.fuelPriceCoins;
        }

        /// <summary>Доход за доставку: формула дохода, но не меньше границы «в ноль».</summary>
        public static long Income(GameDatabase db, WagonData type, float km)
        {
            float mult = type != null ? type.incomeMultiplier : 1f;
            float formula = (db.deliveryBaseIncome + db.deliveryIncomePerKm * km) * mult;
            float breakEven = MaxPrice(db, type, km) + WorstFuelCost(db, km);
            return (long)Mathf.Ceil(Mathf.Max(formula, breakEven));
        }

        /// <summary>Прибыль в худшем случае (для проверки правила «в ноль»): доход − самая высокая цена − топливо.</summary>
        public static float WorstProfit(GameDatabase db, WagonData type, float km) =>
            Income(db, type, km) - MaxPrice(db, type, km) - WorstFuelCost(db, km);

        // ---- Вагон за доллары (Ф-4) ----

        /// <summary>Шанс, что новая позиция списка — вагон за доллары: в dollarWagonChanceMultiplier раз выше шанса редкого бокса.</summary>
        public static float DollarChance(GameDatabase db) =>
            Mathf.Clamp01(db.rareBoxDropChance * db.dollarWagonChanceMultiplier);

        /// <summary>Средний курс обмена (середина между exchangeMinRate и exchangeMaxRate), монет за 1 $.</summary>
        public static float AverageRate(GameDatabase db) =>
            Mathf.Max(1f, (db.exchangeMinRate + db.exchangeMaxRate) * 0.5f);

        /// <summary>
        /// Цена вагона за доллары: цена дорогого вагона (вне линии) в монетах, переведённая в $ по среднему курсу,
        /// не меньше 1 $.
        /// </summary>
        public static long DollarPrice(GameDatabase db, WagonData type, float km) =>
            (long)Mathf.Max(1f, Mathf.Round(NormPrice(db, type, km) * db.wagonOffLinePriceMultiplier / AverageRate(db)));

        /// <summary>
        /// Доход вагона за доллары — В ДОЛЛАРАХ (решение Артема 09.12): обычный доход × dollarWagonIncomeMultiplier,
        /// переведённый по среднему курсу; всегда хотя бы на 1 $ больше цены. Выгода в монетах зависит от курса
        /// в момент обмена: при высоком курсе такой вагон выгоднее обычного, при низком — примерно как обычный.
        /// </summary>
        public static long DollarIncome(GameDatabase db, WagonData type, float km)
        {
            long price = DollarPrice(db, type, km);
            long income = (long)Mathf.Round(Income(db, type, km) * db.dollarWagonIncomeMultiplier / AverageRate(db));
            return System.Math.Max(price + 1, income);
        }
    }
}
