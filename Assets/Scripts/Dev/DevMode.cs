using UnityEngine;

namespace TrainManager.Core
{
    /// <summary>
    /// ВРЕМЕННО, ДЛЯ ТЕСТА. Режим разработчика: бесконечные монеты и доллары.
    /// Пока включён, монеты и доллары не тратятся, на любую покупку «хватает» (WalletService).
    /// Всё остальное работает по-честному: топливо тратится (заправка бесплатная), поезд собирается
    /// только из деталей (боксы за доллары бесплатные — удобно тестировать выпадение), лом тратится.
    /// Сам баланс не меняется: выключил режим — и снова видишь свои настоящие деньги.
    /// Переключается кнопкой «DEV» в углу экрана (DevModeButton). Состояние запоминается между запусками.
    ///
    /// КАК УБРАТЬ ПЕРЕД РЕЛИЗОМ: удалить папку Assets/Scripts/Dev и строки с «DevMode» (поиск по проекту).
    /// </summary>
    public static class DevMode
    {
        private const string PrefsKey = "dev_mode_enabled";

        private static bool loaded;
        private static bool enabled;

        public static bool Enabled
        {
            get
            {
                if (!loaded)
                {
                    enabled = PlayerPrefs.GetInt(PrefsKey, 0) == 1;
                    loaded = true;
                }
                return enabled;
            }
        }

        public static void SetEnabled(bool value)
        {
            loaded = true;
            enabled = value;
            PlayerPrefs.SetInt(PrefsKey, value ? 1 : 0);
            PlayerPrefs.Save();
            Debug.Log($"[Dev] Режим разработчика {(value ? "ВКЛЮЧЁН: бесконечные монеты и доллары" : "выключен")}");
        }
    }
}
