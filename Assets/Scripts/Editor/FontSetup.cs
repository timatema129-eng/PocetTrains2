using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace TrainManager.EditorTools
{
    /// <summary>
    /// Шрифт интерфейса — Nunito (мягкий округлый, с кириллицей, лицензия OFL).
    /// Из TTF в Assets/Art/Fonts делает шрифты TextMeshPro в Assets/Data/Fonts (динамические: буквы
    /// добавляются сами по мере надобности). Жирный текст (Bold и тег b) берётся из Nunito ExtraBold.
    /// Значков, которых в Nunito нет (→ ■ ● ○ ─), берутся из стандартного LiberationSans (запасной шрифт).
    /// Вызывается сборщиком сцены; руками ничего делать не нужно.
    /// </summary>
    public static class FontSetup
    {
        private const string FontsArt = "Assets/Art/Fonts/";
        private const string FontsData = "Assets/Data/Fonts";
        public const string RegularPath = FontsData + "/Nunito SDF.asset";
        public const string BoldPath = FontsData + "/Nunito Bold SDF.asset";
        private const string FallbackPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        // Заранее положить в атлас: цифры, латиница, кириллица и частые знаки
        private const string Prefill =
            " 0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ" +
            "абвгдеёжзийклмнопрстуфхцчшщъыьэюяАБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ" +
            ".,:;!?-–—+*/=%()[]<>«»\"'·…$#№×_&@";

        /// <summary>Создать шрифты, если их ещё нет. Возвращает обычный (или null, если TTF не найден).</summary>
        public static TMP_FontAsset Ensure()
        {
            if (!AssetDatabase.IsValidFolder(FontsData))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
                AssetDatabase.CreateFolder("Assets/Data", "Fonts");
            }

            TMP_FontAsset bold = EnsureAsset(FontsArt + "Nunito-ExtraBold.ttf", BoldPath);
            TMP_FontAsset regular = EnsureAsset(FontsArt + "Nunito-SemiBold.ttf", RegularPath);
            if (regular == null) return null;

            var fallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FallbackPath);
            if (fallback != null)
            {
                SetFallback(regular, fallback);
                if (bold != null) SetFallback(bold, fallback);
            }

            // Жирный (вес 700) — отдельный шрифт ExtraBold, а не «нарисованная» жирность
            if (bold != null)
            {
                var so = new SerializedObject(regular);
                SerializedProperty table = so.FindProperty("m_FontWeightTable");
                if (table != null && table.isArray && table.arraySize > 7)
                {
                    SerializedProperty slot = table.GetArrayElementAtIndex(7).FindPropertyRelative("regularTypeface");
                    if (slot != null && slot.objectReferenceValue != bold)
                    {
                        slot.objectReferenceValue = bold;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
            }

            EditorUtility.SetDirty(regular);
            AssetDatabase.SaveAssets();
            return regular;
        }

        /// <summary>Загрузить готовый шрифт (после создания новой сцены ссылки надо брать с диска заново).</summary>
        public static TMP_FontAsset Load() => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(RegularPath);

        private static void SetFallback(TMP_FontAsset font, TMP_FontAsset fallback)
        {
            if (font.fallbackFontAssetTable != null && font.fallbackFontAssetTable.Contains(fallback)) return;
            font.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            EditorUtility.SetDirty(font);
        }

        private static TMP_FontAsset EnsureAsset(string ttfPath, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null && existing.material != null && existing.atlasTextures != null &&
                existing.atlasTextures.Length > 0 && existing.atlasTextures[0] != null)
                return existing;
            if (existing != null) AssetDatabase.DeleteAsset(assetPath); // испорчен — сделать заново

            Font source = AssetDatabase.LoadAssetAtPath<Font>(ttfPath);
            if (source == null)
            {
                Debug.LogWarning($"[Train Manager] Нет файла шрифта {ttfPath} — текст будет стандартным шрифтом");
                return null;
            }

            // Так же делает меню Create → TextMeshPro → Font Asset: сам шрифт + атлас и материал внутри одного файла
            TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(source, 72, 8, GlyphRenderMode.SDFAA, 1024, 1024,
                AtlasPopulationMode.Dynamic, true);
            if (font == null)
            {
                Debug.LogWarning($"[Train Manager] Не удалось сделать шрифт из {ttfPath}");
                return null;
            }
            font.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            AssetDatabase.CreateAsset(font, assetPath);

            Texture2D atlas = font.atlasTextures[0];
            atlas.name = font.name + " Atlas";
            AssetDatabase.AddObjectToAsset(atlas, font);
            font.material.name = font.name + " Material";
            AssetDatabase.AddObjectToAsset(font.material, font);

            font.TryAddCharacters(Prefill, out _);
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssets();
            return font;
        }
    }
}
