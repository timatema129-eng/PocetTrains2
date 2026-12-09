using System.Collections.Generic;
using UnityEngine;
using TrainManager.Data;

namespace TrainManager.Core
{
    /// <summary>Предложение купить вагон в город назначения.</summary>
    public struct WagonOffer
    {
        /// <summary>Позиция в списке станции (0..N-1). Купленная позиция через 20–60 с заполняется новым вагоном.</summary>
        public int slot;
        /// <summary>Какой именно это вагон (позиция:поколение:номер покупки) — чтобы не купить уже сменившийся.</summary>
        public string key;
        public WagonData type;
        public CityData origin;
        public CityData destination;
        public float distanceKm;
        /// <summary>Город назначения на ветке поезда, которая проходит через станцию (дешевле).</summary>
        public bool onLine;
        /// <summary>Вагон за доллары (Ф-4): цена в priceDollars, доход выше обычного.</summary>
        public bool forDollars;
        /// <summary>Цена в монетах (0 у вагона за доллары).</summary>
        public long price;
        public long priceDollars;
        /// <summary>Доход в монетах (0 у вагона за доллары).</summary>
        public long income;
        /// <summary>Доход в долларах (только у вагона за доллары).</summary>
        public long incomeDollars;

        /// <summary>Чистая прибыль, если довезти: доход минус цена — в монетах, у вагона за доллары — в долларах.</summary>
        public long Profit => forDollars ? incomeDollars - priceDollars : income - price;
    }

    /// <summary>
    /// Вагоны: покупка, прицепка/отцепка, склад станции и автоматическая выгрузка.
    /// Правила:
    /// - вагон всегда ровно в одном месте (склад станции или поезд);
    /// - прицепить/отцепить можно только у поезда, который стоит в этом городе;
    /// - лимит состава — maxWagons модели; лимит склада — stationBaseSlots + докупленные места;
    /// - на каждой остановке маршрута выгружаются ТОЛЬКО вагоны, назначенные в этот город;
    /// - на станции всегда есть вагоны: позиции списка сменяются по одной, купленная заполняется через 20–60 с (GetOffers).
    /// Цены и доход — WagonPricing (по линии / вне линии, ±30 %, правило «в ноль»), числа в GameDatabase.
    /// </summary>
    public class WagonService
    {
        private readonly GameState state;
        private readonly GameDatabase db;
        private readonly WalletService wallet;
        private readonly GameEvents events;
        private readonly IGameClock clock;
        private readonly FuelService fuel;
        private readonly NetworkService network;

        public WagonService(GameState state, GameDatabase db, WalletService wallet, GameEvents events, IGameClock clock,
            FuelService fuel, NetworkService network)
        {
            this.network = network;
            this.state = state;
            this.db = db;
            this.wallet = wallet;
            this.events = events;
            this.clock = clock;
            this.fuel = fuel;

            events.TrainReachedStop += OnTrainReachedStop;
            events.TrainDeparted += OnTrainDeparted; // поезд уехал — список вагонов станции сразу пополняется
            events.RegionUnlocked += OnRegionUnlocked;
            events.LineBought += line => nearestCache.Clear(); // новая дорога — новые города, куда можно везти
        }

        // ================= Где какие вагоны =================

        public List<WagonInstance> GetTrainWagons(TrainInstance train)
        {
            var result = new List<WagonInstance>();
            if (train == null) return result;

            foreach (string id in train.wagonIds)
            {
                WagonInstance w = state.FindWagon(id);
                if (w != null) result.Add(w);
            }
            return result;
        }

        public List<WagonInstance> GetStationWagons(string cityId)
        {
            var result = new List<WagonInstance>();
            foreach (WagonInstance w in state.wagons)
            {
                if (w != null && w.location == WagonLocation.Station && w.locationId == cityId)
                    result.Add(w);
            }
            return result;
        }

        /// <summary>Сколько мест в составе занято (каждый вагон — 1 место, включая топливные и двигатели).</summary>
        public int GetTrainUsedSlots(TrainInstance train) => train != null ? train.wagonIds.Count : 0;

        /// <summary>
        /// Сколько вагонов поезд может тянуть: maxWagons модели + вагоны-двигатели × wagonsPerExtraEngine.
        /// Сам вагон-двигатель тоже занимает 1 место.
        /// </summary>
        public int GetTrainCapacity(TrainInstance train)
        {
            TrainData model = train != null ? db.GetTrain(train.modelId) : null;
            if (model == null) return 0;
            return model.maxWagons + fuel.CountWagons(train, WagonKind.Engine) * model.wagonsPerExtraEngine;
        }

        /// <summary>Тип вагона (грузовой / топливный / двигатель).</summary>
        public WagonData GetWagonType(WagonInstance wagon) => wagon != null ? db.GetWagonType(wagon.wagonTypeId) : null;

        /// <summary>
        /// Можно ли прицепить ещё один вагон такого типа: есть место в составе и не превышен лимит модели
        /// по топливным вагонам и двигателям. Поезд должен стоять в городе cityId.
        /// </summary>
        public bool CanTrainTake(TrainInstance train, WagonData type, string cityId, out string reason)
        {
            if (train == null || train.IsMoving || train.currentCityId != cityId)
            {
                reason = "поезд не стоит в этом городе";
                return false;
            }
            if (GetTrainUsedSlots(train) >= GetTrainCapacity(train))
            {
                reason = "состав полон";
                return false;
            }

            TrainData model = db.GetTrain(train.modelId);
            if (type != null && model != null)
            {
                if (type.kind == WagonKind.Fuel && fuel.CountWagons(train, WagonKind.Fuel) >= model.maxFuelWagons)
                {
                    reason = $"у этой модели максимум {model.maxFuelWagons} топливных вагонов";
                    return false;
                }
                if (type.kind == WagonKind.Engine && fuel.CountWagons(train, WagonKind.Engine) >= model.maxExtraEngines)
                {
                    reason = $"у этой модели максимум {model.maxExtraEngines} дополнительных двигателей";
                    return false;
                }
            }

            reason = null;
            return true;
        }

        public int GetStationCapacity(string cityId)
        {
            int extra = 0;
            foreach (StationState st in state.stations)
            {
                if (st != null && st.cityId == cityId)
                {
                    extra = st.extraSlots;
                    break;
                }
            }
            return db.stationBaseSlots + extra;
        }

        public int GetStationUsedSlots(string cityId) => GetStationWagons(cityId).Count;

        // ================= Цены и предложения =================

        /// <summary>Ветки поездов — чтобы понять, «по линии» вагон или нет. Выставляет GameRoot после создания.</summary>
        public BranchService Branches { get; set; }

        /// <summary>Норма цены вагона (без разброса и без «по линии / вне линии»): для продажи старых вагонов и тестов.</summary>
        public long GetPrice(WagonData type, CityData origin, CityData destination)
        {
            float km = Geo.DistanceKm(origin, destination);
            return (long)Mathf.Round(WagonPricing.NormPrice(db, type, km));
        }

        /// <summary>Доход за доставку (не ниже границы «в ноль», см. WagonPricing).</summary>
        public long GetIncome(WagonData type, CityData origin, CityData destination) =>
            WagonPricing.Income(db, type, Geo.DistanceKm(origin, destination));

        /// <summary>Номер периода бонуса станции (меняется раз в wagonOfferRefreshMinutes). Вагоны с 09.12 от него не зависят.</summary>
        public long CurrentOfferPeriod
        {
            get
            {
                long periodMs = (long)Mathf.Max(1, db.wagonOfferRefreshMinutes) * 60L * 1000L;
                return clock.NowUnixMs / periodMs;
            }
        }

        /// <summary>
        /// Через сколько секунд в списке станции что-то сменится: появится вагон на месте купленного
        /// или позиция заменится новым предложением.
        /// </summary>
        public float SecondsToNextOffer(CityData city)
        {
            if (city == null) return 0f;
            long now = clock.NowUnixMs;
            long best = long.MaxValue;
            StationState st = FindStation(city.cityId);
            for (int slot = 0; slot < db.wagonOfferCount; slot++)
            {
                SlotTiming(city.cityId, slot, now, out long gen, out long genEndMs);
                best = System.Math.Min(best, genEndMs - now);
                OfferSlotState s = FindSlot(st, slot);
                if (s != null && s.gen == gen)
                {
                    long ready = RespawnAt(city.cityId, slot, s);
                    if (ready > now) best = System.Math.Min(best, ready - now);
                }
            }
            return best == long.MaxValue ? 0f : Mathf.Max(0f, best / 1000f);
        }

        /// <summary>
        /// Список вагонов станции (пакет 3, решение Артема 08.12). На станции всегда есть вагоны:
        /// - у каждой позиции своё время жизни (wagonOfferLifeMinutesMin..Max), позиции сменяются по одной, а не разом;
        /// - купленная позиция через 20–60 с заполняется новым вагоном; после отправления поезда — сразу;
        /// - вагоны «по линии» (назначение на ветке, которая проходит через станцию) дешевле, «вне линии» — дороже,
        ///   цена ±30 %; с некоторым шансом — вагон за доллары.
        /// Случайность «зерновая»: город + позиция + поколение + номер покупки дают всегда один и тот же вагон,
        /// поэтому список не нужно сохранять и он не меняется после перезапуска. Склад станции не трогается.
        /// </summary>
        public List<WagonOffer> GetOffers(CityData city)
        {
            var result = new List<WagonOffer>();
            WagonData type = db.DefaultCargoWagon;
            if (city == null || type == null || !network.IsCityAccessible(city)) return result;

            List<CityData> nearest = GetNearestCities(city);
            List<CityData> onLine = GetOnLineCities(city);
            var offLine = new List<CityData>();
            foreach (CityData c in nearest)
                if (!onLine.Contains(c)) offLine.Add(c);
            if (onLine.Count == 0 && offLine.Count == 0) return result;

            long now = clock.NowUnixMs;
            StationState st = FindStation(city.cityId);
            for (int slot = 0; slot < db.wagonOfferCount; slot++)
            {
                SlotTiming(city.cityId, slot, now, out long gen, out _);
                int variant = 0;
                OfferSlotState s = FindSlot(st, slot);
                if (s != null && s.gen == gen)
                {
                    if (RespawnAt(city.cityId, slot, s) > now) continue; // купили — новый вагон ещё не подъехал
                    variant = s.taken;
                }
                result.Add(MakeOffer(city, type, slot, gen, variant, onLine, offLine));
            }
            return result;
        }

        private WagonOffer MakeOffer(CityData city, WagonData type, int slot, long gen, int variant,
            List<CityData> onLine, List<CityData> offLine)
        {
            var random = new System.Random(Seed(city.cityId + "#" + slot + "#" + variant, gen));
            // Все броски делаются всегда в одном порядке — так вагон позиции не «прыгает» от изменения пулов
            double dollarRoll = random.NextDouble();
            double lineRoll = random.NextDouble();
            double pick = random.NextDouble();
            float spread = (float)(random.NextDouble() * 2.0 - 1.0);

            bool wantOnLine = slot < db.wagonOnLineGuaranteed || lineRoll < db.wagonOnLineShare;
            bool isOnLine = onLine.Count > 0 && (wantOnLine || offLine.Count == 0);
            List<CityData> pool = isOnLine ? onLine : offLine;
            CityData dest = pool[Mathf.Min(pool.Count - 1, (int)(pick * pool.Count))];
            float km = Geo.DistanceKm(city, dest);
            bool forDollars = dollarRoll < WagonPricing.DollarChance(db);

            return new WagonOffer
            {
                slot = slot,
                key = $"{slot}:{gen}:{variant}",
                type = type,
                origin = city,
                destination = dest,
                distanceKm = km,
                onLine = isOnLine,
                forDollars = forDollars,
                price = forDollars ? 0 : WagonPricing.Price(db, type, km, isOnLine, spread),
                priceDollars = forDollars ? WagonPricing.DollarPrice(db, type, km) : 0,
                income = forDollars ? 0 : WagonPricing.Income(db, type, km),
                incomeDollars = forDollars ? WagonPricing.DollarIncome(db, type, km) : 0
            };
        }

        /// <summary>
        /// Города «по линии» для станции: все города веток, которые проходят через неё (кроме неё самой)
        /// и куда можно довезти вагон.
        /// </summary>
        private List<CityData> GetOnLineCities(CityData city)
        {
            var result = new List<CityData>();
            if (Branches == null) return result;
            foreach (TrainInstance train in state.trains)
            {
                if (train == null || train.inDepot || !Branches.Contains(train, city.cityId)) continue;
                foreach (string id in Branches.GetBranch(train))
                {
                    if (id == city.cityId) continue;
                    CityData c = db.GetCity(id);
                    if (c != null && !result.Contains(c) && network.IsCityAccessible(c)) result.Add(c);
                }
            }
            result.Sort((a, b) => string.CompareOrdinal(a.cityId, b.cityId)); // порядок не зависит от порядка поездов
            return result;
        }

        /// <summary>Поколение позиции и когда оно кончится. У каждой позиции свой срок жизни и сдвиг.</summary>
        private void SlotTiming(string cityId, int slot, long now, out long gen, out long genEndMs)
        {
            var r = new System.Random(Seed(cityId + "@" + slot, 0));
            float minMin = Mathf.Max(1, db.wagonOfferLifeMinutesMin);
            float maxMin = Mathf.Max(minMin, db.wagonOfferLifeMinutesMax);
            long lifeMs = (long)(Mathf.Lerp(minMin, maxMin, (float)r.NextDouble()) * 60000f);
            long phase = (long)(r.NextDouble() * lifeMs);
            gen = (now + phase) / lifeMs;
            genEndMs = (gen + 1) * lifeMs - phase;
        }

        /// <summary>Когда на месте купленного вагона появится новый (Unix мс).</summary>
        private long RespawnAt(string cityId, int slot, OfferSlotState s)
        {
            if (s.boughtAtUnixMs <= 0) return 0;
            var r = new System.Random(Seed(cityId + "$" + slot + "$" + s.taken, s.gen));
            int min = Mathf.Max(0, db.wagonRespawnSecondsMin);
            int max = Mathf.Max(min, db.wagonRespawnSecondsMax);
            return s.boughtAtUnixMs + r.Next(min, max + 1) * 1000L;
        }

        private StationState FindStation(string cityId)
        {
            foreach (StationState st in state.stations)
                if (st != null && st.cityId == cityId) return st;
            return null;
        }

        private static OfferSlotState FindSlot(StationState st, int slot)
        {
            if (st == null || st.offerSlots == null) return null;
            foreach (OfferSlotState s in st.offerSlots)
                if (s != null && s.slot == slot) return s;
            return null;
        }

        /// <summary>Предложение ещё в списке (его не купили и позиция не сменилась)?</summary>
        private bool IsOfferCurrent(WagonOffer offer)
        {
            foreach (WagonOffer o in GetOffers(offer.origin))
                if (o.key == offer.key) return true;
            return false;
        }

        private void MarkBought(string cityId, WagonOffer offer)
        {
            StationState st = state.GetOrCreateStation(cityId);
            if (st.offerSlots == null) st.offerSlots = new List<OfferSlotState>();
            SlotTiming(cityId, offer.slot, clock.NowUnixMs, out long gen, out _);
            OfferSlotState s = FindSlot(st, offer.slot);
            if (s == null)
            {
                s = new OfferSlotState { slot = offer.slot };
                st.offerSlots.Add(s);
            }
            if (s.gen != gen)
            {
                s.gen = gen;
                s.taken = 0;
            }
            s.taken++;
            s.boughtAtUnixMs = clock.NowUnixMs;
        }

        /// <summary>Поезд уехал со станции — купленные позиции заполняются сразу, без ожидания.</summary>
        private void OnTrainDeparted(TrainInstance train, TripState trip)
        {
            if (trip == null || trip.stopIds == null || trip.stopIds.Count == 0) return;
            StationState st = FindStation(trip.stopIds[0]);
            if (st == null || st.offerSlots == null) return;
            foreach (OfferSlotState s in st.offerSlots)
                if (s != null) s.boughtAtUnixMs = 0;
            events.RaiseStationChanged(db.GetCity(trip.stopIds[0]));
        }

        private readonly Dictionary<CityData, List<CityData>> nearestCache = new Dictionary<CityData, List<CityData>>();

        /// <summary>Открыт новый регион — ближайшие доступные города надо пересчитать.</summary>
        private void OnRegionUnlocked(RegionData region) => nearestCache.Clear();

        /// <summary>
        /// Города, куда вагон реально можно довезти: до них есть путь по КУПЛЕННЫМ дорогам.
        /// Из них берутся ближайшие (wagonOfferPool штук). Пересчитывается после покупки дороги.
        /// </summary>
        private List<CityData> GetNearestCities(CityData city)
        {
            if (nearestCache.TryGetValue(city, out List<CityData> cached)) return cached;

            // Обход сети купленных дорог от города
            var pool = new List<CityData>();
            var visited = new HashSet<CityData> { city };
            var queue = new Queue<CityData>();
            queue.Enqueue(city);
            while (queue.Count > 0)
            {
                CityData current = queue.Dequeue();
                foreach (RailwayLineData line in db.GetLines(current))
                {
                    if (!network.IsLineOwned(line)) continue;
                    CityData next = line.cityA == current ? line.cityB : line.cityA;
                    if (next == null || !visited.Add(next)) continue;
                    queue.Enqueue(next);
                    if (network.IsCityAccessible(next)) pool.Add(next);
                }
            }
            pool.Sort((a, b) => Geo.DistanceKm(city, a).CompareTo(Geo.DistanceKm(city, b)));
            if (pool.Count > db.wagonOfferPool) pool.RemoveRange(db.wagonOfferPool, pool.Count - db.wagonOfferPool);

            nearestCache[city] = pool;
            return pool;
        }

        /// <summary>Стабильное зерно из ID города и номера периода (string.GetHashCode не стабилен между запусками).</summary>
        public static int Seed(string text, long period)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char ch in text)
                {
                    hash ^= ch;
                    hash *= 16777619;
                }
                hash ^= (uint)period;
                hash *= 16777619;
                hash ^= (uint)(period >> 32);
                hash *= 16777619;
                return (int)(hash & 0x7FFFFFFF);
            }
        }

        // ================= Склад станции: расширение =================

        public long GetExpandPrice(string cityId)
        {
            int expansions = 0;
            foreach (StationState st in state.stations)
            {
                if (st != null && st.cityId == cityId)
                {
                    expansions = st.expansions;
                    break;
                }
            }
            return db.stationExpandPriceDollars + (long)db.stationExpandPriceStep * expansions;
        }

        /// <summary>Расширить склад станции на stationExpandSlots мест за доллары.</summary>
        public bool TryExpandStation(CityData city)
        {
            if (city == null) return false;

            long price = GetExpandPrice(city.cityId);
            if (!wallet.TrySpend(Currency.Dollars, price, $"расширение склада {city.Name}"))
                return false;

            StationState st = state.GetOrCreateStation(city.cityId);
            st.extraSlots += db.stationExpandSlots;
            st.expansions++;
            Debug.Log($"[Station] Склад {city.Name} расширен: {GetStationCapacity(city.cityId)} мест");
            events.RaiseStationChanged(city);
            return true;
        }

        // ================= Покупка =================

        /// <summary>
        /// Можно ли купить вагон: хватает монет и есть место — в поезде, который стоит в городе, или на складе станции.
        /// </summary>
        public bool CanBuy(WagonOffer offer, TrainInstance trainHere, out string reason)
        {
            if (offer.type == null || offer.origin == null || offer.destination == null)
            {
                reason = "предложение не настроено";
                return false;
            }
            if (!IsOfferCurrent(offer))
            {
                reason = "этот вагон уже куплен или сменился";
                return false;
            }
            if (offer.origin == offer.destination)
            {
                reason = "город назначения совпадает с городом покупки";
                return false;
            }
            if (offer.forDollars ? !wallet.CanAfford(Currency.Dollars, offer.priceDollars) : !wallet.CanAfford(Currency.Coins, offer.price))
            {
                reason = offer.forDollars ? $"не хватает долларов ({offer.priceDollars})" : $"не хватает монет ({offer.price})";
                return false;
            }
            if (!HasTrainSpace(trainHere, offer.origin.cityId) && !HasStationSpace(offer.origin.cityId))
            {
                reason = "нет места ни в поезде, ни на складе станции";
                return false;
            }
            reason = null;
            return true;
        }

        /// <summary>
        /// Купить вагон. Сначала пробует прицепить к поезду trainHere, если места нет — кладёт на склад станции.
        /// </summary>
        public WagonInstance TryBuy(WagonOffer offer, TrainInstance trainHere)
        {
            if (!CanBuy(offer, trainHere, out string reason))
            {
                Debug.LogWarning($"[Wagon] Покупка невозможна: {reason}");
                return null;
            }
            bool paid = offer.forDollars
                ? wallet.TrySpend(Currency.Dollars, offer.priceDollars, $"вагон за $ → {offer.destination.Name}")
                : wallet.TrySpend(Currency.Coins, offer.price, $"вагон → {offer.destination.Name}");
            if (!paid) return null;

            var wagon = new WagonInstance
            {
                instanceId = state.NewInstanceId("wagon"),
                wagonTypeId = offer.type.wagonTypeId,
                destinationCityId = offer.destination.cityId,
                originCityId = offer.origin.cityId,
                incomeCoins = offer.income,
                paidCoins = offer.price,
                paidDollars = offer.priceDollars,
                incomeDollars = offer.incomeDollars
            };
            state.wagons.Add(wagon);
            MarkBought(offer.origin.cityId, offer);

            if (HasTrainSpace(trainHere, offer.origin.cityId))
                PutOnTrain(wagon, trainHere);
            else
                PutOnStation(wagon, offer.origin.cityId);

            Debug.Log($"[Wagon] Куплен вагон → {offer.destination.Name} ({wagon.instanceId}), " +
                      $"{(wagon.location == WagonLocation.Train ? "прицеплен к поезду" : "на складе станции")}, " +
                      $"доход при доставке {wagon.incomeCoins}");
            events.RaiseWagonBought(wagon);
            return wagon;
        }

        // ================= Прицепка / отцепка =================

        /// <summary>Отцепить вагон от поезда на склад станции, где поезд стоит.</summary>
        public bool TryDetach(TrainInstance train, WagonInstance wagon)
        {
            if (train == null || wagon == null || wagon.location != WagonLocation.Train || wagon.locationId != train.instanceId)
            {
                Debug.LogWarning("[Wagon] Этот вагон не в этом поезде");
                return false;
            }
            if (train.IsMoving || string.IsNullOrEmpty(train.currentCityId))
            {
                Debug.LogWarning("[Wagon] Отцепить можно только у стоящего поезда");
                return false;
            }
            if (!HasStationSpace(train.currentCityId))
            {
                Debug.LogWarning("[Wagon] На складе станции нет места");
                return false;
            }

            if (!CanDetach(train, wagon, out string reason))
            {
                Debug.LogWarning($"[Wagon] Отцепить нельзя: {reason}");
                return false;
            }

            train.wagonIds.Remove(wagon.instanceId);
            PutOnStation(wagon, train.currentCityId);
            fuel.ClampToCapacity(train); // если отцепили топливный вагон
            events.RaiseWagonMoved(wagon);
            return true;
        }

        /// <summary>Сколько свободных мест на складе станции.</summary>
        public int GetStationFreeSlots(string cityId) =>
            Mathf.Max(0, GetStationCapacity(cityId) - GetStationUsedSlots(cityId));

        /// <summary>
        /// Снять ВСЕ вагоны поезда на склад станции, где он стоит (для депо и замены поезда).
        /// Проверку места делает вызывающий (DepotService). Возвращает снятые вагоны.
        /// </summary>
        public List<WagonInstance> UnloadAllToStation(TrainInstance train)
        {
            var moved = new List<WagonInstance>();
            if (train == null || train.IsMoving || string.IsNullOrEmpty(train.currentCityId)) return moved;
            foreach (string id in new List<string>(train.wagonIds))
            {
                WagonInstance wagon = state.FindWagon(id);
                train.wagonIds.Remove(id);
                if (wagon == null) continue;
                PutOnStation(wagon, train.currentCityId);
                moved.Add(wagon);
                events.RaiseWagonMoved(wagon);
            }
            fuel.ClampToCapacity(train);
            return moved;
        }

        /// <summary>
        /// Вагон-двигатель нельзя отцепить, если без него вагонов окажется больше, чем поезд может тянуть.
        /// </summary>
        public bool CanDetach(TrainInstance train, WagonInstance wagon, out string reason)
        {
            WagonData type = GetWagonType(wagon);
            TrainData model = train != null ? db.GetTrain(train.modelId) : null;
            if (type != null && model != null && type.kind == WagonKind.Engine)
            {
                int capacityAfter = GetTrainCapacity(train) - model.wagonsPerExtraEngine;
                int usedAfter = GetTrainUsedSlots(train) - 1;
                if (usedAfter > capacityAfter)
                {
                    reason = "без этого двигателя поезд не утянет текущий состав — сначала отцепи другие вагоны";
                    return false;
                }
            }
            reason = null;
            return true;
        }

        // ================= Служебные вагоны (топливный, двигатель) =================

        /// <summary>Купить служебный вагон и сразу прицепить к поезду, который стоит в городе.</summary>
        public bool CanBuyService(WagonData type, TrainInstance train, out string reason)
        {
            if (type == null || type.kind == WagonKind.Cargo)
            {
                reason = "это не служебный вагон";
                return false;
            }
            if (train == null || string.IsNullOrEmpty(train.currentCityId))
            {
                reason = "нет поезда на станции";
                return false;
            }
            if (!CanTrainTake(train, type, train.currentCityId, out reason)) return false;
            if (!wallet.CanAfford(Currency.Coins, type.fixedPriceCoins))
            {
                reason = $"не хватает монет ({type.fixedPriceCoins})";
                return false;
            }
            reason = null;
            return true;
        }

        public WagonInstance TryBuyService(WagonData type, TrainInstance train)
        {
            if (!CanBuyService(type, train, out string reason))
            {
                Debug.LogWarning($"[Wagon] Покупка невозможна: {reason}");
                return null;
            }
            if (!wallet.TrySpend(Currency.Coins, type.fixedPriceCoins, type.Name)) return null;

            var wagon = new WagonInstance
            {
                instanceId = state.NewInstanceId("wagon"),
                wagonTypeId = type.wagonTypeId,
                destinationCityId = "", // служебный вагон никуда не выгружается
                originCityId = train.currentCityId,
                paidCoins = type.fixedPriceCoins
            };
            state.wagons.Add(wagon);
            PutOnTrain(wagon, train);
            fuel.UpdateOutOfFuel(train);

            Debug.Log($"[Wagon] Куплен и прицеплен «{type.Name}» ({wagon.instanceId})");
            events.RaiseWagonBought(wagon);
            return wagon;
        }

        // ================= Продажа =================

        /// <summary>За сколько монет можно продать вагон (доля от цены покупки).</summary>
        public long GetSellPrice(WagonInstance wagon)
        {
            if (wagon == null) return 0;
            // Вагон за доллары продаётся за монеты: доллары × курс-ориентир из базы × доля продажи
            if (wagon.paidDollars > 0)
                return (long)Mathf.Floor(wagon.paidDollars * WagonPricing.AverageRate(db) * db.wagonSellShare);
            long paid = wagon.paidCoins;
            if (paid <= 0)
            {
                // Старое сохранение: цену покупки не знаем — считаем, как считали бы сейчас
                WagonData type = GetWagonType(wagon);
                if (type != null && type.kind != WagonKind.Cargo) paid = type.fixedPriceCoins;
                else paid = GetPrice(type, db.GetCity(wagon.originCityId), db.GetCity(wagon.destinationCityId));
            }
            return (long)Mathf.Floor(paid * db.wagonSellShare);
        }

        /// <summary>Продать вагон со склада станции (вагон удаляется).</summary>
        public bool TrySell(WagonInstance wagon)
        {
            if (wagon == null || wagon.location != WagonLocation.Station || state.FindWagon(wagon.instanceId) == null)
            {
                Debug.LogWarning("[Wagon] Продать можно только вагон со склада станции");
                return false;
            }
            long price = GetSellPrice(wagon);
            string cityId = wagon.locationId;
            state.wagons.Remove(wagon);
            wallet.Add(Currency.Coins, price, $"продажа вагона {wagon.instanceId}");
            Debug.Log($"[Wagon] Продан вагон {wagon.instanceId} за {price}");
            events.RaiseStationChanged(db.GetCity(cityId));
            return true;
        }

        /// <summary>Прицепить вагон со склада станции к поезду, который стоит в этом городе.</summary>
        public bool TryAttach(TrainInstance train, WagonInstance wagon)
        {
            if (train == null || wagon == null || wagon.location != WagonLocation.Station)
            {
                Debug.LogWarning("[Wagon] Вагон не на складе станции");
                return false;
            }
            if (!CanTrainTake(train, GetWagonType(wagon), wagon.locationId, out string reason))
            {
                Debug.LogWarning($"[Wagon] Прицепить нельзя: {reason}");
                return false;
            }

            PutOnTrain(wagon, train);
            events.RaiseWagonMoved(wagon);
            return true;
        }

        // ================= Выгрузка =================

        /// <summary>Поезд доехал до города маршрута — выгрузить вагоны, назначенные сюда.</summary>
        private void OnTrainReachedStop(TrainInstance train, CityData city, bool isFinal)
        {
            if (train == null || city == null) return;

            for (int i = train.wagonIds.Count - 1; i >= 0; i--)
            {
                WagonInstance wagon = state.FindWagon(train.wagonIds[i]);
                if (wagon == null)
                {
                    train.wagonIds.RemoveAt(i); // ссылка на несуществующий вагон — чистим
                    continue;
                }
                if (string.IsNullOrEmpty(wagon.destinationCityId) || wagon.destinationCityId != city.cityId) continue;

                train.wagonIds.RemoveAt(i);
                state.wagons.Remove(wagon);
                if (wagon.incomeDollars > 0)
                    wallet.Add(Currency.Dollars, wagon.incomeDollars, $"доставка вагона за $ в {city.Name}");
                if (wagon.incomeCoins > 0)
                    wallet.Add(Currency.Coins, wagon.incomeCoins, $"доставка в {city.Name}");
                Debug.Log($"[Wagon] Вагон {wagon.instanceId} выгружен в {city.Name}, +{wagon.incomeCoins} монет, +{wagon.incomeDollars} $");
                events.RaiseWagonDelivered(wagon, city, wagon.incomeCoins);
            }
        }

        // ================= Внутреннее =================

        // ================= Для теста =================

        /// <summary>
        /// ДЛЯ ТЕСТА: бесплатно прицепить к поезду до count грузовых вагонов в соседние города
        /// (по купленным линиям из города, где стоит поезд). Возвращает, сколько вагонов прицеплено.
        /// </summary>
        public int GiveTestWagons(TrainInstance train, CityData city, int count)
        {
            WagonData cargo = db.DefaultCargoWagon;
            if (train == null || city == null || cargo == null || count <= 0) return 0;

            var targets = new List<CityData>();
            foreach (RailwayLineData line in db.GetLines(city))
            {
                if (!network.IsLineOwned(line)) continue;
                CityData other = line.cityA == city ? line.cityB : line.cityA;
                if (other != null && !targets.Contains(other)) targets.Add(other);
            }
            if (targets.Count == 0) return 0;

            int given = 0;
            for (int i = 0; i < count; i++)
            {
                if (!CanTrainTake(train, cargo, city.cityId, out _)) break;
                CityData destination = targets[(state.trains.IndexOf(train) + i) % targets.Count];
                var wagon = new WagonInstance
                {
                    instanceId = state.NewInstanceId("wagon"),
                    wagonTypeId = cargo.wagonTypeId,
                    destinationCityId = destination.cityId,
                    originCityId = city.cityId,
                    incomeCoins = GetIncome(cargo, city, destination),
                    paidCoins = 0
                };
                state.wagons.Add(wagon);
                PutOnTrain(wagon, train);
                given++;
            }
            if (given > 0) fuel.UpdateOutOfFuel(train);
            return given;
        }

        private bool HasTrainSpace(TrainInstance train, string cityId) =>
            CanTrainTake(train, db.DefaultCargoWagon, cityId, out _);

        private bool HasStationSpace(string cityId) => GetStationUsedSlots(cityId) < GetStationCapacity(cityId);

        private static void PutOnTrain(WagonInstance wagon, TrainInstance train)
        {
            wagon.location = WagonLocation.Train;
            wagon.locationId = train.instanceId;
            if (!train.wagonIds.Contains(wagon.instanceId))
                train.wagonIds.Add(wagon.instanceId);
        }

        private static void PutOnStation(WagonInstance wagon, string cityId)
        {
            wagon.location = WagonLocation.Station;
            wagon.locationId = cityId;
        }
    }
}
