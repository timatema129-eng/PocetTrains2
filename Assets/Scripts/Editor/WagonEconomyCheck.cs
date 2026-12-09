using System.Text;
using UnityEditor;
using UnityEngine;
using TrainManager.Core;
using TrainManager.Data;

namespace TrainManager.EditorTools
{
    /// <summary>
    /// Проверка правила «в ноль» (пакет 3): для расстояний 50–5000 км самый дорогой вагон (вне линии, +30 %),
    /// которого поезд везёт один, должен окупать цену и топливо. Результат — таблица в Console.
    /// Tools → Train Manager → Check Wagon Economy.
    /// </summary>
    public static class WagonEconomyCheck
    {
        private static readonly float[] Distances = { 50f, 100f, 250f, 500f, 1000f, 2000f, 3000f, 5000f };

        [MenuItem("Tools/Train Manager/Check Wagon Economy")]
        public static void Run()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(MapDataImporter.DatabasePath);
            if (db == null)
            {
                Debug.LogError("[Economy] Нет базы игры — сначала Tools → Train Manager → Build Paris Prototype Scene");
                return;
            }
            WagonData type = db.DefaultCargoWagon;
            var sb = new StringBuilder("[Economy] Вагоны: км | цена по линии мин–макс | вне линии мин–макс | доход | топливо (худшее) | прибыль в худшем случае\n");
            bool ok = true;
            foreach (float km in Distances)
            {
                long onMin = WagonPricing.Price(db, type, km, true, -1f), onMax = WagonPricing.Price(db, type, km, true, 1f);
                long offMin = WagonPricing.Price(db, type, km, false, -1f), offMax = WagonPricing.Price(db, type, km, false, 1f);
                long income = WagonPricing.Income(db, type, km);
                float fuel = WagonPricing.WorstFuelCost(db, km);
                float worst = WagonPricing.WorstProfit(db, type, km);
                if (worst < -0.5f) ok = false;
                sb.AppendLine($"{km,6:0} | {onMin}–{onMax} | {offMin}–{offMax} | {income} | {fuel:0.#} | {worst:0.#}" +
                              (worst < -0.5f ? "  ← МИНУС" : ""));
            }
            foreach (float km in new[] { 500f, 2000f })
            {
                long p = WagonPricing.DollarPrice(db, type, km), inc = WagonPricing.DollarIncome(db, type, km);
                sb.AppendLine($"Вагон за $ ({WagonPricing.DollarChance(db) * 100f:0.#} % позиций), {km:0} км: {p} $ → {inc} $; " +
                              $"прибыль {inc - p} $ = {(inc - p) * db.exchangeMinRate}–{(inc - p) * db.exchangeMaxRate} монет по курсу " +
                              $"(обычный вагон: {WagonPricing.Income(db, type, km) - WagonPricing.Price(db, type, km, false, 0f)} монет)");
            }
            if (ok) Debug.Log(sb + "Правило «в ноль» соблюдается.");
            else Debug.LogError(sb + "Правило «в ноль» НАРУШЕНО — поправь цены/доход в GameDatabase.");
        }
    }
}
