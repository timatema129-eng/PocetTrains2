using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using TrainManager.Data;
using TrainManager.Localization;
using TrainManager.Trains;

namespace TrainManager.Core
{
    /// <summary>
    /// Ветки поездов (решение Артема 07.12). Поезд — это не просто поезд, а ещё и его маршрут-ветка своего цвета:
    /// например, красная ветка Париж — Бордо — Барселона. Поезд ездит только по своей ветке.
    /// Правила:
    /// - новая ветка — один город, где стоит поезд; дальше её продлевают с любого конца в соседний город;
    /// - продление на участок без дороги — покупка дороги (цена дороги);
    /// - на участке с дорогой лежит столько путей, сколько куплено; каждая ветка занимает свой путь.
    ///   Есть свободный путь — продление бесплатно; нет — докупается путь, он дороже (дорога × номер пути);
    /// - город в ветке не повторяется (ветка — линия без петель);
    /// - сбросить ветку можно, только когда поезд стоит: остаётся город стоянки, пути освобождаются для других веток
    ///   (купленные дороги и пути остаются у игрока, денег назад нет).
    /// </summary>
    public class BranchService
    {
        private readonly GameState state;
        private readonly GameDatabase db;
        private readonly NetworkService network;
        private readonly WalletService wallet;
        private readonly GameEvents events;

        /// <summary>lineId → поезда, чьи ветки проходят по участку. Пересобирается, когда ветки меняются.</summary>
        private readonly Dictionary<string, List<TrainInstance>> byLine = new Dictionary<string, List<TrainInstance>>();
        private bool dirty = true;
        private int builtForTrains = -1;

        private static readonly List<TrainInstance> Empty = new List<TrainInstance>();

        public BranchService(GameState state, GameDatabase db, NetworkService network, WalletService wallet,
            GameEvents events)
        {
            this.state = state;
            this.db = db;
            this.network = network;
            this.wallet = wallet;
            this.events = events;

            // Поезда из старых сохранений: ветка = город стоянки, цвет — свободный из палитры
            foreach (TrainInstance train in state.trains)
                if (train != null) Ensure(train);
        }

        // ================= Чтение =================

        /// <summary>Города ветки по порядку (cityId). Пустой, если поезд в пути и ветка ещё не задана.</summary>
        public IReadOnlyList<string> GetBranch(TrainInstance train)
        {
            if (train == null) return Empty0;
            Ensure(train);
            return train.branchStopIds;
        }

        private static readonly List<string> Empty0 = new List<string>();

        public Color GetColor(TrainInstance train)
        {
            if (train == null) return Color.white;
            Ensure(train);
            IReadOnlyList<Color> palette = LinePalette.Colors;
            int index = train.branchColorIndex;
            return index >= 0 && index < palette.Count ? palette[index] : Color.white;
        }

        /// <summary>Цвет как «#RRGGBB» для текстов (TMP).</summary>
        public string GetColorHex(TrainInstance train) => "#" + ColorUtility.ToHtmlStringRGB(GetColor(train));

        /// <summary>
        /// Цвет корпуса поезда (Ф-1): свой, если задан (bodyColorIndex), иначе цвет ветки.
        /// Поэтому стартовые поезда сразу разных цветов — у их веток разные цвета.
        /// </summary>
        public Color GetBodyColor(TrainInstance train)
        {
            if (train == null) return Color.white;
            IReadOnlyList<Color> palette = LinePalette.Colors;
            int index = train.bodyColorIndex;
            return index >= 0 && index < palette.Count ? palette[index] : GetColor(train);
        }

        /// <summary>
        /// Оттенок для картинки поезда: Image.color умножается на цвета спрайта, поэтому цвет высветлен,
        /// чтобы поезд не стал тёмным. Временно, пока у арта нет отдельной окрашиваемой части (body_paint).
        /// </summary>
        public Color GetBodyTint(TrainInstance train) => Color.Lerp(GetBodyColor(train), Color.white, 0.35f);

        public bool Contains(TrainInstance train, string cityId) =>
            !string.IsNullOrEmpty(cityId) && GetBranch(train).Contains(cityId);

        /// <summary>Есть ли в ветке участок между этими городами (они стоят в ветке рядом).</summary>
        public bool HasLeg(TrainInstance train, string cityIdA, string cityIdB)
        {
            IReadOnlyList<string> branch = GetBranch(train);
            for (int i = 1; i < branch.Count; i++)
            {
                if ((branch[i - 1] == cityIdA && branch[i] == cityIdB) ||
                    (branch[i - 1] == cityIdB && branch[i] == cityIdA))
                    return true;
            }
            return false;
        }

        /// <summary>Поезда, чьи ветки идут по этому участку (в порядке списка поездов).</summary>
        public IReadOnlyList<TrainInstance> GetTrainsOnLine(RailwayLineData line)
        {
            if (line == null) return Empty;
            Rebuild();
            return byLine.TryGetValue(line.lineId, out List<TrainInstance> list) ? list : Empty;
        }

        /// <summary>Сколько веток проходит по участку (столько путей занято).</summary>
        public int CountBranchesOn(RailwayLineData line) => GetTrainsOnLine(line).Count;

        /// <summary>
        /// Путь по ветке от города from до города to (оба в ветке), включая концы. Пусто, если нельзя.
        /// </summary>
        public List<CityData> GetPath(TrainInstance train, string fromCityId, string toCityId)
        {
            var result = new List<CityData>();
            IReadOnlyList<string> branch = GetBranch(train);
            int a = IndexOf(branch, fromCityId);
            int b = IndexOf(branch, toCityId);
            if (a < 0 || b < 0) return result;
            int step = b >= a ? 1 : -1;
            for (int i = a; ; i += step)
            {
                result.Add(db.GetCity(branch[i]));
                if (i == b) break;
            }
            return result;
        }

        /// <summary>Конец ветки, дальний от города (куда ехать «по умолчанию»). null — ветка из одного города.</summary>
        public string GetFarEnd(TrainInstance train, string fromCityId)
        {
            IReadOnlyList<string> branch = GetBranch(train);
            if (branch.Count < 2) return null;
            int at = IndexOf(branch, fromCityId);
            if (at < 0) return null;
            if (at == 0) return branch[branch.Count - 1];
            if (at == branch.Count - 1) return branch[0];
            // Из середины — к дальнему по числу городов концу (при равенстве — к последнему)
            return at < branch.Count - 1 - at ? branch[branch.Count - 1] : branch[0];
        }

        // ================= Продление =================

        /// <summary>Что придётся сделать, чтобы провести ветку по участку.</summary>
        public enum ExtendKind
        {
            /// <summary>Дороги нет — построить дорогу.</summary>
            BuildRoad,
            /// <summary>Дорога есть и на ней свободный путь — бесплатно.</summary>
            FreeTrack,
            /// <summary>Все пути заняты другими ветками — проложить ещё один путь (дороже).</summary>
            NewTrack
        }

        /// <summary>
        /// Можно ли продлить ветку поезда до соседнего города city. Возвращает участок, что придётся сделать и цену.
        /// </summary>
        public bool CanExtend(TrainInstance train, CityData city, out RailwayLineData line, out ExtendKind kind,
            out long price, out string reason)
        {
            line = null;
            kind = ExtendKind.FreeTrack;
            price = 0;

            if (train == null || city == null)
            {
                reason = "поезд или город не найден";
                return false;
            }
            IReadOnlyList<string> branch = GetBranch(train);
            if (branch.Count == 0)
            {
                reason = Loc.T("trip_err.moving");
                return false;
            }
            if (branch.Contains(city.cityId))
            {
                reason = Loc.T("branch.err_has_city", city.Name);
                return false;
            }

            line = FindEndLine(branch, city);
            if (line == null)
            {
                reason = Loc.T("branch.err_not_end", city.Name);
                return false;
            }
            if (!network.IsCityAccessible(city))
            {
                reason = Loc.T("line.need_region", city.region != null ? city.region.Name : "?");
                return false;
            }

            if (!network.IsLineOwned(line))
            {
                kind = ExtendKind.BuildRoad;
                price = network.GetLinePrice(line);
                if (!network.CanBuyLine(line, out reason)) return false;
            }
            else if (CountBranchesOn(line) < network.GetTrackCount(line))
            {
                kind = ExtendKind.FreeTrack;
                price = 0;
            }
            else
            {
                kind = ExtendKind.NewTrack;
                price = network.GetTrackPrice(line);
                if (network.GetTrackCount(line) >= db.maxTracksPerLine)
                {
                    reason = Loc.T("branch.err_max_tracks", db.maxTracksPerLine);
                    return false;
                }
                if (!network.CanAddTrack(line, out reason)) return false;
            }

            reason = null;
            return true;
        }

        /// <summary>Продлить ветку до соседнего города (с того конца, к которому он примыкает). Сначала проверка, потом оплата.</summary>
        public bool TryExtend(TrainInstance train, CityData city)
        {
            if (!CanExtend(train, city, out RailwayLineData line, out ExtendKind kind, out _, out string reason))
            {
                Debug.LogWarning($"[Branch] Продлить ветку нельзя: {reason}");
                return false;
            }

            bool paid = kind switch
            {
                ExtendKind.BuildRoad => network.TryBuyLine(line),
                ExtendKind.NewTrack => network.TryAddTrack(line),
                _ => true
            };
            if (!paid) return false;

            List<string> branch = train.branchStopIds;
            CityData last = db.GetCity(branch[branch.Count - 1]);
            if (db.FindLine(last, city) == line) branch.Add(city.cityId);
            else branch.Insert(0, city.cityId);

            dirty = true;
            Debug.Log($"[Branch] Ветка {train.instanceId}: {Describe(train)} ({kind})");
            events.RaiseBranchChanged(train);
            return true;
        }

        // ================= Сброс и цвет =================

        public bool CanReset(TrainInstance train) =>
            train != null && !train.IsMoving && train.state != TrainState.Stranded &&
            !string.IsNullOrEmpty(train.currentCityId) && GetBranch(train).Count > 1;

        /// <summary>Оставить в ветке только город стоянки. Пути освобождаются для других веток.</summary>
        public bool TryReset(TrainInstance train)
        {
            if (!CanReset(train)) return false;
            train.branchStopIds.Clear();
            train.branchStopIds.Add(train.currentCityId);
            dirty = true;
            Debug.Log($"[Branch] Ветка {train.instanceId} сброшена: {train.currentCityId}");
            events.RaiseBranchChanged(train);
            return true;
        }

        /// <summary>Следующий цвет палитры, который не занят другой веткой.</summary>
        public void CycleColor(TrainInstance train)
        {
            if (train == null) return;
            Ensure(train);
            int count = LinePalette.Colors.Count;
            for (int step = 1; step <= count; step++)
            {
                int candidate = (train.branchColorIndex + step) % count;
                if (!IsColorUsed(candidate, train))
                {
                    train.branchColorIndex = candidate;
                    break;
                }
            }
            events.RaiseBranchChanged(train);
        }

        /// <summary>Сколько цветов корпуса можно выбрать (первые цвета палитры — самые яркие и разные).</summary>
        public const int BodyColorChoices = 12;

        /// <summary>
        /// Цвет корпуса по кругу: «как у ветки» → 12 ярких цветов → «как у ветки» (окно поезда, пакет 4).
        /// Повторы разрешены: это просто внешний вид.
        /// </summary>
        public void CycleBodyColor(TrainInstance train)
        {
            if (train == null) return;
            int next = train.bodyColorIndex + 1;
            train.bodyColorIndex = next >= BodyColorChoices ? -1 : next;
            dirty = true;
            events.RaiseBranchChanged(train);
        }

        // ================= Депо и замена (DepotService) =================

        /// <summary>Поезд уходит в депо: ветка и цвет освобождаются (пути на участках становятся свободными).</summary>
        public void ClearForDepot(TrainInstance train)
        {
            if (train == null) return;
            train.branchStopIds.Clear();
            train.branchColorIndex = -1;
            dirty = true;
            events.RaiseBranchChanged(train);
        }

        /// <summary>Замена: новый поезд забирает ветку и цвет старого, старый остаётся без ветки.</summary>
        public void TransferBranch(TrainInstance from, TrainInstance to)
        {
            if (from == null || to == null) return;
            Ensure(from);
            to.branchStopIds = new List<string>(from.branchStopIds);
            to.branchColorIndex = from.branchColorIndex;
            from.branchStopIds.Clear();
            from.branchColorIndex = -1;
            dirty = true;
            events.RaiseBranchChanged(to);
        }

        // ================= Продажа дороги =================

        /// <summary>Разобрать дорогу можно, если по ней не идёт ни одна ветка и никто по ней сейчас не едет.</summary>
        public bool CanSellRoad(RailwayLineData line, out string reason)
        {
            if (!network.IsLineOwned(line))
            {
                reason = Loc.T("line.not_owned_short");
                return false;
            }
            if (CountBranchesOn(line) > 0)
            {
                reason = Loc.T("line.sell_has_branches");
                return false;
            }
            foreach (TrainInstance t in state.trains)
            {
                if (t == null || t.trip == null || !t.trip.IsActive) continue;
                for (int k = 0; k < t.trip.LastIndex; k++)
                {
                    if (line.Connects(t.trip.stopIds[k], t.trip.stopIds[k + 1]))
                    {
                        reason = Loc.T("line.sell_train_on_it");
                        return false;
                    }
                }
            }
            reason = null;
            return true;
        }

        public bool TrySellRoad(RailwayLineData line)
        {
            if (!CanSellRoad(line, out string reason))
            {
                Debug.LogWarning($"[Branch] Разобрать дорогу нельзя: {reason}");
                return false;
            }
            return network.SellLine(line);
        }

        /// <summary>ТОЛЬКО ДЛЯ СТРЕСС-ТЕСТА: задать ветку без проверок и оплаты.</summary>
        public void DebugSetBranch(TrainInstance train, IReadOnlyList<CityData> stops)
        {
            if (train == null || stops == null) return;
            train.branchStopIds.Clear();
            foreach (CityData c in stops)
                if (c != null && !train.branchStopIds.Contains(c.cityId)) train.branchStopIds.Add(c.cityId);
            dirty = true;
        }

        public string Describe(TrainInstance train)
        {
            IReadOnlyList<string> branch = GetBranch(train);
            var names = new string[branch.Count];
            for (int i = 0; i < branch.Count; i++)
            {
                CityData c = db.GetCity(branch[i]);
                names[i] = c != null ? c.Name : branch[i];
            }
            return names.Length > 0 ? string.Join(" — ", names) : "?";
        }

        // ================= Внутреннее =================

        /// <summary>Выдать ветку и цвет, если их нет (новый поезд или старое сохранение).</summary>
        private void Ensure(TrainInstance train)
        {
            if (train.branchStopIds == null) train.branchStopIds = new List<string>();
            if (train.inDepot) return; // в депо у поезда нет ни ветки, ни цвета
            if (train.branchStopIds.Count == 0 && !string.IsNullOrEmpty(train.currentCityId))
            {
                train.branchStopIds.Add(train.currentCityId);
                dirty = true;
            }
            if (train.branchColorIndex < 0 || train.branchColorIndex >= LinePalette.Colors.Count)
                train.branchColorIndex = FirstFreeColor(train);
        }

        /// <summary>Первый цвет палитры, которого нет у других веток (палитра начинается с ярких разных цветов).</summary>
        private int FirstFreeColor(TrainInstance train)
        {
            int count = LinePalette.Colors.Count;
            for (int i = 0; i < count; i++)
                if (!IsColorUsed(i, train)) return i;
            return state.trains.IndexOf(train) % count;
        }

        private bool IsColorUsed(int index, TrainInstance except)
        {
            foreach (TrainInstance other in state.trains)
                if (other != null && other != except && other.branchColorIndex == index) return true;
            return false;
        }

        private RailwayLineData FindEndLine(IReadOnlyList<string> branch, CityData city)
        {
            CityData last = db.GetCity(branch[branch.Count - 1]);
            RailwayLineData line = db.FindLine(last, city);
            if (line != null) return line;
            if (branch.Count > 1)
            {
                CityData first = db.GetCity(branch[0]);
                return db.FindLine(first, city);
            }
            return null;
        }

        private void Rebuild()
        {
            if (!dirty && builtForTrains == state.trains.Count) return;
            dirty = false;
            builtForTrains = state.trains.Count;

            foreach (List<TrainInstance> list in byLine.Values) list.Clear();
            foreach (TrainInstance train in state.trains)
            {
                if (train == null) continue;
                Ensure(train);
                List<string> branch = train.branchStopIds;
                for (int i = 1; i < branch.Count; i++)
                {
                    RailwayLineData line = db.FindLine(db.GetCity(branch[i - 1]), db.GetCity(branch[i]));
                    if (line == null) continue;
                    if (!byLine.TryGetValue(line.lineId, out List<TrainInstance> list))
                    {
                        list = new List<TrainInstance>();
                        byLine[line.lineId] = list;
                    }
                    if (!list.Contains(train)) list.Add(train);
                }
            }
        }

        private static int IndexOf(IReadOnlyList<string> list, string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < list.Count; i++)
                if (list[i] == id) return i;
            return -1;
        }
    }
}
