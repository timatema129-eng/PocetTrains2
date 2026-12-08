using System;

namespace TrainManager.Data
{
    /// <summary>
    /// Бокс с деталью поезда (07.12). Боксы больше не продаются: их находят в городах (обычные и редкие),
    /// получают за работу в регионе (маглев-боксы), за задания и рекламу. Открыть найденный бокс стоит доллары
    /// (priceDollars). Выпадает 1 деталь случайной модели той же редкости из открытых регионов
    /// (список моделей — GameDatabase.trains, регион модели — TrainData.regionId).
    /// Маглев-боксы регионов (box_maglev_ИД) создаются сами по списку регионов (GameDatabase.GetAllBoxes).
    /// </summary>
    [Serializable]
    public class BoxConfig
    {
        public string boxId;
        public string displayName;
        /// <summary>Название на языке игрока. Маглев-бокс региона — «Маглев-бокс: Африка»; остальные — names.txt, ключ «box.ID».</summary>
        public string Name => region != null
            ? TrainManager.Localization.Loc.T("box.maglev_region", region.Name)
            : TrainManager.Localization.Loc.Name("box." + boxId, displayName);
        public TrainRarity rarity;
        [UnityEngine.Tooltip("Цена открытия в долларах (черновик)")]
        public int priceDollars;
        [UnityEngine.Tooltip("Картинка бокса в окне «Боксы»")]
        public UnityEngine.Sprite icon;
        [UnityEngine.Tooltip("Только детали поездов этого региона (regionId). Пусто — любые открытые регионы")]
        public string regionId;

        /// <summary>Регион маглев-бокса (заполняется в GameDatabase.GetAllBoxes, не сохраняется).</summary>
        [NonSerialized] public RegionData region;
    }

    /// <summary>
    /// Кампания региона (07.12): «Помоги Африке: довези лекарства» — привези N вагонов в города региона
    /// и получи готовый легендарный поезд. После неё каждые maglevBoxEveryWagons вагонов в регионе дают маглев-бокс региона.
    /// </summary>
    [Serializable]
    public class RegionCampaign
    {
        [UnityEngine.Tooltip("regionId региона")]
        public string regionId;
        [UnityEngine.Tooltip("Название кампании (перевод — names.txt, ключ «campaign.ИД_РЕГИОНА»)")]
        public string displayName;
        public string Name => TrainManager.Localization.Loc.Name("campaign." + regionId, displayName);
        [UnityEngine.Tooltip("Сколько вагонов привезти в города региона")]
        [UnityEngine.Min(1)] public int wagonsRequired = 100;
        [UnityEngine.Tooltip("Легендарный поезд в награду (trainId). Пусто — легендарный поезд этого региона, иначе любой легендарный, иначе лучший маглев")]
        public string legendaryTrainId;
    }
}
