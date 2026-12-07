using System.Collections.Generic;
using UnityEngine;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.Core
{
    /// <summary>
    /// Сеть игрока: открытые регионы и купленные линии.
    /// Правила:
    /// - регион открывается за монеты (priceCoins региона; 0 — открыт с начала);
    /// - материки открываются по очереди (GameDatabase → continentOrder): следующий — только когда открыты все выше;
    /// - вместе с материком включаются его механики-крючки (HasFeature), например «teleport»;
    /// - линию можно купить, только если открыты регионы обоих её городов (так работают и межконтинентальные линии);
    /// - ездить можно только по купленным линиям;
    /// - вагоны предлагаются только в города открытых регионов.
    /// Новая игра: открыт регион стартового города и регионы с ценой 0, линии из стартового города бесплатно.
    /// </summary>
    public class NetworkService
    {
        private readonly GameState state;
        private readonly GameDatabase db;
        private readonly WalletService wallet;
        private readonly GameEvents events;

        public NetworkService(GameState state, GameDatabase db, WalletService wallet, GameEvents events)
        {
            this.state = state;
            this.db = db;
            this.wallet = wallet;
            this.events = events;
            if (state.unlockedRegionIds == null) state.unlockedRegionIds = new List<string>();
            if (state.ownedLineIds == null) state.ownedLineIds = new List<string>();
            if (state.lineStates == null) state.lineStates = new List<LineState>();
            if (state.grantedFeatures == null) state.grantedFeatures = new List<string>();
        }

        // ================= Проверки =================

        public bool IsRegionUnlocked(RegionData region) =>
            region == null || state.unlockedRegionIds.Contains(region.regionId);

        /// <summary>Город доступен, если открыт его регион (город без региона доступен всегда).</summary>
        public bool IsCityAccessible(CityData city) => city != null && IsRegionUnlocked(city.region);

        public bool IsLineOwned(RailwayLineData line) => line != null && OwnedLines().Contains(line.lineId);

        // Быстрый поиск купленных линий: List.Contains по сотням линий вызывается сотни раз в секунду
        // (раскраска карты, проверки маршрутов). Набор пересобирается, когда меняется список в сохранении.
        private readonly HashSet<string> ownedSet = new HashSet<string>();
        private int ownedSetSourceCount = -1;

        private HashSet<string> OwnedLines()
        {
            if (ownedSetSourceCount != state.ownedLineIds.Count)
            {
                ownedSet.Clear();
                foreach (string id in state.ownedLineIds)
                    if (id != null) ownedSet.Add(id);
                ownedSetSourceCount = state.ownedLineIds.Count;
            }
            return ownedSet;
        }

        /// <summary>Линия между городами, если она есть и куплена; иначе null.</summary>
        public RailwayLineData FindOwnedLine(CityData a, CityData b)
        {
            RailwayLineData line = db.FindLine(a, b);
            return IsLineOwned(line) ? line : null;
        }

        // ================= Линии =================

        public long GetLinePrice(RailwayLineData line)
        {
            if (line == null) return 0;
            return (long)Mathf.Round(db.linePriceBase + db.linePricePerKm * line.distance);
        }

        public bool CanBuyLine(RailwayLineData line, out string reason)
        {
            if (line == null || !line.IsValid)
            {
                reason = "линия не настроена";
                return false;
            }
            if (IsLineOwned(line))
            {
                reason = "линия уже куплена";
                return false;
            }
            if (!IsCityAccessible(line.cityA))
            {
                reason = $"нужен регион {RegionName(line.cityA)}";
                return false;
            }
            if (!IsCityAccessible(line.cityB))
            {
                reason = $"нужен регион {RegionName(line.cityB)}";
                return false;
            }
            long price = GetLinePrice(line);
            if (!wallet.CanAfford(Currency.Coins, price))
            {
                reason = $"не хватает монет ({price})";
                return false;
            }
            reason = null;
            return true;
        }

        public bool TryBuyLine(RailwayLineData line)
        {
            if (!CanBuyLine(line, out string reason))
            {
                Debug.LogWarning($"[Network] Купить линию нельзя: {reason}");
                return false;
            }
            if (!wallet.TrySpend(Currency.Coins, GetLinePrice(line), $"линия {line.cityA.Name} — {line.cityB.Name}"))
                return false;

            Own(line);
            Debug.Log($"[Network] Куплена линия {line.cityA.Name} — {line.cityB.Name} ({line.distance:0} км)");
            events.RaiseLineBought(line);
            return true;
        }

        // ================= Пути (сколько веток может пройти по участку) =================

        /// <summary>Сколько путей на участке = сколько веток (маршрутов) может по нему пройти. В начале 1.</summary>
        public int GetTrackCount(RailwayLineData line)
        {
            LineState ls = line != null ? state.FindLineState(line.lineId) : null;
            return 1 + (ls != null ? ls.extraTracks : 0);
        }

        /// <summary>
        /// Цена следующего пути: каждый путь — место для ещё одной ветки (маршрута) на этом участке.
        /// Второй путь стоит как 2 дороги, третий — как 3 и т.д. [ПРЕДЛОЖЕНИЕ, 07.12]
        /// (раньше было trackPriceBase + trackPriceStep, эти поля в GameDatabase больше не используются).
        /// </summary>
        public long GetTrackPrice(RailwayLineData line)
        {
            if (line == null) return 0;
            int next = GetTrackCount(line) + 1;
            return GetLinePrice(line) * next;
        }

        public bool CanAddTrack(RailwayLineData line, out string reason)
        {
            if (!IsLineOwned(line))
            {
                reason = "линия не куплена";
                return false;
            }
            if (GetTrackCount(line) >= db.maxTracksPerLine)
            {
                reason = $"максимум {db.maxTracksPerLine} путей";
                return false;
            }
            long price = GetTrackPrice(line);
            if (!wallet.CanAfford(Currency.Coins, price))
            {
                reason = $"не хватает монет ({price})";
                return false;
            }
            reason = null;
            return true;
        }

        public bool TryAddTrack(RailwayLineData line)
        {
            if (!CanAddTrack(line, out string reason))
            {
                Debug.LogWarning($"[Network] Добавить путь нельзя: {reason}");
                return false;
            }
            if (!wallet.TrySpend(Currency.Coins, GetTrackPrice(line), $"путь {line.cityA.Name} — {line.cityB.Name}"))
                return false;

            state.GetOrCreateLineState(line.lineId).extraTracks++;
            Debug.Log($"[Network] Линия {line.cityA.Name} — {line.cityB.Name}: путей {GetTrackCount(line)}");
            events.RaiseLineChanged(line);
            return true;
        }

        // ================= Продажа (разборка) дороги =================

        /// <summary>
        /// Сколько вернут за разборку дороги: половина всего, что в неё вложено по текущим ценам —
        /// дорога, докупленные пути (путь № N = дорога × N) и электрификация. [Артем 07.12: «за полцены»]
        /// </summary>
        public long GetSellPrice(RailwayLineData line)
        {
            if (!IsLineOwned(line)) return 0;
            long road = GetLinePrice(line);
            long total = road;
            int tracks = GetTrackCount(line);
            for (int n = 2; n <= tracks; n++) total += road * n;
            if (IsElectrified(line)) total += GetElectrifyPrice(line);
            return total / 2;
        }

        /// <summary>
        /// Разобрать дорогу: деньги назад (половина), пути и ток пропадают. Проверки (нет веток, нет поездов в пути)
        /// делает BranchService.TrySellRoad — здесь только сама операция.
        /// </summary>
        public bool SellLine(RailwayLineData line)
        {
            if (!IsLineOwned(line)) return false;
            long refund = GetSellPrice(line);
            state.ownedLineIds.Remove(line.lineId);
            LineState ls = state.FindLineState(line.lineId);
            if (ls != null)
            {
                ls.extraTracks = 0;
                ls.electrified = false;
            }
            wallet.Add(Currency.Coins, refund, $"разборка дороги {line.cityA.Name} — {line.cityB.Name}");
            Debug.Log($"[Network] Дорога {line.cityA.Name} — {line.cityB.Name} разобрана: +{refund}");
            events.RaiseLineChanged(line);
            return true;
        }

        // ================= Электрификация =================

        public bool IsElectrified(RailwayLineData line)
        {
            LineState ls = line != null ? state.FindLineState(line.lineId) : null;
            return ls != null && ls.electrified;
        }

        public long GetElectrifyPrice(RailwayLineData line) =>
            line != null ? (long)Mathf.Round(db.electrifyPriceBase + db.electrifyPricePerKm * line.distance) : 0;

        public bool CanElectrify(RailwayLineData line, out string reason)
        {
            if (!IsLineOwned(line))
            {
                reason = "линия не куплена";
                return false;
            }
            if (IsElectrified(line))
            {
                reason = "уже электрифицирована";
                return false;
            }
            long price = GetElectrifyPrice(line);
            if (!wallet.CanAfford(Currency.Coins, price))
            {
                reason = $"не хватает монет ({price})";
                return false;
            }
            reason = null;
            return true;
        }

        /// <summary>Провести электричество на участке (линия от города к городу).</summary>
        public bool TryElectrify(RailwayLineData line)
        {
            if (!CanElectrify(line, out string reason))
            {
                Debug.LogWarning($"[Network] Электрификация нельзя: {reason}");
                return false;
            }
            if (!wallet.TrySpend(Currency.Coins, GetElectrifyPrice(line), $"электрификация {line.cityA.Name} — {line.cityB.Name}"))
                return false;
            state.GetOrCreateLineState(line.lineId).electrified = true;
            Debug.Log($"[Network] Линия {line.cityA.Name} — {line.cityB.Name} электрифицирована");
            events.RaiseLineChanged(line);
            return true;
        }

        // ================= Цвет линии (выбор игрока) =================

        /// <summary>Цвет, выбранный игроком; false — у линии цвет по умолчанию.</summary>
        public bool TryGetCustomColor(RailwayLineData line, out Color color)
        {
            LineState ls = line != null ? state.FindLineState(line.lineId) : null;
            if (ls != null && ls.colorIndex >= 0 && ls.colorIndex < LinePalette.Colors.Count)
            {
                color = LinePalette.Colors[ls.colorIndex];
                return true;
            }
            color = line != null ? line.color : Color.white;
            return false;
        }

        /// <summary>Следующий цвет палитры; после последнего — снова цвет по умолчанию.</summary>
        public void CycleLineColor(RailwayLineData line)
        {
            if (!IsLineOwned(line)) return;

            LineState ls = state.GetOrCreateLineState(line.lineId);
            ls.colorIndex++;
            if (ls.colorIndex >= LinePalette.Colors.Count) ls.colorIndex = -1;
            events.RaiseLineChanged(line);
        }

        public void ResetLineColor(RailwayLineData line)
        {
            LineState ls = line != null ? state.FindLineState(line.lineId) : null;
            if (ls == null) return;
            ls.colorIndex = -1;
            events.RaiseLineChanged(line);
        }

        // ================= Регионы =================

        public bool CanUnlockRegion(RegionData region, out string reason)
        {
            if (region == null)
            {
                reason = "регион не задан";
                return false;
            }
            if (IsRegionUnlocked(region))
            {
                reason = "регион уже открыт";
                return false;
            }
            RegionData blocker = GetOrderBlocker(region);
            if (blocker != null)
            {
                reason = Loc.T("region.open_first", blocker.Name);
                return false;
            }
            ContinentStep step = db.GetContinentStep(region.regionId);
            if (step != null && !string.IsNullOrEmpty(step.requiresFeature) && !HasFeature(step.requiresFeature))
            {
                reason = Loc.T("region.story_locked");
                return false;
            }
            if (!wallet.CanAfford(Currency.Coins, region.priceCoins))
            {
                reason = $"не хватает монет ({region.priceCoins})";
                return false;
            }
            reason = null;
            return true;
        }

        public bool TryUnlockRegion(RegionData region)
        {
            if (!CanUnlockRegion(region, out string reason))
            {
                Debug.LogWarning($"[Network] Открыть регион нельзя: {reason}");
                return false;
            }
            if (!wallet.TrySpend(Currency.Coins, region.priceCoins, $"регион {region.Name}"))
                return false;

            Unlock(region);
            return true;
        }

        // ================= Очередь материков =================

        /// <summary>
        /// Первый материк выше по очереди, который ещё закрыт (его надо открыть раньше), или null.
        /// Материк не из списка очереди не ждёт никого.
        /// </summary>
        public RegionData GetOrderBlocker(RegionData region)
        {
            if (region == null) return null;
            int index = db.GetContinentIndex(region.regionId);
            for (int i = 0; i < index; i++)
            {
                ContinentStep prev = db.continentOrder[i];
                RegionData prevRegion = prev != null ? db.GetRegion(prev.regionId) : null;
                if (prevRegion != null && !IsRegionUnlocked(prevRegion)) return prevRegion;
            }
            return null;
        }

        /// <summary>Следующий материк по очереди, который можно открыть (не считая денег), или null — всё открыто.</summary>
        public RegionData GetNextContinent()
        {
            if (db.continentOrder == null) return null;
            foreach (ContinentStep step in db.continentOrder)
            {
                RegionData r = step != null ? db.GetRegion(step.regionId) : null;
                if (r != null && !IsRegionUnlocked(r)) return r;
            }
            return null;
        }

        // ================= Механики-крючки =================

        /// <summary>
        /// Есть ли у игрока механика: её дал открытый материк (continentOrder → unlocksFeatures)
        /// или она выдана отдельно (GrantFeature, например сюжетом). Пример: HasFeature(ContinentFeatures.Teleport).
        /// </summary>
        public bool HasFeature(string featureId)
        {
            if (string.IsNullOrEmpty(featureId)) return true;
            if (state.grantedFeatures.Contains(featureId)) return true;
            if (db.continentOrder == null) return false;
            foreach (ContinentStep step in db.continentOrder)
            {
                if (step == null || step.unlocksFeatures == null || !step.unlocksFeatures.Contains(featureId)) continue;
                if (state.unlockedRegionIds.Contains(step.regionId)) return true;
            }
            return false;
        }

        /// <summary>Выдать механику без материка (для сюжета и тестов).</summary>
        public void GrantFeature(string featureId)
        {
            if (string.IsNullOrEmpty(featureId) || HasFeature(featureId)) return;
            state.grantedFeatures.Add(featureId);
            Debug.Log($"[Network] Открыта механика {featureId}");
            events.RaiseFeatureUnlocked(featureId);
        }

        // ================= Старт =================

        /// <summary>
        /// Стартовая сеть: регион стартового города, все бесплатные регионы и (по настройке) линии из стартового города.
        /// Вызывается в новой игре и для старых сохранений, где сети ещё не было.
        /// </summary>
        public void SetupStartingNetwork()
        {
            if (db.startCity != null && db.startCity.region != null)
                Unlock(db.startCity.region);
            foreach (RegionData region in db.regions)
                if (region != null && region.priceCoins <= 0) Unlock(region);

            if (db.freeLinesFromStartCity && db.startCity != null)
            {
                foreach (RailwayLineData line in db.GetLines(db.startCity))
                    if (IsCityAccessible(line.cityA) && IsCityAccessible(line.cityB)) Own(line);
            }
            Debug.Log($"[Network] Стартовая сеть: регионов {state.unlockedRegionIds.Count}, линий {state.ownedLineIds.Count}");
        }

        /// <summary>Убрать из сохранения ID регионов и линий, которых больше нет на карте.</summary>
        public void RemoveMissing()
        {
            var regionIds = new HashSet<string>();
            foreach (RegionData r in db.regions) if (r != null) regionIds.Add(r.regionId);
            var lineIds = new HashSet<string>();
            foreach (RailwayLineData l in db.lines) if (l != null) lineIds.Add(l.lineId);

            state.unlockedRegionIds.RemoveAll(id => !regionIds.Contains(id));
            state.ownedLineIds.RemoveAll(id => !lineIds.Contains(id));
            // Дубли в списке купленных линий (старые сохранения) — убрать
            var seenLines = new HashSet<string>();
            state.ownedLineIds.RemoveAll(id => !seenLines.Add(id));
            var seenRegions = new HashSet<string>();
            state.unlockedRegionIds.RemoveAll(id => !seenRegions.Add(id));
            ownedSetSourceCount = -1;
            state.lineStates.RemoveAll(ls => ls == null || !lineIds.Contains(ls.lineId));
        }

        private void Unlock(RegionData region)
        {
            if (region == null || state.unlockedRegionIds.Contains(region.regionId)) return;

            // Механики, которых ещё не было, — чтобы событие пришло только для новых
            ContinentStep step = db.GetContinentStep(region.regionId);
            var newFeatures = new List<string>();
            if (step != null && step.unlocksFeatures != null)
                foreach (string f in step.unlocksFeatures)
                    if (!string.IsNullOrEmpty(f) && !HasFeature(f)) newFeatures.Add(f);

            state.unlockedRegionIds.Add(region.regionId);
            Debug.Log($"[Network] Открыт регион {region.Name}" +
                      (step != null && !string.IsNullOrEmpty(step.chapterName) ? $" ({step.chapterName})" : ""));
            events.RaiseRegionUnlocked(region);
            foreach (string f in newFeatures)
            {
                Debug.Log($"[Network] Открыта механика {f}");
                events.RaiseFeatureUnlocked(f);
            }
        }

        private void Own(RailwayLineData line)
        {
            if (line != null && !IsLineOwned(line))
                state.ownedLineIds.Add(line.lineId);
        }

        /// <summary>ТОЛЬКО ДЛЯ СТРЕСС-ТЕСТА: открыть все регионы и купить все линии бесплатно.</summary>
        public void DebugOwnEverything()
        {
            foreach (RegionData region in db.regions)
                if (region != null) Unlock(region);
            foreach (RailwayLineData line in db.lines)
                if (line != null && IsCityAccessible(line.cityA) && IsCityAccessible(line.cityB)) Own(line);
            Debug.Log($"[Network] Стресс-тест: открыто регионов {state.unlockedRegionIds.Count}, линий {state.ownedLineIds.Count}");
        }

        private static string RegionName(CityData city) =>
            city != null && city.region != null ? city.region.Name : "?";
    }
}
