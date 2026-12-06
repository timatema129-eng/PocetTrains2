using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using TrainManager.Core;
using TrainManager.Data;
using TrainManager.Trains;
using TrainManager.Localization;

namespace TrainManager.UI
{
    /// <summary>
    /// Вид поездки сбоку (Этап 12): поезд в 2D, дым из трубы, прицепленные вагоны,
    /// бесконечно бегущая локация (небо, холмы, земля, деревья/кактусы/камни/пальмы, снег),
    /// которая зависит от города, куда едет поезд (зима в России, лес, пустыня…).
    /// Если у локации есть арт (TripBiome.background / decorSprites), рисуются картинки: панорама бежит по кругу
    /// (копии чередуются с зеркальными, поэтому стыков не видно), объекты вдоль дороги — спрайты.
    /// Поезд и вагоны — из арта модели (TrainData.sprite и спрайты вагонов). Чего нет — простые фигуры.
    /// На логику не влияет.
    /// </summary>
    public class TripView : MonoBehaviour
    {
        public GameRoot root;
        public TrainSelection selection;
        public Button openButton;
        public Button closeButton;
        [Tooltip("Область, где рисуется сцена (с RectMask2D)")]
        public RectTransform stage;
        public TMP_Text caption;

        [Tooltip("Пикселей в секунду бега земли на скорость поезда 50")]
        public float scrollPerSpeed50 = 220f;

        private Button skipButton;
        private TMP_Text skipLabel;

        private Image sky, hills, ground, rail;
        private readonly List<RectTransform> decor = new List<RectTransform>();
        private readonly List<Image> decorImages = new List<Image>();
        private readonly List<RectTransform> hillBumps = new List<RectTransform>();
        private readonly List<Image> panorama = new List<Image>();
        private Sprite panoramaSprite;
        private float panoramaHeight = -1f;
        private bool artDecor;
        private readonly List<Image> smoke = new List<Image>();
        private readonly List<Vector2> smokeVel = new List<Vector2>();
        private readonly List<float> smokeAge = new List<float>();
        private readonly List<RectTransform> snow = new List<RectTransform>();
        private readonly List<Image> trainParts = new List<Image>();
        private RectTransform trainRoot;
        private RectTransform panoramaRoot;
        private RectTransform chimney;
        private RectTransform chimneyMarker;
        private bool smokes = true;

        private TripBiome biome;
        private Color curSky, curHills, curGround, curDecor;
        private string trainSignature;
        private float smokeTimer;
        private float bob;

        private const float GroundHeight = 110f;
        private const float RailY = 110f;
        // Низ панорамы фона над нижним краем (нижняя полоса травы уходит под землю)
        private const float PanoramaBottom = 70f;
        private const float LocoHeight = 78f;
        private const float WagonHeight = 64f;
        private const float WagonGap = 4f;

        private void Awake()
        {
            if (openButton != null) openButton.onClick.AddListener(Open);
            if (closeButton != null) closeButton.onClick.AddListener(() => gameObject.SetActive(false));
            BuildScene();
            BuildSkipButton();
        }

        /// <summary>
        /// Кнопка «Прибыть сейчас N $» рядом с крестиком. Создаётся из кода копией крестика,
        /// поэтому сцену пересобирать не нужно.
        /// </summary>
        private void BuildSkipButton()
        {
            Transform closeT = closeButton != null ? closeButton.transform : transform.Find("Close");
            if (closeT == null) return;
            GameObject go = Instantiate(closeT.gameObject, closeT.parent);
            go.name = "SkipTrip";
            foreach (ClosePanelButton c in go.GetComponents<ClosePanelButton>()) Destroy(c);
            skipButton = go.GetComponent<Button>();
            if (skipButton == null) { Destroy(go); return; }
            skipButton.onClick = new Button.ButtonClickedEvent();
            skipButton.onClick.AddListener(() =>
            {
                TrainInstance t = Train;
                if (t != null) root.Trains.TrySkipTrip(t);
            });

            var rt = (RectTransform)go.transform;
            var closeRt = (RectTransform)closeT;
            rt.sizeDelta = new Vector2(260f, closeRt.sizeDelta.y);
            rt.anchoredPosition = closeRt.anchoredPosition - new Vector2(closeRt.sizeDelta.x + 10f, 0f);
            skipLabel = go.GetComponentInChildren<TMP_Text>();
            if (skipLabel != null) skipLabel.fontSize = 24f;

            // Подпись сверху не должна залезать под кнопку
            if (caption != null)
            {
                Vector2 size = caption.rectTransform.sizeDelta;
                caption.rectTransform.sizeDelta = new Vector2(size.x - 270f, size.y);
            }
            go.SetActive(false);
        }

        private void UpdateSkipButton(TrainInstance train)
        {
            if (skipButton == null) return;
            bool show = train != null && train.IsMoving;
            if (skipButton.gameObject.activeSelf != show) skipButton.gameObject.SetActive(show);
            if (!show) return;
            skipButton.interactable = root.Trains.CanSkipTrip(train, out _);
            if (skipLabel != null) skipLabel.text = Loc.T("trip.skip", root.Trains.GetSkipPrice(train));
        }

        private void OnEnable()
        {
            trainSignature = null;
            biome = null;
        }

        public void Open()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            trainSignature = null;
            biome = null;
        }

        private TrainInstance Train => selection != null ? selection.Selected : null;

        private void Update()
        {
            if (root == null || !root.IsReady) return;

            TrainInstance train = Train;
            UpdateSkipButton(train);
            if (train == null || stage == null)
            {
                if (caption != null) caption.text = Loc.T("trip.pick_train");
                return;
            }

            // Куда едет — от этого локация
            root.Trains.GetPosition(train, out string fromId, out string toId, out float legT);
            CityData next = root.Database.GetCity(toId);
            TripBiome target = root.Database.GetBiome(next);
            if (target != biome)
            {
                bool first = biome == null;
                biome = target;
                RebuildDecorShapes();
                if (first) SnapColors();
            }
            BlendColors(Time.unscaledDeltaTime * 1.5f);

            bool moving = train.IsMoving;
            TrainData model = root.Trains.GetModel(train);
            float speed = moving && model != null ? TrainStats.Speed(train, model) : 0f;
            float scroll = scrollPerSpeed50 * Mathf.Clamp(speed / 50f, 0.5f, 3f) * (moving ? 1f : 0f);
            float dt = Time.unscaledDeltaTime;
            float width = stage.rect.width;

            Scroll(decor, scroll * dt, width);
            Scroll(hillBumps, scroll * 0.3f * dt, width);
            UpdatePanorama(scroll * 0.3f * dt);
            UpdateSnow(dt, width);
            UpdateTrain(train, dt, moving);
            UpdateSmoke(dt, moving, scroll);

            if (caption != null)
            {
                string state = train.state == TrainState.Stranded ? "<color=#ff6060>" + Loc.T("train_state.Stranded") + "</color>"
                    : moving ? Loc.T("trip.progress", next != null ? next.Name : "?", legT * 100f, root.Trains.GetTripProgress(train) * 100f)
                    : Loc.T("trip.at_station");
                caption.text = $"{Loc.T("common.quoted", root.Trains.GetDisplayName(train))} {state} · {biome?.Name}";
            }
        }

        // ================= Сцена =================

        private void BuildScene()
        {
            if (stage == null) return;
            sky = MakeImage("Sky", stage, Color.cyan);
            Stretch(sky.rectTransform, 0f, 1f);
            var panoramaGo = new GameObject("Panorama", typeof(RectTransform));
            panoramaGo.transform.SetParent(stage, false);
            panoramaRoot = (RectTransform)panoramaGo.transform;
            Stretch(panoramaRoot, 0f, 1f);
            hills = MakeImage("HillsBand", stage, Color.green);
            Band(hills.rectTransform, GroundHeight, 40f);
            for (int i = 0; i < 6; i++)
            {
                Image bump = MakeImage("Hill", stage, Color.green);
                RectTransform r = bump.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0f);
                r.sizeDelta = new Vector2(Random.Range(180f, 320f), Random.Range(40f, 110f));
                r.anchoredPosition = new Vector2(i * 260f, GroundHeight + 20f);
                hillBumps.Add(r);
            }
            ground = MakeImage("Ground", stage, Color.green);
            Band(ground.rectTransform, 0f, GroundHeight);
            rail = MakeImage("Rail", stage, new Color(0.3f, 0.25f, 0.2f));
            Band(rail.rectTransform, RailY - 6f, 6f);

            for (int i = 0; i < 10; i++)
            {
                Image d = MakeImage("Decor", stage, Color.green);
                RectTransform r = d.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0f);
                r.anchoredPosition = new Vector2(i * 140f + Random.Range(0f, 60f), Random.Range(20f, 80f));
                decor.Add(r);
                decorImages.Add(d);
            }

            var trainGo = new GameObject("Train", typeof(RectTransform));
            trainGo.transform.SetParent(stage, false);
            trainRoot = (RectTransform)trainGo.transform;
            trainRoot.anchorMin = trainRoot.anchorMax = trainRoot.pivot = new Vector2(0f, 0f);
            trainRoot.anchoredPosition = new Vector2(0f, RailY);

            for (int i = 0; i < 40; i++)
            {
                Image s = MakeImage("Snow", stage, Color.white);
                RectTransform r = s.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0f);
                r.sizeDelta = new Vector2(5f, 5f);
                r.anchoredPosition = new Vector2(Random.Range(0f, 1600f), Random.Range(0f, 500f));
                snow.Add(r);
            }
        }

        private void RebuildDecorShapes()
        {
            ApplyBackgroundArt();

            artDecor = false;
            if (biome.decorSprites != null)
                foreach (Sprite sp in biome.decorSprites)
                    if (sp != null) { artDecor = true; break; }

            for (int i = 0; i < decor.Count; i++)
            {
                RectTransform r = decor[i];
                Image img = decorImages[i];
                if (artDecor)
                {
                    Sprite sp = RandomDecorSprite();
                    img.sprite = sp;
                    img.color = Color.white;
                    float h = Random.Range(50f, 105f);
                    r.sizeDelta = new Vector2(h * sp.rect.width / sp.rect.height, h);
                    continue;
                }
                img.sprite = null;
                switch (biome.decor)
                {
                    case BiomeDecor.Cactus: r.sizeDelta = new Vector2(Random.Range(14f, 22f), Random.Range(40f, 80f)); break;
                    case BiomeDecor.Rocks: r.sizeDelta = new Vector2(Random.Range(40f, 90f), Random.Range(20f, 45f)); break;
                    case BiomeDecor.Palms: r.sizeDelta = new Vector2(Random.Range(10f, 14f), Random.Range(90f, 140f)); break;
                    default: r.sizeDelta = new Vector2(Random.Range(26f, 40f), Random.Range(60f, 120f)); break;
                }
            }
            foreach (RectTransform s in snow) s.gameObject.SetActive(biome.snow);
        }

        private Sprite RandomDecorSprite()
        {
            Sprite sp = null;
            for (int guard = 0; sp == null && guard < 20; guard++)
                sp = biome.decorSprites[Random.Range(0, biome.decorSprites.Count)];
            if (sp != null) return sp;
            foreach (Sprite s in biome.decorSprites) if (s != null) return s;
            return null;
        }

        // ================= Панорама фона =================

        /// <summary>Включить панораму локации (или вернуть фон из фигур, если арта нет).</summary>
        private void ApplyBackgroundArt()
        {
            Sprite bg = biome != null ? biome.background : null;
            bool art = bg != null;
            panoramaRoot.gameObject.SetActive(art);
            hills.gameObject.SetActive(!art);
            foreach (RectTransform b in hillBumps) b.gameObject.SetActive(!art);
            if (art && bg != panoramaSprite)
            {
                panoramaSprite = bg;
                panoramaHeight = -1f; // перестроить под новую картинку
            }
        }

        /// <summary>Копии панорамы во всю ширину сцены; каждая вторая зеркальная — края всегда совпадают.</summary>
        private void LayoutPanorama()
        {
            float height = Mathf.Max(50f, stage.rect.height - PanoramaBottom);
            panoramaHeight = height;
            float tileWidth = height * panoramaSprite.rect.width / panoramaSprite.rect.height;
            int count = Mathf.Max(2, Mathf.CeilToInt(stage.rect.width / tileWidth) + 1);
            if (count % 2 == 1) count++; // чётное число — чтобы при переносе чередование не сбивалось

            while (panorama.Count < count)
            {
                Image tile = MakeImage("PanoramaTile", panoramaRoot, Color.white);
                RectTransform tr = tile.rectTransform;
                tr.anchorMin = tr.anchorMax = new Vector2(0f, 0f);
                tr.pivot = new Vector2(0.5f, 0f);
                panorama.Add(tile);
            }
            for (int i = 0; i < panorama.Count; i++)
            {
                Image tile = panorama[i];
                tile.gameObject.SetActive(i < count);
                tile.sprite = panoramaSprite;
                RectTransform tr = tile.rectTransform;
                tr.sizeDelta = new Vector2(tileWidth, height);
                tr.localScale = new Vector3(i % 2 == 0 ? 1f : -1f, 1f, 1f);
                tr.anchoredPosition = new Vector2(i * tileWidth + tileWidth * 0.5f, PanoramaBottom);
            }
        }

        private void UpdatePanorama(float dx)
        {
            if (panoramaSprite == null || !panoramaRoot.gameObject.activeSelf) return;
            if (!Mathf.Approximately(panoramaHeight, Mathf.Max(50f, stage.rect.height - PanoramaBottom)))
                LayoutPanorama();

            int count = 0;
            float maxRight = float.MinValue;
            foreach (Image tile in panorama)
            {
                if (!tile.gameObject.activeSelf) continue;
                count++;
                RectTransform tr = tile.rectTransform;
                tr.anchoredPosition += Vector2.left * dx;
                maxRight = Mathf.Max(maxRight, tr.anchoredPosition.x + tr.sizeDelta.x * 0.5f);
            }
            if (count == 0) return;
            foreach (Image tile in panorama)
            {
                if (!tile.gameObject.activeSelf) continue;
                RectTransform tr = tile.rectTransform;
                float w = tr.sizeDelta.x;
                if (tr.anchoredPosition.x + w * 0.5f < 0f)
                {
                    // Ушла за левый край — ставим справа за последней
                    tr.anchoredPosition = new Vector2(maxRight + w * 0.5f, tr.anchoredPosition.y);
                    maxRight += w;
                }
            }
        }

        private void SnapColors()
        {
            curSky = biome.skyColor;
            curHills = biome.hillsColor;
            curGround = biome.groundColor;
            curDecor = biome.decorColor;
            ApplyColors();
        }

        private void BlendColors(float t)
        {
            if (biome == null) return;
            curSky = Color.Lerp(curSky, biome.skyColor, t);
            curHills = Color.Lerp(curHills, biome.hillsColor, t);
            curGround = Color.Lerp(curGround, biome.groundColor, t);
            curDecor = Color.Lerp(curDecor, biome.decorColor, t);
            ApplyColors();
        }

        private void ApplyColors()
        {
            sky.color = curSky;
            hills.color = curHills;
            foreach (RectTransform b in hillBumps) b.GetComponent<Image>().color = curHills;
            ground.color = curGround;
            if (!artDecor)
                foreach (Image d in decorImages) d.color = curDecor;
        }

        private static void Scroll(List<RectTransform> items, float dx, float width)
        {
            foreach (RectTransform r in items)
            {
                Vector2 p = r.anchoredPosition;
                p.x -= dx;
                if (p.x + r.sizeDelta.x < 0f) p.x += width + r.sizeDelta.x + Random.Range(0f, 120f);
                r.anchoredPosition = p;
            }
        }

        private void UpdateSnow(float dt, float width)
        {
            if (biome == null || !biome.snow) return;
            float height = stage.rect.height;
            foreach (RectTransform r in snow)
            {
                Vector2 p = r.anchoredPosition + new Vector2(-40f, -60f) * dt;
                if (p.y < 0f) p = new Vector2(Random.Range(0f, width + 100f), height);
                if (p.x < 0f) p.x += width;
                r.anchoredPosition = p;
            }
        }

        // ================= Поезд =================

        private void UpdateTrain(TrainInstance train, float dt, bool moving)
        {
            string sig = train.instanceId + ":" + string.Join(",", train.wagonIds);
            if (sig != trainSignature)
            {
                trainSignature = sig;
                BuildTrain(train);
            }
            bob += dt * (moving ? 12f : 0f);
            float y = RailY + (moving ? Mathf.Abs(Mathf.Sin(bob)) * 2f : 0f);
            trainRoot.anchoredPosition = new Vector2(stage.rect.width * 0.62f, y);
        }

        private void BuildTrain(TrainInstance train)
        {
            foreach (Image p in trainParts) Destroy(p.gameObject);
            trainParts.Clear();
            if (chimneyMarker != null) { Destroy(chimneyMarker.gameObject); chimneyMarker = null; }

            TrainData model = root.Trains.GetModel(train);
            if (model != null && model.sprite != null)
            {
                BuildTrainFromArt(train, model);
                return;
            }

            // Паровоз справа, вагоны тянутся влево
            Part("Engine", new Color(0.75f, 0.15f, 0.15f), new Vector2(0f, 8f), new Vector2(120f, 56f));
            Part("Cabin", new Color(0.55f, 0.1f, 0.1f), new Vector2(-10f, 64f), new Vector2(46f, 34f));
            Image chim = Part("Chimney", new Color(0.2f, 0.2f, 0.22f), new Vector2(84f, 64f), new Vector2(16f, 30f));
            chimney = chim.rectTransform;
            smokes = true;
            AddWheels(0f, 120f);

            float x = -10f;
            foreach (WagonInstance w in root.Wagons.GetTrainWagons(train))
            {
                WagonData type = root.Wagons.GetWagonType(w);
                Color c = type != null ? type.color : new Color(0.55f, 0.4f, 0.3f);
                x -= 96f;
                Part("Wagon", c, new Vector2(x, 10f), new Vector2(88f, 46f));
                Part("Coupler", new Color(0.2f, 0.2f, 0.2f), new Vector2(x + 88f, 22f), new Vector2(8f, 4f));
                AddWheels(x, 88f);
            }
        }

        /// <summary>
        /// Поезд из арта модели. Картинки нарисованы носом влево, а здесь поезд едет вправо — поэтому они отражены.
        /// Чего нет в арте (например, грузового вагона) — рисуется прямоугольником цвета вагона.
        /// </summary>
        private void BuildTrainFromArt(TrainInstance train, TrainData model)
        {
            float locoWidth = SpriteWidth(model.sprite, LocoHeight);
            SpritePart("Loco", model.sprite, 0f, locoWidth, LocoHeight);

            // Дым — у дизеля из крыши ближе к хвосту; электропоезд не дымит
            smokes = !model.isElectric;
            var marker = new GameObject("Exhaust", typeof(RectTransform));
            marker.transform.SetParent(trainRoot, false);
            chimneyMarker = (RectTransform)marker.transform;
            chimneyMarker.anchorMin = chimneyMarker.anchorMax = chimneyMarker.pivot = Vector2.zero;
            chimneyMarker.anchoredPosition = new Vector2(locoWidth * 0.3f, LocoHeight - 30f);
            chimney = chimneyMarker;

            float x = 0f;
            foreach (WagonInstance w in root.Wagons.GetTrainWagons(train))
            {
                WagonData type = root.Wagons.GetWagonType(w);
                Sprite sp = type != null ? model.GetWagonSprite(type.kind) : null;
                if (sp != null)
                {
                    float width = SpriteWidth(sp, WagonHeight);
                    x -= width + WagonGap;
                    SpritePart("Wagon", sp, x, width, WagonHeight);
                }
                else
                {
                    Color c = type != null ? type.color : new Color(0.55f, 0.4f, 0.3f);
                    x -= 96f;
                    Part("Wagon", c, new Vector2(x, 10f), new Vector2(88f, 46f));
                    AddWheels(x, 88f);
                }
            }
        }

        private static float SpriteWidth(Sprite sprite, float height) => height * sprite.rect.width / sprite.rect.height;

        /// <summary>Картинка поезда/вагона, отражённая по горизонтали, занимает [x, x + width].</summary>
        private void SpritePart(string name, Sprite sprite, float x, float width, float height)
        {
            Image img = MakeImage(name, trainRoot, Color.white);
            img.sprite = sprite;
            img.preserveAspect = true;
            RectTransform r = img.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(1f, 0f);
            r.localScale = new Vector3(-1f, 1f, 1f);
            r.anchoredPosition = new Vector2(x, -4f);
            r.sizeDelta = new Vector2(width, height);
            trainParts.Add(img);
        }

        private void AddWheels(float x, float width)
        {
            Part("Wheel", new Color(0.1f, 0.1f, 0.1f), new Vector2(x + 10f, 0f), new Vector2(18f, 14f));
            Part("Wheel", new Color(0.1f, 0.1f, 0.1f), new Vector2(x + width - 28f, 0f), new Vector2(18f, 14f));
        }

        private Image Part(string name, Color color, Vector2 pos, Vector2 size)
        {
            Image img = MakeImage(name, trainRoot, color);
            RectTransform r = img.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0f);
            r.anchoredPosition = pos;
            r.sizeDelta = size;
            trainParts.Add(img);
            return img;
        }

        // ================= Дым =================

        private void UpdateSmoke(float dt, bool moving, float scroll)
        {
            smokeTimer -= dt;
            if (moving && smokes && chimney != null && smokeTimer <= 0f)
            {
                smokeTimer = 0.12f;
                SpawnPuff(scroll);
            }

            for (int i = smoke.Count - 1; i >= 0; i--)
            {
                smokeAge[i] += dt;
                float age = smokeAge[i];
                RectTransform r = smoke[i].rectTransform;
                r.anchoredPosition += smokeVel[i] * dt;
                r.sizeDelta = Vector2.one * (14f + age * 40f);
                Color c = smoke[i].color;
                c.a = Mathf.Clamp01(0.8f - age * 0.5f);
                smoke[i].color = c;
                if (age > 1.6f)
                {
                    Destroy(smoke[i].gameObject);
                    smoke.RemoveAt(i);
                    smokeVel.RemoveAt(i);
                    smokeAge.RemoveAt(i);
                }
            }
        }

        private void SpawnPuff(float scroll)
        {
            Image puff = MakeImage("Smoke", stage, new Color(0.85f, 0.85f, 0.85f, 0.8f));
            RectTransform r = puff.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.anchorMin = r.anchorMax = new Vector2(0f, 0f);
            r.anchoredPosition = trainRoot.anchoredPosition + chimney.anchoredPosition + new Vector2(8f, 32f);
            smoke.Add(puff);
            smokeVel.Add(new Vector2(-scroll * 0.6f + Random.Range(-10f, 10f), Random.Range(50f, 80f)));
            smokeAge.Add(0f);
        }

        // ================= Помощники =================

        private static Image MakeImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static void Stretch(RectTransform r, float yMin, float yMax)
        {
            r.anchorMin = new Vector2(0f, yMin);
            r.anchorMax = new Vector2(1f, yMax);
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        /// <summary>Полоса во всю ширину: от y снизу, высотой height.</summary>
        private static void Band(RectTransform r, float y, float height)
        {
            r.anchorMin = new Vector2(0f, 0f);
            r.anchorMax = new Vector2(1f, 0f);
            r.pivot = new Vector2(0.5f, 0f);
            r.anchoredPosition = new Vector2(0f, y);
            r.sizeDelta = new Vector2(0f, height);
        }
    }
}
