using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Map;
using TrainManager.UI;

namespace TrainManager.Trains
{
    /// <summary>
    /// Поезда на карте.
    /// • Обычный масштаб: самих поездов на линиях нет. У поезда в пути его оставшийся маршрут становится широкой
    ///   линией цвета дороги, по ней бегут стрелочки к цели.
    /// • Сильное приближение (масштаб ≥ modelMinZoom): видны модельки поездов. Они не налезают друг на друга:
    ///   стоящие в городе — стопкой над станцией, едущие рядом — раздвигаются поперёк дороги.
    /// Выбранный поезд подсвечивается жёлтым.
    /// Кнопкой в верхней панели поезда можно скрыть: все / только выбранный / никаких (Visibility).
    /// Висит на карте (content), поэтому масштаб карты = transform.localScale.x.
    /// </summary>
    public class TrainLayer : MonoBehaviour
    {
        /// <summary>Какие поезда видны на карте. Настройка телефона (PlayerPrefs), не часть сохранения игры.</summary>
        public enum TrainVisibility { All = 0, SelectedOnly = 1, None = 2 }

        private const string VisibilityPrefsKey = "map.trains_visibility";
        private static TrainVisibility? visibility;

        public static event System.Action VisibilityChanged;

        public static TrainVisibility Visibility
        {
            get
            {
                if (visibility == null)
                {
                    int saved = PlayerPrefs.GetInt(VisibilityPrefsKey, 0);
                    visibility = saved >= 0 && saved <= 2 ? (TrainVisibility)saved : TrainVisibility.All;
                }
                return visibility.Value;
            }
            set
            {
                if (visibility == value) return;
                visibility = value;
                PlayerPrefs.SetInt(VisibilityPrefsKey, (int)value);
                PlayerPrefs.Save();
                VisibilityChanged?.Invoke();
            }
        }

        /// <summary>Следующий режим по кругу: все → только выбранный → скрыты → все.</summary>
        public static void CycleVisibility() => Visibility = (TrainVisibility)(((int)Visibility + 1) % 3);

        public GameRoot root;
        public MapView map;
        public TrainSelection selection;
        [Tooltip("Шаблон модельки поезда (скрыт), копируется на каждый поезд")]
        public TrainView template;

        [Header("Маршруты поездов в пути")]
        [Tooltip("Объект-слой над дорогами и под станциями, куда рисуются маршруты")]
        public RectTransform routeLayer;
        [Tooltip("Стрелочка «>» вдоль маршрута")]
        public Sprite chevronSprite;
        [Tooltip("Наконечник — где сейчас поезд (когда моделька не видна)")]
        public Sprite headSprite;

        [Header("Выбранный поезд")]
        [Tooltip("Кружок-метка над выбранным поездом (виден при любом масштабе карты)")]
        public Sprite pinSprite;
        [Tooltip("Размер метки на экране, px")]
        public float pinSize = 46f;
        public Color pinColor = new Color(1f, 0.85f, 0.2f, 1f);

        [Header("Масштаб")]
        [Tooltip("С какого масштаба карты видны модельки поездов")]
        public float modelMinZoom = 1.4f;
        [Tooltip("Ширина обычной дороги на карте (как в сборщике сцены)")]
        public float lineWidth = 10f;

        [Header("Цвета")]
        public Color normalColor = Color.white;
        public Color selectedColor = new Color(1f, 0.9f, 0.45f);
        public Color routeOutline = new Color(0.04f, 0.05f, 0.09f, 0.9f);
        public Color selectedOutline = new Color(1f, 0.85f, 0.2f, 1f);
        public Color strandedColor = new Color(1f, 0.35f, 0.3f);

        private readonly Dictionary<string, TrainView> views = new Dictionary<string, TrainView>();
        private readonly List<Rect> placed = new List<Rect>();
        private readonly List<Vector2> path = new List<Vector2>();

        private RectTransform outlines, fills, chevrons, heads;
        /// <summary>Куда кладутся модельки поездов (свой Canvas, см. EnsureOwnCanvas).</summary>
        private RectTransform modelsLayer;
        private readonly List<Image> outlinePool = new List<Image>();
        private readonly List<Image> fillPool = new List<Image>();
        private readonly List<Image> chevronPool = new List<Image>();
        private readonly List<Image> headPool = new List<Image>();
        private int outlineUsed, fillUsed, chevronUsed, headUsed;

        // Метка выбранного поезда: кружок с номером поезда
        private RectTransform pin;
        private Image pinImage;
        private TMP_Text pinLabel;
        private bool hasSelectedAnchor;
        private Vector2 selectedAnchor;

        private void Start()
        {
            if (template != null) template.gameObject.SetActive(false);
            EnsureRouteLayer();
            EnsureModelsLayer();
        }

        private void LateUpdate()
        {
            if (root == null || !root.IsReady || template == null || map == null) return;

            float zoom = Mathf.Max(0.01f, transform.localScale.x);
            bool showModels = zoom >= modelMinZoom;
            string selectedId = selection != null && selection.Selected != null ? selection.SelectedId : null;

            SyncViews();

            outlineUsed = fillUsed = chevronUsed = headUsed = 0;
            placed.Clear();
            hasSelectedAnchor = false;

            // Выбранный поезд — последним: его маршрут рисуется поверх остальных
            var trains = root.State.trains;
            TrainVisibility mode = Visibility;
            TrainView selectedView = null;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < trains.Count; i++)
                {
                    TrainInstance train = trains[i];
                    bool isSelected = train.instanceId == selectedId;
                    if ((pass == 1) != isSelected) continue;
                    if (!views.TryGetValue(train.instanceId, out TrainView view)) continue;
                    if (mode == TrainVisibility.None || (mode == TrainVisibility.SelectedOnly && !isSelected))
                    {
                        // Скрыт кнопкой: ни модельки, ни маршрута (пулы линий спрячутся ниже)
                        SetVisible(view, false);
                        continue;
                    }

                    DrawTrain(train, view, isSelected, showModels, zoom);
                    if (isSelected) selectedView = view;
                }
            }
            // Выбранный — поверх других поездов, но не поверх станций и названий
            if (selectedView != null && selectedView.transform.parent != transform)
                selectedView.transform.SetAsLastSibling();

            Hide(outlinePool, outlineUsed);
            Hide(fillPool, fillUsed);
            Hide(chevronPool, chevronUsed);
            Hide(headPool, headUsed);

            UpdatePin(selectedId, zoom);
        }

        /// <summary>
        /// Метка над выбранным поездом — кружок цвета выделения с номером поезда. Видна при любом масштабе,
        /// поэтому даже без приближения понятно, где выбранный поезд (П-3).
        /// </summary>
        private void UpdatePin(string selectedId, float zoom)
        {
            EnsurePin();
            if (pin == null) return;
            if (!hasSelectedAnchor)
            {
                if (pin.gameObject.activeSelf) pin.gameObject.SetActive(false);
                return;
            }
            if (!pin.gameObject.activeSelf) pin.gameObject.SetActive(true);

            float k = 1f / zoom; // размер на экране не зависит от масштаба карты
            pin.localScale = new Vector3(k, k, 1f);
            pin.anchoredPosition = selectedAnchor + Vector2.up * (pinSize * 0.5f + 6f) * k;
            pin.SetAsLastSibling();

            TrainInstance train = root.State.FindTrain(selectedId);
            if (train != null)
            {
                string number = train.number > 0 ? train.number.ToString() : "?";
                if (pinLabel != null && pinLabel.text != number) pinLabel.text = number;
                if (pinImage != null) pinImage.color = pinColor;
            }
        }

        private void EnsurePin()
        {
            if (pin != null || modelsLayer == null) return;
            var go = new GameObject("SelectedTrainPin", typeof(RectTransform));
            go.transform.SetParent(modelsLayer, false);
            pin = (RectTransform)go.transform;
            pin.sizeDelta = new Vector2(pinSize, pinSize);
            pinImage = go.AddComponent<Image>();
            pinImage.sprite = pinSprite;
            pinImage.raycastTarget = false;
            pinImage.color = pinColor;

            var labelGo = new GameObject("Number", typeof(RectTransform));
            labelGo.transform.SetParent(pin, false);
            var lr = (RectTransform)labelGo.transform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = lr.offsetMax = Vector2.zero;
            pinLabel = labelGo.AddComponent<TextMeshProUGUI>();
            pinLabel.alignment = TextAlignmentOptions.Center;
            pinLabel.fontSize = pinSize * 0.55f;
            pinLabel.fontStyle = FontStyles.Bold;
            pinLabel.color = new Color(0.08f, 0.08f, 0.1f);
            pinLabel.raycastTarget = false;
            TMP_Text sample = template != null ? template.GetComponentInChildren<TMP_Text>(true) : null;
            if (sample != null) pinLabel.font = sample.font;
        }

        /// <summary>Новые поезда — новые модельки, удалённые — убрать.</summary>
        private void SyncViews()
        {
            var trains = root.State.trains;
            for (int i = 0; i < trains.Count; i++)
            {
                TrainInstance train = trains[i];
                if (train == null || train.instanceId == null || views.ContainsKey(train.instanceId)) continue;

                TrainView view = Instantiate(template, modelsLayer != null ? modelsLayer : template.transform.parent);
                view.name = "Train_" + train.instanceId;
                view.root = root;
                view.map = map;
                view.trainId = train.instanceId;
                TrainData model = root.Trains.GetModel(train);
                Image image = view.Image;
                if (image != null && model != null && model.sprite != null) image.sprite = model.sprite;
                views.Add(train.instanceId, view);
            }

            // Все поезда уже есть в views; лишние модельки бывают, только если views больше — тогда ищем удалённые.
            // Раньше это была проверка «каждый с каждым» каждый кадр (40 × 40 сравнений строк).
            if (views.Count <= trains.Count) return;
            List<string> gone = null;
            foreach (var pair in views)
                if (root.State.FindTrain(pair.Key) == null) (gone ??= new List<string>()).Add(pair.Key);
            if (gone == null) return;
            foreach (string id in gone)
            {
                Destroy(views[id].gameObject);
                views.Remove(id);
            }
        }

        private void DrawTrain(TrainInstance train, TrainView view, bool isSelected, bool showModels, float zoom)
        {
            root.Trains.GetPosition(train, out string fromId, out string toId, out float t);
            if (!map.TryGetStationPosition(fromId, out Vector2 from) || !map.TryGetStationPosition(toId, out Vector2 to))
            {
                SetVisible(view, false);
                return;
            }

            Vector2 position = Vector2.Lerp(from, to, t);
            bool onTheWay = fromId != toId;
            bool stranded = train.state == TrainState.Stranded;
            Vector2 dir = onTheWay ? (to - from).normalized : Vector2.right;

            // ---- Маршрут: широкая линия до конечной со стрелочками ----
            if (onTheWay && routeLayer != null)
            {
                BuildPath(train, position, toId);
                DrawRoute(train, isSelected, stranded, zoom);
                // При отдалении сам поезд на линии не рисуется (ни моделька, ни метка) — только маршрут со стрелочками
            }

            // ---- Моделька: только при сильном приближении ----
            if (!showModels)
            {
                SetVisible(view, false);
                if (isSelected)
                {
                    hasSelectedAnchor = true;
                    selectedAnchor = position;
                }
                return;
            }

            SetVisible(view, true);
            RectTransform rect = view.Rect;
            Vector2 size = rect.sizeDelta;
            float gap = 4f;
            Vector2 center;
            if (onTheWay)
            {
                // Едет: если место занято другим поездом — сдвиг поперёк дороги (+1, −1, +2, −2 …)
                var normal = new Vector2(-dir.y, dir.x);
                if (normal.y < 0f) normal = -normal; // «вверх» по экрану — первым
                center = FindFree(position, normal * (size.y + gap), alternate: true);
            }
            else
            {
                // Стоит: над точкой станции, стопкой вверх
                float dotHalf = 11f / zoom;
                Vector2 above = position + Vector2.up * (dotHalf + size.y / 2f + gap);
                center = FindFree(above, Vector2.up * (size.y + gap), alternate: false);
            }
            rect.anchoredPosition = center;
            // Картинка смотрит влево; едет вправо — отражаем
            float flip = onTheWay && dir.x > 0.01f ? -1f : 1f;
            rect.localScale = new Vector3(flip, 1f, 1f);

            // Цвет корпуса — свой у каждого поезда (Ф-1); выбранный отмечен меткой с номером сверху
            Image image = view.Image;
            if (image != null) image.color = stranded ? strandedColor : root.Branches.GetBodyTint(train);
            if (isSelected)
            {
                hasSelectedAnchor = true;
                selectedAnchor = center + Vector2.up * (size.y * 0.5f);
            }
        }

        private static void SetVisible(TrainView view, bool visible)
        {
            if (view.gameObject.activeSelf != visible) view.gameObject.SetActive(visible);
        }

        /// <summary>Первое свободное место: base, base+step, base−step, base+2step … (alternate) или base+k·step.</summary>
        private Vector2 FindFree(Vector2 basePos, Vector2 step, bool alternate)
        {
            Vector2 size = template.Rect.sizeDelta;
            for (int k = 0; k < 12; k++)
            {
                int n = alternate ? (k % 2 == 1 ? (k + 1) / 2 : -(k / 2)) : k;
                Vector2 c = basePos + step * n;
                var r = new Rect(c - size / 2f, size);
                bool free = true;
                foreach (Rect p in placed)
                    if (p.Overlaps(r)) { free = false; break; }
                if (!free) continue;
                placed.Add(r);
                return c;
            }
            placed.Add(new Rect(basePos - size / 2f, size));
            return basePos;
        }

        /// <summary>Точки оставшегося пути: где поезд сейчас → следующая станция → … → конечная.</summary>
        private void BuildPath(TrainInstance train, Vector2 position, string nextId)
        {
            path.Clear();
            path.Add(position);
            TripState trip = train.trip;
            if (trip == null || trip.stopIds == null) return;

            int start = trip.stopIds.IndexOf(nextId);
            if (train.state == TrainState.Stranded)
                start = Mathf.Clamp(trip.failLegIndex + 1, 0, trip.LastIndex);
            else if (train.IsMoving)
                start = Mathf.Clamp(trip.reachedStopIndex + 1, 0, trip.LastIndex);
            if (start < 0) start = trip.LastIndex;

            for (int i = start; i <= trip.LastIndex; i++)
                if (map.TryGetStationPosition(trip.stopIds[i], out Vector2 p)) path.Add(p);
        }

        private void DrawRoute(TrainInstance train, bool isSelected, bool stranded, float zoom)
        {
            // Толщина: заметно шире обычной дороги, но не тоньше 12 px на экране
            float width = Mathf.Max(lineWidth * 1.6f, 12f / zoom);
            float border = Mathf.Max(3f / zoom, width * 0.22f);
            Color outline = isSelected ? selectedOutline : routeOutline;

            // Весь путь — цветом ветки поезда
            Color fill = root.Branches.GetColor(train);
            fill.a = 1f;
            for (int i = 0; i + 1 < path.Count; i++)
                Segment(path[i], path[i + 1], fill, outline, width, border);

            // Стрелочки бегут к цели (у сломанного поезда стоят)
            float size = width * 0.9f;
            float spacing = Mathf.Max(width * 3.2f, 64f / zoom);
            float speed = stranded ? 0f : 36f / zoom;
            float phase = Mathf.Repeat(Time.unscaledTime * speed, spacing);
            float skip = 22f / zoom; // не рисовать прямо под поездом
            float walked = 0f;
            float next = phase + spacing * 0.5f;
            Color chevronColor = new Color(1f, 1f, 1f, 0.95f);
            for (int i = 0; i + 1 < path.Count; i++)
            {
                Vector2 a = path[i], b = path[i + 1];
                float len = Vector2.Distance(a, b);
                if (len < 0.001f) continue;
                Vector2 d = (b - a) / len;
                while (next <= walked + len)
                {
                    if (next >= skip)
                        Chevron(a + d * (next - walked), d, size, chevronColor);
                    next += spacing;
                }
                walked += len;
            }
        }

        // ================= Рисование кусочками =================

        private void Segment(Vector2 a, Vector2 b, Color fill, Color outline, float width, float border)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Vector2 mid = (a + b) * 0.5f;

            Place(Take(outlinePool, ref outlineUsed, outlines, null), mid, new Vector2(len + border * 2f, width + border * 2f), angle, outline);
            Place(Take(fillPool, ref fillUsed, fills, null), mid, new Vector2(len, width), angle, fill);
        }

        private void Chevron(Vector2 at, Vector2 dir, float size, Color color)
        {
            Image img = Take(chevronPool, ref chevronUsed, chevrons, chevronSprite);
            Place(img, at, new Vector2(size, size), Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, color);
        }

        private void DrawHead(Vector2 at, Vector2 dir, Color color, float zoom)
        {
            Image img = Take(headPool, ref headUsed, heads, headSprite);
            float size = 34f / zoom;
            Place(img, at, new Vector2(size, size), Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, color);
        }

        private static void Place(Image img, Vector2 position, Vector2 size, float angle, Color color)
        {
            RectTransform r = img.rectTransform;
            r.anchoredPosition = position;
            r.sizeDelta = size;
            r.localRotation = Quaternion.Euler(0f, 0f, angle);
            if (img.color != color) img.color = color;
        }

        private static Image Take(List<Image> pool, ref int used, RectTransform parent, Sprite sprite)
        {
            Image img;
            if (used < pool.Count)
            {
                img = pool[used];
            }
            else
            {
                var go = new GameObject("Part", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                img = go.AddComponent<Image>();
                img.raycastTarget = false;
                img.sprite = sprite;
                pool.Add(img);
            }
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            used++;
            return img;
        }

        private static void Hide(List<Image> pool, int used)
        {
            for (int i = used; i < pool.Count; i++)
                if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
        }

        /// <summary>Слой маршрутов и его подслои (обводки → линии → стрелки → наконечники).</summary>
        private void EnsureRouteLayer()
        {
            if (routeLayer == null)
            {
                // Старая сцена без слоя: кладём его сразу под первую станцию
                var go = new GameObject("RouteLayer", typeof(RectTransform));
                go.transform.SetParent(transform, false);
                routeLayer = (RectTransform)go.transform;
                int index = transform.childCount - 1;
                if (map != null)
                    foreach (StationView s in map.Stations)
                    {
                        index = Mathf.Min(index, s.transform.GetSiblingIndex());
                    }
                routeLayer.SetSiblingIndex(index);
            }
            outlines = Child("Outlines");
            fills = Child("Fills");
            chevrons = Child("Chevrons");
            heads = Child("Heads");
            EnsureOwnCanvas(routeLayer.gameObject);
        }

        /// <summary>
        /// Слой моделек поездов: на месте шаблона (над станциями), со своим Canvas.
        /// </summary>
        private void EnsureModelsLayer()
        {
            if (template == null) return;
            Transform parent = template.transform.parent;
            Transform existing = parent.Find("TrainModels");
            if (existing != null)
            {
                modelsLayer = (RectTransform)existing;
            }
            else
            {
                var go = new GameObject("TrainModels", typeof(RectTransform));
                go.transform.SetParent(parent, false);
                go.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
                modelsLayer = (RectTransform)go.transform;
            }
            EnsureOwnCanvas(modelsLayer.gameObject);
        }

        /// <summary>
        /// Отдельный (вложенный) Canvas для того, что двигается каждый кадр. Без него каждое движение стрелочки
        /// заставляет Unity пересобирать весь Canvas: карту с сотнями линий и станций, подписи и окна.
        /// С ним пересобираются только маршруты и поезда. Нажатия этим слоям не нужны (raycastTarget выключен),
        /// поэтому GraphicRaycaster не добавляем — клики по станциям и линиям работают как раньше.
        /// </summary>
        private static void EnsureOwnCanvas(GameObject go)
        {
            if (go.GetComponent<Canvas>() == null) go.AddComponent<Canvas>();
        }

        private RectTransform Child(string name)
        {
            Transform existing = routeLayer.Find(name);
            if (existing != null) return (RectTransform)existing;
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(routeLayer, false);
            return (RectTransform)go.transform;
        }
    }
}
