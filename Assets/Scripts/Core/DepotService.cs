using System.Collections.Generic;
using UnityEngine;
using TrainManager.Data;
using TrainManager.Localization;
using TrainManager.Trains;

namespace TrainManager.Core
{
    /// <summary>
    /// Депо — хранилище собранных поездов (Артем, 07.12).
    /// Правила:
    /// - собранный из деталей поезд попадает в депо, а не на карту;
    /// - поставить поезд из депо можно в любой открытый город — платно, и каждая следующая установка дороже;
    /// - замена: поезд, который стоит на своей ветке, уходит в депо, а поезд из депо встаёт на его место
    ///   и забирает его ветку и цвет — тоже платно (по той же растущей цене);
    /// - снять поезд с карты в депо (без замены) — бесплатно; его ветка освобождается;
    /// - снять или заменить можно только стоящий поезд; его вагоны уходят на склад станции,
    ///   поэтому на складе должно хватить мест (Артем, 08.12). При замене вагоны сразу цепляются к новому поезду,
    ///   сколько влезет (сначала двигатели, потом топливные, потом грузовые), остальные остаются на складе.
    /// Цены — [ПРЕДЛОЖЕНИЕ]: 200 монет × 1.5^(сколько раз уже ставили), округление до 10.
    /// </summary>
    public class DepotService
    {
        /// <summary>Цена первой установки, монет. [ПРЕДЛОЖЕНИЕ]</summary>
        public const float PlaceBaseCoins = 200f;
        /// <summary>Во сколько раз дорожает каждая следующая установка. [ПРЕДЛОЖЕНИЕ]</summary>
        public const float PlaceGrowth = 1.5f;

        private readonly GameState state;
        private readonly WalletService wallet;
        private readonly NetworkService network;
        private readonly BranchService branches;
        private readonly GameEvents events;
        private readonly System.Func<WagonService> wagons; // WagonService создаётся позже DepotService

        public DepotService(GameState state, WalletService wallet, NetworkService network,
            BranchService branches, GameEvents events, System.Func<WagonService> wagons)
        {
            this.wagons = wagons;
            this.state = state;
            this.wallet = wallet;
            this.network = network;
            this.branches = branches;
            this.events = events;

            // Собранный из деталей поезд — сразу в депо
            events.TrainAssembled += PutInDepot;
        }

        // ================= Чтение =================

        public List<TrainInstance> GetDepotTrains()
        {
            var result = new List<TrainInstance>();
            foreach (TrainInstance t in state.trains)
                if (t != null && t.inDepot) result.Add(t);
            return result;
        }

        public int CountOnMap()
        {
            int n = 0;
            foreach (TrainInstance t in state.trains)
                if (t != null && !t.inDepot) n++;
            return n;
        }

        /// <summary>Цена следующей установки (или замены).</summary>
        public long GetPlacePrice()
        {
            double price = PlaceBaseCoins * System.Math.Pow(PlaceGrowth, Mathf.Max(0, state.depotPlacements));
            return (long)(System.Math.Round(price / 10.0) * 10.0);
        }

        // ================= Поставить =================

        public bool CanPlace(TrainInstance train, CityData city, out string reason)
        {
            if (train == null || !train.inDepot)
            {
                reason = Loc.T("depot.err_not_in_depot");
                return false;
            }
            if (city == null || !network.IsCityAccessible(city))
            {
                reason = Loc.T("depot.err_city_locked");
                return false;
            }
            long price = GetPlacePrice();
            if (!wallet.CanAfford(Currency.Coins, price))
            {
                reason = Loc.T("depot.err_money", price);
                return false;
            }
            reason = null;
            return true;
        }

        /// <summary>Поставить поезд из депо в город. Новая ветка — один этот город.</summary>
        public bool TryPlace(TrainInstance train, CityData city)
        {
            if (!CanPlace(train, city, out string reason))
            {
                Debug.LogWarning($"[Depot] Поставить нельзя: {reason}");
                return false;
            }
            long price = GetPlacePrice();
            if (!wallet.TrySpend(Currency.Coins, price, $"поезд из депо в {city.Name}")) return false;

            state.depotPlacements++;
            train.inDepot = false;
            train.currentCityId = city.cityId;
            train.state = TrainState.Idle;
            train.trip = new TripState();
            branches.ClearForDepot(train); // чистая ветка; GetBranch выдаст [город] и свободный цвет
            Debug.Log($"[Depot] {train.instanceId} поставлен в {city.Name} за {price}");
            events.RaiseBranchChanged(train);
            return true;
        }

        // ================= Снять =================

        /// <summary>Общие условия, чтобы убрать поезд с карты (в депо или заменой).</summary>
        private bool CanLeaveMap(TrainInstance train, out string reason)
        {
            if (train == null || train.inDepot)
            {
                reason = Loc.T("depot.err_not_on_map");
                return false;
            }
            if (train.IsMoving || train.state == TrainState.Stranded || string.IsNullOrEmpty(train.currentCityId))
            {
                reason = Loc.T("depot.err_not_standing");
                return false;
            }
            int count = train.wagonIds != null ? train.wagonIds.Count : 0;
            int free = count > 0 && wagons() != null ? wagons().GetStationFreeSlots(train.currentCityId) : 0;
            if (count > free)
            {
                reason = Loc.T("depot.err_storage", count, free);
                return false;
            }
            reason = null;
            return true;
        }

        public bool CanRemove(TrainInstance train, out string reason)
        {
            if (!CanLeaveMap(train, out reason)) return false;
            if (CountOnMap() <= 1)
            {
                reason = Loc.T("depot.err_last");
                return false;
            }
            return true;
        }

        /// <summary>Снять поезд в депо (бесплатно). Его ветка освобождается.</summary>
        public bool TryRemove(TrainInstance train)
        {
            if (!CanRemove(train, out string reason))
            {
                Debug.LogWarning($"[Depot] Снять нельзя: {reason}");
                return false;
            }
            Debug.Log($"[Depot] {train.instanceId} снят в депо из {train.currentCityId}");
            wagons()?.UnloadAllToStation(train); // вагоны — на склад станции
            PutInDepot(train);
            return true;
        }

        // ================= Заменить =================

        public bool CanSwap(TrainInstance onMap, TrainInstance fromDepot, out string reason)
        {
            if (!CanLeaveMap(onMap, out reason)) return false;
            if (fromDepot == null || !fromDepot.inDepot)
            {
                reason = Loc.T("depot.err_not_in_depot");
                return false;
            }
            long price = GetPlacePrice();
            if (!wallet.CanAfford(Currency.Coins, price))
            {
                reason = Loc.T("depot.err_money", price);
                return false;
            }
            reason = null;
            return true;
        }

        /// <summary>
        /// Заменить поезд на ветке поездом из депо: новый встаёт в тот же город и забирает ветку и цвет,
        /// старый уходит в депо.
        /// </summary>
        public bool TrySwap(TrainInstance onMap, TrainInstance fromDepot)
        {
            if (!CanSwap(onMap, fromDepot, out string reason))
            {
                Debug.LogWarning($"[Depot] Заменить нельзя: {reason}");
                return false;
            }
            long price = GetPlacePrice();
            if (!wallet.TrySpend(Currency.Coins, price, $"замена поезда {onMap.instanceId} → {fromDepot.instanceId}"))
                return false;

            state.depotPlacements++;
            string cityId = onMap.currentCityId;
            fromDepot.inDepot = false;
            fromDepot.currentCityId = cityId;
            fromDepot.state = TrainState.Idle;
            fromDepot.trip = new TripState();
            List<WagonInstance> moved = wagons() != null ? wagons().UnloadAllToStation(onMap) : new List<WagonInstance>();
            branches.TransferBranch(onMap, fromDepot);
            PutInDepot(onMap);
            ReattachTo(fromDepot, moved);
            Debug.Log($"[Depot] Замена в {cityId}: {onMap.instanceId} → депо, {fromDepot.instanceId} на ветке, −{price}");
            return true;
        }

        // ================= Внутреннее =================

        /// <summary>Прицепить снятые вагоны к новому поезду: двигатели, топливные, грузовые — сколько влезет.</summary>
        private void ReattachTo(TrainInstance train, List<WagonInstance> moved)
        {
            WagonService ws = wagons();
            if (ws == null || moved.Count == 0) return;
            foreach (WagonKind kind in new[] { WagonKind.Engine, WagonKind.Fuel, WagonKind.Cargo })
            {
                foreach (WagonInstance w in moved)
                {
                    WagonData type = ws.GetWagonType(w);
                    WagonKind k = type != null ? type.kind : WagonKind.Cargo;
                    if (k == kind) ws.TryAttach(train, w); // не влез — остаётся на складе
                }
            }
        }

        private void PutInDepot(TrainInstance train)
        {
            if (train == null) return;
            train.inDepot = true;
            train.currentCityId = "";
            train.state = TrainState.Idle;
            train.trip = new TripState();
            branches.ClearForDepot(train);
        }
    }
}
