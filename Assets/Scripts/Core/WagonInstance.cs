using System;

namespace TrainManager.Core
{
    public enum WagonLocation
    {
        /// <summary>Лежит на складе станции (locationId = cityId).</summary>
        Station,
        /// <summary>Прицеплен к поезду (locationId = instanceId поезда).</summary>
        Train
    }

    /// <summary>
    /// Конкретный вагон игрока. Один объект на всё время жизни: склад → поезд → доставлен (удаляется).
    /// Так вагон не может потеряться или раздвоиться: он всегда ровно в одном месте.
    /// </summary>
    [Serializable]
    public class WagonInstance
    {
        public string instanceId;

        /// <summary>wagonTypeId из WagonData.</summary>
        public string wagonTypeId;

        /// <summary>Город назначения. Вагон выгружается только здесь.</summary>
        public string destinationCityId;

        /// <summary>Где вагон куплен (для статистики и заданий).</summary>
        public string originCityId;

        /// <summary>Доход за доставку, посчитан при покупке — чтобы игрок видел честную цифру заранее.</summary>
        public long incomeCoins;

        /// <summary>Сколько монет заплачено при покупке (для цены продажи). 0 — старое сохранение.</summary>
        public long paidCoins;

        /// <summary>Сколько долларов заплачено (вагон за доллары, Ф-4). 0 — куплен за монеты.</summary>
        public long paidDollars;

        /// <summary>Доход за доставку в долларах (вагон за доллары). У обычного вагона 0 — он приносит incomeCoins.</summary>
        public long incomeDollars;

        public WagonLocation location;

        /// <summary>cityId (склад станции) или instanceId поезда — смотря по location.</summary>
        public string locationId;
    }

    /// <summary>Состояние купленной линии: докупленные пути и цвет, выбранный игроком.</summary>
    [Serializable]
    public class LineState
    {
        public string lineId;

        /// <summary>Сколько путей докуплено. Поездов на линии одновременно = 1 + extraTracks.</summary>
        public int extraTracks;

        /// <summary>Цвет из LinePalette, выбранный игроком. -1 — цвет по умолчанию (из карты).</summary>
        public int colorIndex = -1;

        /// <summary>Проведено электричество (участок от города к городу).</summary>
        public bool electrified;
    }

    /// <summary>Состояние станции игрока: докупленные места и уже купленные вагоны из текущего списка.</summary>
    [Serializable]
    public class StationState
    {
        public string cityId;

        /// <summary>Сколько мест докуплено сверх базовых.</summary>
        public int extraSlots;

        /// <summary>Сколько раз расширяли склад (для роста цены).</summary>
        public int expansions;

        /// <summary>Не используется с 09.12 (список вагонов обновляется по позициям, см. offerSlots).</summary>
        public long offerPeriod = -1;

        /// <summary>Не используется с 09.12 (см. offerSlots).</summary>
        public System.Collections.Generic.List<int> boughtOfferSlots = new System.Collections.Generic.List<int>();

        /// <summary>Покупки по позициям списка вагонов (пакет 3): что куплено в текущем «поколении» позиции и когда.</summary>
        public System.Collections.Generic.List<OfferSlotState> offerSlots = new System.Collections.Generic.List<OfferSlotState>();

        /// <summary>В каком периоде списка уже забран бонус станции (подарок или реклама). -1 — не забирали.</summary>
        public long bonusClaimedPeriod = -1;
    }

    /// <summary>
    /// Позиция списка вагонов станции. Позиция сама сменяется раз в несколько минут (поколение gen);
    /// после покупки на её месте через 20–60 с появляется новый вагон (taken — сколько куплено в этом поколении).
    /// </summary>
    [Serializable]
    public class OfferSlotState
    {
        public int slot;
        public long gen = -1;
        public int taken;
        /// <summary>Когда куплен последний вагон этой позиции (Unix мс). 0 — новый вагон можно показывать сразу.</summary>
        public long boughtAtUnixMs;
    }
}
