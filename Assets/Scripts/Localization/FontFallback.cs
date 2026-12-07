using System;
using System.IO;
using TMPro;
using UnityEngine;

namespace TrainManager.Localization
{
    /// <summary>
    /// Иероглифы (японский, корейский, китайский). В Nunito их нет, а свой шрифт с иероглифами весит 10–20 МБ,
    /// поэтому берём шрифт, который уже есть в телефоне (на Android — Noto Sans CJK), и ставим его запасным
    /// для всего TextMeshPro. Делается само при запуске и при выборе такого языка; руками ничего настраивать не нужно.
    /// Если шрифт не нашёлся, в Console будет предупреждение [Font], а вместо иероглифов — квадратики.
    /// </summary>
    public static class FontFallback
    {
        // Файлы системных шрифтов с иероглифами, по порядку предпочтения (Android, Windows, macOS/iOS)
        private static readonly string[] CjkFiles =
        {
            "NotoSansCJK-Regular.ttc", "NotoSansCJKsc-Regular.otf", "NotoSansSC-Regular.otf", "NotoSansCJKjp-Regular.otf",
            "DroidSansFallbackFull.ttf", "DroidSansFallback.ttf",
            "msyh.ttc", "msyh.ttf", "YuGothR.ttc", "meiryo.ttc", "msgothic.ttc", "malgun.ttf", "simsun.ttc",
            "PingFang.ttc", "Hiragino Sans GB.ttc", "AppleSDGothicNeo.ttc", "Arial Unicode.ttf",
        };

        private static TMP_FontAsset cjk;
        private static bool tried;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            tried = false;
            cjk = null;
            Loc.Changed += Apply;
            Application.quitting += Remove;
            Apply();
        }

        private static void Apply()
        {
            Loc.EnsureLoaded();
            if (Loc.NeedsCjkFont(Loc.Current)) EnsureCjk();
        }

        /// <summary>Подключить иероглифы (один раз). Зовёт и окно выбора языка: там названия 日本語, 한국어, 中文.</summary>
        public static void EnsureCjk()
        {
            if (tried) return;
            tried = true;

            try
            {
                string path = FindCjkFile();
                if (path == null)
                {
                    Debug.LogWarning("[Font] В системе не найден шрифт с иероглифами — вместо них будут квадратики");
                    return;
                }

                var font = new Font(path);
                cjk = TMP_FontAsset.CreateFontAsset(font);
                if (cjk == null)
                {
                    Debug.LogWarning("[Font] Не получилось сделать шрифт TextMeshPro из " + path);
                    return;
                }
                cjk.name = "System CJK (" + Path.GetFileName(path) + ")";

                if (TMP_Settings.fallbackFontAssets != null && !TMP_Settings.fallbackFontAssets.Contains(cjk))
                    TMP_Settings.fallbackFontAssets.Add(cjk);

                // Уже показанные надписи перерисовать с новым запасным шрифтом
                foreach (TMP_Text t in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    t.SetAllDirty();
                Debug.Log("[Font] Иероглифы берутся из системного шрифта " + path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Font] Системный шрифт с иероглифами не подключился: " + e.Message);
            }
        }

        private static string FindCjkFile()
        {
            string[] paths = Font.GetPathsToOSFonts();
            if (paths == null) return null;
            foreach (string wanted in CjkFiles)
                foreach (string p in paths)
                    if (string.Equals(Path.GetFileName(p), wanted, StringComparison.OrdinalIgnoreCase))
                        return p;
            return null;
        }

        /// <summary>В редакторе после Play убрать временный шрифт из настроек TMP, чтобы не осталась пустая ссылка.</summary>
        private static void Remove()
        {
            if (cjk != null && TMP_Settings.fallbackFontAssets != null)
                TMP_Settings.fallbackFontAssets.Remove(cjk);
            Loc.Changed -= Apply;
            Application.quitting -= Remove;
        }
    }
}
