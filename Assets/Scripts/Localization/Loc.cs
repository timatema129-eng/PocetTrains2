using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace TrainManager.Localization
{
    /// <summary>
    /// Переводы интерфейса. Все тексты для игрока берутся отсюда по ключу: Loc.T("station.title", city.Name).
    ///
    /// Таблицы — обычные текстовые файлы в Assets/Resources/Localization/ (разделитель — Tab, открываются в
    /// Google Таблицах и Excel как TSV):
    ///   strings.txt — тексты интерфейса;
    ///   names.txt   — названия городов, регионов, поездов, боксов и т. п. (ключ «city.paris», «train.train_express»…).
    /// Первая строка — коды языков: key, ru, en, es… Пустая ячейка = нет перевода: берётся английский, потом русский.
    /// В ячейке \n — перенос строки, {0} {1:0.#} — подстановки как в string.Format.
    ///
    /// Язык выбирается сам по языку телефона, игрок может сменить его кнопкой с глобусом (окно LanguageWindow).
    /// Выбор хранится в PlayerPrefs, а не в сохранении игры.
    /// </summary>
    public static class Loc
    {
        public readonly struct Language
        {
            public readonly string code;
            public readonly string nativeName;
            public Language(string code, string nativeName) { this.code = code; this.nativeName = nativeName; }
        }

        /// <summary>Языки игры в порядке показа в окне выбора. Код совпадает с заголовком столбца в таблицах.</summary>
        public static readonly Language[] Languages =
        {
            new Language("ru", "Русский"),
            new Language("en", "English"),
            new Language("es", "Español"),
            new Language("pt", "Português (Brasil)"),
            new Language("de", "Deutsch"),
            new Language("fr", "Français"),
            new Language("it", "Italiano"),
            new Language("tr", "Türkçe"),
            new Language("pl", "Polski"),
            new Language("uk", "Українська"),
            new Language("id", "Bahasa Indonesia"),
            new Language("vi", "Tiếng Việt"),
            new Language("ja", "日本語"),
            new Language("ko", "한국어"),
            new Language("zh", "简体中文"),
        };

        public const string FallbackLanguage = "en";
        public const string SourceLanguage = "ru";
        private const string PrefsKey = "language";

        /// <summary>Сменился язык: окна и надписи перерисовывают текст.</summary>
        public static event Action Changed;

        public static string Current { get; private set; }
        public static CultureInfo Culture { get; private set; } = CultureInfo.InvariantCulture;

        // ключ → строка таблицы (по столбцу на язык)
        private static readonly Dictionary<string, string[]> rows = new Dictionary<string, string[]>();
        private static readonly Dictionary<string, int> columns = new Dictionary<string, int>();
        private static int currentColumn = -1, fallbackColumn = -1, sourceColumn = -1;
        private static bool loaded;
        private static readonly HashSet<string> reportedMissing = new HashSet<string>();

        /// <summary>Текст по ключу. Нет ключа — сам ключ (так сразу видно, что перевод забыли).</summary>
        public static string T(string key)
        {
            EnsureLoaded();
            if (key == null) return "";
            if (rows.TryGetValue(key, out string[] row)) return Pick(row) ?? key;
            if (reportedMissing.Add(key)) Debug.LogWarning($"[Loc] Нет ключа «{key}» в strings.txt");
            return key;
        }

        /// <summary>Текст с подстановками: Loc.T("wallet", coins, dollars) для «Монеты: {0}  Доллары: {1}».</summary>
        public static string T(string key, params object[] args)
        {
            string format = T(key);
            if (args == null || args.Length == 0) return format;
            try { return string.Format(Culture, format, args); }
            catch (FormatException)
            {
                Debug.LogWarning($"[Loc] Ошибка подстановки в «{key}» ({Current}): {format}");
                return format;
            }
        }

        /// <summary>Название из names.txt (город, регион, поезд…). Нет перевода — fallback (русское из данных).</summary>
        public static string Name(string key, string fallback)
        {
            EnsureLoaded();
            if (key != null && rows.TryGetValue(key, out string[] row))
            {
                string value = Pick(row);
                if (!string.IsNullOrEmpty(value)) return value;
            }
            return string.IsNullOrEmpty(fallback) ? key : fallback;
        }

        public static bool Has(string key)
        {
            EnsureLoaded();
            return key != null && rows.ContainsKey(key);
        }

        /// <summary>Выбрать язык (код из Languages) и запомнить выбор.</summary>
        public static void SetLanguage(string code)
        {
            EnsureLoaded();
            if (!IsSupported(code) || code == Current) return;
            Apply(code);
            PlayerPrefs.SetString(PrefsKey, code);
            PlayerPrefs.Save();
            Debug.Log($"[Loc] Язык: {code}");
            Changed?.Invoke();
        }

        public static bool IsSupported(string code)
        {
            foreach (Language l in Languages)
                if (l.code == code) return true;
            return false;
        }

        /// <summary>Языки с иероглифами: для них нужен системный шрифт (см. FontFallback).</summary>
        public static bool NeedsCjkFont(string code) => code == "ja" || code == "ko" || code == "zh";

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            rows.Clear();
            columns.Clear();
            Load("Localization/strings");
            Load("Localization/names");
            fallbackColumn = columns.TryGetValue(FallbackLanguage, out int f) ? f : -1;
            sourceColumn = columns.TryGetValue(SourceLanguage, out int s) ? s : -1;

            string saved = PlayerPrefs.GetString(PrefsKey, "");
            Apply(IsSupported(saved) ? saved : Detect());
        }

        private static void Apply(string code)
        {
            Current = code;
            currentColumn = columns.TryGetValue(code, out int c) ? c : -1;
            try { Culture = CultureInfo.GetCultureInfo(code == "zh" ? "zh-CN" : code == "pt" ? "pt-BR" : code); }
            catch (Exception) { Culture = CultureInfo.InvariantCulture; }
        }

        private static string Pick(string[] row)
        {
            string v = Cell(row, currentColumn);
            if (string.IsNullOrEmpty(v)) v = Cell(row, fallbackColumn);
            if (string.IsNullOrEmpty(v)) v = Cell(row, sourceColumn);
            return v;
        }

        private static string Cell(string[] row, int column) =>
            column >= 0 && column < row.Length ? row[column] : null;

        /// <summary>Язык телефона → язык игры. Неизвестный — английский.</summary>
        private static string Detect()
        {
            switch (Application.systemLanguage)
            {
                case SystemLanguage.Russian: case SystemLanguage.Belarusian: return "ru";
                case SystemLanguage.Ukrainian: return "uk";
                case SystemLanguage.Spanish: return "es";
                case SystemLanguage.Portuguese: return "pt";
                case SystemLanguage.German: return "de";
                case SystemLanguage.French: return "fr";
                case SystemLanguage.Italian: return "it";
                case SystemLanguage.Turkish: return "tr";
                case SystemLanguage.Polish: return "pl";
                case SystemLanguage.Indonesian: return "id";
                case SystemLanguage.Vietnamese: return "vi";
                case SystemLanguage.Japanese: return "ja";
                case SystemLanguage.Korean: return "ko";
                case SystemLanguage.Chinese: case SystemLanguage.ChineseSimplified:
                case SystemLanguage.ChineseTraditional: return "zh";
                default: return FallbackLanguage;
            }
        }

        /// <summary>Прочитать таблицу: первая строка — заголовок с кодами языков, дальше ключ и переводы через Tab.</summary>
        private static void Load(string resourcePath)
        {
            var asset = Resources.Load<TextAsset>(resourcePath);
            if (asset == null)
            {
                Debug.LogError($"[Loc] Нет файла Assets/Resources/{resourcePath}.txt");
                return;
            }

            string[] lines = asset.text.Split('\n');
            int[] map = null; // столбец файла → общий столбец
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] cells = line.Split('\t');

                if (map == null)
                {
                    map = new int[cells.Length];
                    for (int i = 1; i < cells.Length; i++)
                    {
                        string code = cells[i].Trim();
                        if (!columns.TryGetValue(code, out int col))
                        {
                            col = columns.Count;
                            columns[code] = col;
                        }
                        map[i] = col;
                    }
                    continue;
                }

                string key = cells[0].Trim();
                if (key.Length == 0) continue;
                var row = new string[Math.Max(columns.Count, 1)];
                for (int i = 1; i < cells.Length && i < map.Length; i++)
                    row[map[i]] = cells[i].Replace("\\n", "\n");
                rows[key] = row;
            }
        }
    }
}
