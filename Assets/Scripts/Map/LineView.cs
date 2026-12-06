using System;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Data;

namespace TrainManager.Map
{
    /// <summary>
    /// Линия на карте: цельная полоса одного цвета и тёмный контур под ней (контур — в общем слое под всеми линиями).
    /// Цвета по умолчанию — из RailwayLineData; игрок может выбрать свой основной цвет.
    /// Некупленная линия рисуется тусклой.
    /// Нажатие на линию (по невидимой широкой полосе hitArea) — событие Clicked: открывается окно дороги.
    /// </summary>
    public class LineView : MonoBehaviour
    {
        public RailwayLineData line;

        [Tooltip("Невидимая полоса вдоль линии, по которой ловится нажатие (шире самой линии)")]
        public Image hitArea;

        [Tooltip("Тёмный контур дороги (лежит в общем слое контуров под всеми линиями)")]
        public Image outline;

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

        public void SetOwned(bool owned) => Apply(owned, line != null ? line.color : Color.white);

        private static bool SameColor(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;
    }
}
