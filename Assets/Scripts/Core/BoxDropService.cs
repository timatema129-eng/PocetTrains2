using System.Collections.Generic;
using UnityEngine;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.Core
{
    /// <summary>
    /// Откуда берутся боксы (07.12, описание Артема). Боксы больше не продаются.
    ///
    /// • Обычный: после рейса (поезд доехал до конечной) с шансом commonBoxDropChance (20%) появляется
    ///   в случайном городе. Чтобы забрать — привези в этот город commonBoxClaimWagons вагонов.
    /// • Редкий: шанс rareBoxDropChance (5%), только после открытия региона rareBoxRegionId (Африка).
    ///   Срок годности: привези rareBoxClaimWagons вагонов за rareBoxLifetimeMinutes, иначе пропадёт.
    /// • Легендарный: не бокс. Кампания региона (RegionCampaign, «Помоги Африке: довези лекарства»):
    ///   привези wagonsRequired вагонов в города региона → готовый легендарный поезд.
    /// • Маглев-бокс региона: после кампании каждые maglevBoxEveryWagons вагонов, привезённых в регион.
    ///
    /// Найденный бокс лежит в Wallet.boxes; открыть его стоит доллары (PartsService.TryOpenBox).
    /// Из обычного и редкого бокса выпадают детали поездов всех открытых регионов: открыл регион —
    /// появился шанс получить его поезд (TrainData.regionId).
    /// </summary>
    public class BoxDropService
    {
        private readonly GameState state;
        private readonly GameDatabase db;
        private readonly IGameClock clock;
        private readonly GameEvents events;
        private readonly NetworkService network;
        private readonly PartsService parts;
        private readonly TrainService trains;
        private readonly System.Random random = new System.Random();

        public BoxDropService(GameState state, GameDatabase db, IGameClock clock, GameEvents events,
            NetworkService network, PartsService parts, TrainService trains)
        {
            this.state = state;
            this.db = db;
            this.clock = clock;
            this.events = events;
            this.network = network;
            this.parts = parts;
            this.trains = trains;
            if (state.boxDrops == null) state.boxDrops = new List<BoxDrop>();
            if (state.regionProgress == null) state.regionProgress = new List<RegionProgress>();
            events.TrainReachedStop += OnTrainReachedStop;
            events.WagonDelivered += OnWagonDelivered;
        }

        public IReadOnlyList<BoxDrop> Drops => state.boxDrops;

        public List<BoxDrop> GetDropsIn(string cityId)
        {
            var result = new List<BoxDrop>();
            foreach (BoxDrop d in state.boxDrops)
                if (d != null && d.cityId == cityId) result.Add(d);
            return result;
        }

        public BoxConfig GetBox(BoxDrop d) => d != null ? db.GetBox(d.boxId) : null;

        /// <summary>Сколько секунд осталось (-1 — бокс без срока).</summary>
        public float GetSecondsLeft(BoxDrop d)
        {
            if (d == null || d.endUnixMs <= 0) return -1f;
            return Mathf.Max(0f, (d.endUnixMs - clock.NowUnixMs) / 1000f);
        }

        /// <summary>«Редкий бокс в Лондоне: привези 2 вагона (1/2)» + срок, если есть.</summary>
        public string Describe(BoxDrop d)
        {
            BoxConfig box = GetBox(d);
            CityData city = db.GetCity(d.cityId);
            string text = Loc.T("drop.describe", box != null ? box.Name : d.boxId, city != null ? city.Name : d.cityId,
                d.required, d.progress);
            float s = GetSecondsLeft(d);
            if (s >= 0f)
            {
                int sec = Mathf.CeilToInt(s);
                text += " · " + Loc.T("drop.time_left", $"{sec / 3600}:{sec / 60 % 60:00}:{sec % 60:00}");
            }
            return text;
        }

        // ================= Регионы =================

        public RegionProgress GetProgress(string regionId)
        {
            foreach (RegionProgress p in state.regionProgress)
                if (p != null && p.regionId == regionId) return p;
            return null;
        }

        private RegionProgress GetOrCreateProgress(string regionId)
        {
            RegionProgress p = GetProgress(regionId);
            if (p == null)
            {
                p = new RegionProgress { regionId = regionId };
                state.regionProgress.Add(p);
            }
            return p;
        }

        /// <summary>Какой поезд даст кампания: указанный → легендарный этого региона → любой легендарный → лучший маглев.</summary>
        public TrainData GetCampaignTrain(RegionCampaign c)
        {
            if (c == null) return null;
            TrainData t = db.GetTrain(c.legendaryTrainId);
            if (t != null) return t;
            List<TrainData> legendary = db.GetTrainsOfRarity(TrainRarity.Legendary);
            foreach (TrainData l in legendary)
                if (l.regionId == c.regionId) return l;
            foreach (TrainData l in legendary)
                if (string.IsNullOrEmpty(l.regionId)) return l;
            if (legendary.Count > 0) return legendary[0];
            // Легендарных моделей пока нет — самый быстрый маглев (временно, пока Артем не добавит легендарные)
            TrainData best = null;
            foreach (TrainData m in db.GetTrainsOfRarity(TrainRarity.Maglev))
                if ((m.regionId == c.regionId || string.IsNullOrEmpty(m.regionId)) && (best == null || m.baseSpeed > best.baseSpeed))
                    best = m;
            return best;
        }

        // ================= Время =================

        /// <summary>Убрать просроченные боксы. Вызывается каждый кадр и после загрузки.</summary>
        public void Tick()
        {
            long now = clock.NowUnixMs;
            bool changed = false;
            for (int i = state.boxDrops.Count - 1; i >= 0; i--)
            {
                BoxDrop d = state.boxDrops[i];
                if (d == null || db.GetBox(d.boxId) == null || db.GetCity(d.cityId) == null ||
                    (d.endUnixMs > 0 && now >= d.endUnixMs))
                {
                    if (d != null) Debug.Log($"[Boxes] Бокс {d.boxId} в {d.cityId} пропал (срок вышел)");
                    state.boxDrops.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed) events.RaiseBoxDropsChanged();
        }

        // ================= Появление =================

        private void OnTrainReachedStop(TrainInstance train, CityData city, bool isFinal)
        {
            if (!isFinal) return;
            bool changed = false;
            // Редкий — только после Африки
            if (state.unlockedRegionIds.Contains(db.rareBoxRegionId) && random.NextDouble() < db.rareBoxDropChance)
                changed |= Spawn(TrainRarity.Rare, city);
            if (random.NextDouble() < db.commonBoxDropChance)
                changed |= Spawn(TrainRarity.Common, city);
            if (changed) events.RaiseBoxDropsChanged();
        }

        private BoxConfig FirstBoxOf(TrainRarity rarity)
        {
            foreach (BoxConfig b in db.boxes)
                if (b != null && b.rarity == rarity && string.IsNullOrEmpty(b.regionId) && !string.IsNullOrEmpty(b.boxId)) return b;
            return null;
        }

        /// <summary>Положить бокс в случайный город (не тот, где стоит поезд; лучше — с купленными линиями).</summary>
        public bool Spawn(TrainRarity rarity, CityData notHere)
        {
            if (state.boxDrops.Count >= db.maxBoxDropsOnMap) return false;
            BoxConfig box = FirstBoxOf(rarity);
            if (box == null) return false;

            var withLines = new List<CityData>();
            var accessible = new List<CityData>();
            foreach (CityData c in db.cities)
            {
                if (c == null || c == notHere || !network.IsCityAccessible(c) || GetDropsIn(c.cityId).Count > 0) continue;
                accessible.Add(c);
                foreach (RailwayLineData line in db.GetLines(c))
                    if (network.IsLineOwned(line)) { withLines.Add(c); break; }
            }
            List<CityData> pool = withLines.Count > 0 ? withLines : accessible;
            if (pool.Count == 0) return false;
            CityData city = pool[random.Next(pool.Count)];

            bool rare = rarity == TrainRarity.Rare;
            int lifetime = rare ? db.rareBoxLifetimeMinutes : db.commonBoxLifetimeMinutes;
            long now = clock.NowUnixMs;
            var d = new BoxDrop
            {
                dropId = state.NewInstanceId("drop"),
                boxId = box.boxId,
                cityId = city.cityId,
                required = Mathf.Max(1, rare ? db.rareBoxClaimWagons : db.commonBoxClaimWagons),
                startUnixMs = now,
                endUnixMs = lifetime > 0 ? now + lifetime * 60L * 1000L : 0
            };
            state.boxDrops.Add(d);
            Debug.Log($"[Boxes] Новый бокс: {Describe(d)}");
            return true;
        }

        // ================= Доставка =================

        private void OnWagonDelivered(WagonInstance wagon, CityData city, long income)
        {
            if (wagon == null || city == null) return;
            bool changed = false;
            long now = clock.NowUnixMs;

            // Бокс в этом городе: вагон засчитывается
            for (int i = state.boxDrops.Count - 1; i >= 0; i--)
            {
                BoxDrop d = state.boxDrops[i];
                if (d == null || d.cityId != city.cityId) continue;
                if (d.endUnixMs > 0 && now >= d.endUnixMs) continue;
                d.progress++;
                changed = true;
                if (d.progress >= d.required)
                {
                    state.boxDrops.RemoveAt(i);
                    parts.AddBox(d.boxId);
                    Debug.Log($"[Boxes] Бокс {d.boxId} забран в {city.Name}");
                }
            }

            // Работа в регионе: кампания, потом маглев-боксы
            RegionData region = city.region;
            if (region != null && network.IsRegionUnlocked(region))
            {
                RegionProgress p = GetOrCreateProgress(region.regionId);
                RegionCampaign c = db.GetCampaign(region.regionId);
                if (c != null && !p.campaignDone)
                {
                    p.campaignProgress++;
                    changed = true;
                    if (p.campaignProgress >= c.wagonsRequired)
                    {
                        p.campaignDone = true;
                        TrainData model = GetCampaignTrain(c);
                        if (model != null)
                        {
                            TrainInstance t = trains.CreateTrain(model, city);
                            Debug.Log($"[Boxes] Кампания «{c.Name}» выполнена: готовый поезд «{model.Name}» в {city.Name}");
                            events.RaiseTrainAssembled(t);
                            events.RaisePartsChanged();
                        }
                        else Debug.LogWarning($"[Boxes] Кампания «{c.Name}» выполнена, но в GameDatabase нет поезда для награды");
                    }
                }
                else if (c == null || p.campaignDone)
                {
                    p.wagonsSinceMaglevBox++;
                    changed = true;
                    if (p.wagonsSinceMaglevBox >= db.maglevBoxEveryWagons)
                    {
                        p.wagonsSinceMaglevBox = 0;
                        p.maglevBoxesEarned++;
                        parts.AddBox(GameDatabase.MaglevBoxId(region.regionId));
                        Debug.Log($"[Boxes] {db.maglevBoxEveryWagons} вагонов в регионе {region.Name}: маглев-бокс региона");
                    }
                }
            }

            if (changed) events.RaiseBoxDropsChanged();
        }
    }
}
