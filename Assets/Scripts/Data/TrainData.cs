using UnityEngine;

namespace TrainManager.Data
{
    /// <summary>
    /// Редкость поезда (07.12). Числа не менять: в ассетах редкость хранится числом.
    /// 2 раньше называлась Epic — это поезда-маглевы (детали из маглев-боксов).
    /// Легендарные поезда из боксов не выпадают: их дают готовыми за кампанию региона.
    /// </summary>
    public enum TrainRarity
    {
        Common = 0,
        Rare = 1,
        Maglev = 2,
        Legendary = 3
    }

    /// <summary>
    /// Шаблон модели поезда (характеристики). Не экземпляр поезда игрока:
    /// текущий город, топливо и маршрут хранятся в TrainInstance (GameState).
    /// Специально без [Range], чтобы баланс не был зашит в код.
    /// </summary>
    [CreateAssetMenu(fileName = "Train_", menuName = "Train Manager/Train Data")]
    public class TrainData : ScriptableObject
    {
        [Header("ID")]
        public string trainId;

        [Header("Info")]
        public string displayName;
        /// <summary>Название на языке игрока (Assets/Resources/Localization/names.txt, ключ «train.ID»). Нет перевода — displayName.</summary>
        public string Name => TrainManager.Localization.Loc.Name("train." + trainId, displayName);
        public TrainRarity rarity;
        [Tooltip("Регион поезда (regionId, например africa). Детали выпадают только когда регион открыт; " +
                 "маглев-бокс региона даёт маглевы этого региона. Пусто — поезд без региона, выпадает везде")]
        public string regionId;

        [Header("Stats")]
        [Min(0.1f)] public float baseSpeed = 50f;
        [Tooltip("Сколько вагонов поезд может тянуть сам (без дополнительных двигателей)")]
        [Min(1)] public int maxWagons = 8;
        [Min(1)] public int maxFuel = 25;

        [Header("Engines (числа уточняются)")]
        [Tooltip("Основных двигателей")]
        [Min(1)] public int mainEngines = 1;
        [Tooltip("Сколько вагонов-двигателей (дополнительных) можно прицепить. Каждый занимает 1 место в составе")]
        [Min(0)] public int maxExtraEngines = 1;
        [Tooltip("На сколько вагонов увеличивает лимит один дополнительный двигатель (своё у каждой модели)")]
        [Min(0)] public int wagonsPerExtraEngine = 0;

        [Header("Fuel wagons (числа уточняются)")]
        [Tooltip("Сколько топливных вагонов можно прицепить. Каждый занимает 1 место в составе")]
        [Min(0)] public int maxFuelWagons = 1;
        [Tooltip("На сколько один топливный вагон увеличивает запас топлива")]
        [Min(0)] public int fuelPerFuelWagon = 0;

        [Header("Electric")]
        [Tooltip("Электропоезд: на электрифицированных линиях не тратит топливо")]
        public bool isElectric;

        [Header("Wear (черновик)")]
        [Tooltip("На сколько % падает состояние за 1 км пути")]
        [Min(0f)] public float wearPerKm = 0.02f;
        [Tooltip("Множитель цен техобслуживания, ремонта и буксировки для этой модели")]
        [Min(0f)] public float serviceCostMultiplier = 1f;

        [Header("Разброс экземпляров (у каждого поезда этой модели — свой)")]
        [Tooltip("±доля скорости. 0.1 = каждый поезд от −10% до +10% к baseSpeed")]
        [Min(0f)] public float speedSpread = 0.1f;
        [Tooltip("±доля запаса топлива. 0.15 = от −15% до +15% к maxFuel")]
        [Min(0f)] public float fuelSpread = 0.15f;
        [Tooltip("±доля износа. 0.2 = изнашивается от −20% до +20% относительно wearPerKm")]
        [Min(0f)] public float wearSpread = 0.2f;

        [Header("Assembly")]
        [Tooltip("Сколько одинаковых деталей нужно для сборки (обычный 3 … крутой до 15)")]
        [Min(1)] public int partsRequiredForAssembly = 3;

        [Header("Visual")]
        public Sprite sprite;
        [Tooltip("Вагон-двигатель этой модели (вид сбоку). Пусто — простая фигура")]
        public Sprite engineWagonSprite;
        [Tooltip("Топливный вагон этой модели (вид сбоку)")]
        public Sprite fuelWagonSprite;
        [Tooltip("Грузовой вагон этой модели (вид сбоку)")]
        public Sprite cargoWagonSprite;

        /// <summary>Картинка вагона этого поезда по виду вагона (null — нет).</summary>
        public Sprite GetWagonSprite(WagonKind kind)
        {
            switch (kind)
            {
                case WagonKind.Engine: return engineWagonSprite;
                case WagonKind.Fuel: return fuelWagonSprite;
                default: return cargoWagonSprite;
            }
        }
    }
}
