using System;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Data;

namespace TrainManager.Map
{
    /// <summary>
    /// Линия на карте (участок дороги между двумя городами) и тёмный контур под ней (контур — в общем слое под всеми линиями).
    /// С 07.12 цвет участку дают ветки поездов (ApplyBranches): по участку идёт одна ветка — полоса её цвета,
    /// несколько — параллельные полосы, как на схеме метро. Купленная дорога без веток — светло-серая,
    /// некупленная — тусклая.
    /// Нажатие на линию (по невидимой широкой полосе hitArea) — событие Clicked: открывается окно дороги.
    /// </summary>
    public class LineView : MonoBehaviour
    {
        public RailwayLineData line;

        [Tooltip("Невидимая полоса вдоль линии, по которой ловится нажатие (шире самой линии)")]
        public Image hitArea;

        [Tooltip("Тёмный контур дороги (лежит в общем слое контуров под всеми линиями)")]
        public Image outline;

        /// <summary>Купленная дорога, по которой не проходит ни одна ветка.</summary>
        public static readonly Color EmptyRoadColor = new Color(0.72f, 0.73f, 0.78f, 1f);
        public static readonly Color UnownedColor = new Color(0.12f, 0.12f, 0.16f, 0.5f);
        public static readonly Color OutlineColor = new Color(0.05f, 0.06f, 0.1f, 0.9f);
        private static readonly Color UnownedOutline = new Color(0f, 0f, 0f, 0.2f);
        private static readonly Color HitIdle = new Color(1f, 1f, 1f, 0f);
        private static readonly Color HitSelected = new Color(1f, 1f, 1f, 0.35f);

        /// <summary>Линию нажали.</summary>
        public event Action<LineView> Clicked;

        private Image[] images;
        private Color[] baseColors;
        private bool[] isPrimary;

        private bool hasState;
        private bool lastOwned;
        private bool lastElectrified;
        private Vector3 baseScale;
        private Vector3 outlineBaseScale;
        private Color lastPrimary;
        private float baseWidth;

        private void Awake()
        {
            baseScale = transform.localScale;
            if (outline != null) outlineBaseScale = outline.transform.localScale;
            baseWidth = ((RectTransform)transform).sizeDelta.y;

            // Полосы линии — все картинки, кроме полосы нажатия
            var all = GetComponentsInChildren<Image>(true);
            var stripes = new System.Collections.Generic.List<Image>();
            foreach (Image img in all)
                if (img != hitArea) stripes.Add(img);
            images = stripes.ToArray();

            baseColors = new Color[images.Length];
            isPrimary = new bool[images.Length];
            for (int i = 0; i < images.Length; i++)
            {
                baseColors[i] = images[i].color;
                isPrimary[i] = true; // линия цельная одного цвета — красится вся
            }

            if (hitArea != null)
            {
                hitArea.color = HitIdle;
                Button button = hitArea.GetComponent<Button>();
                if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
            }
        }

        /// <summary>
        /// Ширина полосы нажатия под масштаб карты: на экране не уже ~28 px, чтобы попасть пальцем.
        /// zoom — масштаб карты.
        /// </summary>
        public void SetZoom(float zoom)
        {
            if (hitArea == null) return;
            float width = Mathf.Max(baseWidth * 1.5f, 28f / Mathf.Max(0.01f, zoom));
            // Толщина электрифицированной линии увеличена масштабом по Y — делим, чтобы полоса не раздувалась
            float scaleY = Mathf.Max(0.01f, transform.localScale.y / Mathf.Max(0.01f, baseScale.y));
            RectTransform r = hitArea.rectTransform;
            r.sizeDelta = new Vector2(r.sizeDelta.x, width / scaleY);
        }

        /// <summary>Подсветить линию (открыто её окно).</summary>
        public void SetSelected(bool selected)
        {
            if (hitArea != null) hitArea.color = selected ? HitSelected : HitIdle;
        }

        /// <summary>Обновить вид. primary — основной цвет (по умолчанию или выбранный игроком).</summary>
        public void Apply(bool owned, Color primary, bool electrified = false)
        {
            if (images == null) return;
            if (hasState && owned == lastOwned && electrified == lastElectrified && SameColor(primary, lastPrimary)) return;
            hasState = true;
            lastOwned = owned;
            lastElectrified = electrified;
            lastPrimary = primary;
            // Электрифицированная линия рисуется толще (линия повёрнута — толщина по локальной оси Y)
            transform.localScale = electrified ? new Vector3(baseScale.x, baseScale.y * 1.8f, baseScale.z) : baseScale;
            if (outline != null)
            {
                outline.transform.localScale = electrified
                    ? new Vector3(outlineBaseScale.x, outlineBaseScale.y * 1.8f, outlineBaseScale.z)
                    : outlineBaseScale;
                outline.color = owned ? OutlineColor : UnownedOutline;
            }

            for (int i = 0; i < images.Length; i++)
            {
                Color c = isPrimary[i] ? new Color(primary.r, primary.g, primary.b, baseColors[i].a) : baseColors[i];
                // Некупленная — тусклая тёмная полупрозрачная (видна и на суше, и на море), купленная — своим цветом
                images[i].color = owned ? c : UnownedColor;
            }
        }

        // ================= Ветки (параллельные полосы) =================

        private readonly System.Collections.Generic.List<Image> branchStripes = new System.Collections.Generic.List<Image>();
        private int lastBranchHash;
        private int lastBranchCount = -1;

        /// <summary>
        /// Раскрасить участок ветками: colors — цвета веток, которые по нему проходят (по порядку).
        /// Пусто — дорога без веток (серая, если куплена).
        /// </summary>
        public void ApplyBranches(bool owned, System.Collections.Generic.IReadOnlyList<Color> colors, bool electrified)
        {
            if (images == null) return;
            int count = colors != null ? colors.Count : 0;
            int hash = owned ? 17 : 3;
            hash = hash * 31 + (electrified ? 1 : 0);
            for (int i = 0; i < count; i++)
                hash = hash * 31 + ColorUtility.ToHtmlStringRGB(colors[i]).GetHashCode();
            if (count == lastBranchCount && hash == lastBranchHash) return;
            lastBranchCount = count;
            lastBranchHash = hash;

            // Базовая полоса: серая дорога без веток / тусклая некупленная; под ветками — прячется
            hasState = false; // Apply ниже не должен пропустить обновление
            Apply(owned, EmptyRoadColor, electrified);
            if (!owned) count = 0; // на некупленной дороге веток быть не может
            foreach (Image img in images) img.enabled = count == 0;

            float length = ((RectTransform)transform).sizeDelta.x;
            float stripe = count <= 1 ? baseWidth : baseWidth * 0.8f;
            for (int i = 0; i < count; i++)
            {
                Image img = GetBranchStripe(i);
                img.enabled = true;
                img.color = new Color(colors[i].r, colors[i].g, colors[i].b, 1f);
                RectTransform r = img.rectTransform;
                r.sizeDelta = new Vector2(length, stripe);
                r.anchoredPosition = new Vector2(0f, (i - (count - 1) * 0.5f) * stripe);
            }
            for (int i = count; i < branchStripes.Count; i++)
                branchStripes[i].enabled = false;

            // Контур под всеми полосами: шире, если веток несколько
            if (outline != null && count > 1)
            {
                float factor = count * stripe / Mathf.Max(1f, baseWidth);
                outline.transform.localScale = new Vector3(outlineBaseScale.x,
                    outlineBaseScale.y * factor * (electrified ? 1.8f : 1f), outlineBaseScale.z);
            }
        }

        private Image GetBranchStripe(int index)
        {
            while (branchStripes.Count <= index)
            {
                var go = new GameObject("Branch" + branchStripes.Count, typeof(RectTransform));
                go.transform.SetParent(transform, false);
                var img = go.AddComponent<Image>();
                img.raycastTarget = false;
                branchStripes.Add(img);
            }
            return branchStripes[index];
        }

        /// <summary>Показать или спрятать участок вместе с его контуром (закрытые регионы на карте не видны).</summary>
        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible) gameObject.SetActive(visible);
            if (outline != null && outline.gameObject.activeSelf != visible) outline.gameObject.SetActive(visible);
        }

        public void SetOwned(bool owned) => Apply(owned, line != null ? line.color : Color.white);

        private static bool SameColor(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;
    }
}
