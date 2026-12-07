using System;

namespace TrainManager.Data
{
    /// <summary>
    /// Бокс с деталью поезда. Открывается только за доллары; выпадает 1 деталь
    /// случайной модели поезда той же редкости (список моделей — GameDatabase.trains).
    /// </summary>
    [Serializable]
    public class BoxConfig
    {
        public string boxId;
        public string displayName;
        /// <summary>Название на языке игрока (Assets/Resources/Localization/names.txt, ключ «box.ID»). Нет перевода — displayName.</summary>
        public string Name => TrainManager.Localization.Loc.Name("box." + boxId, displayName);
        public TrainRarity rarity;
        [UnityEngine.Tooltip("Цена в долларах (черновик)")]
        public int priceDollars;
        [UnityEngine.Tooltip("Картинка бокса в окнах «Боксы» и «Магазин»")]
        public UnityEngine.Sprite icon;
    }
}
