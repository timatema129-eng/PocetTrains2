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
    /// Станции: у каждого города, где поезд останавливается, есть перрон, вокзал с табличкой, застройка
    /// и достопримечательность (GameDatabase.stationStyles / cityLandmarks). Перед остановкой поезд плавно
    /// тормозит, после неё трогается; на конечной стоит у вокзала. Локация выбирается по участку пути
    /// (линия → город назначения → регион), есть подводный тоннель с пузырями.
    /// На логику не влияет: время поездки, толчок и выгрузка не меняются.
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

        [Tooltip("За сколько секунд до станции поезд начинает тормозить (и столько же разгоняется после неё)")]
        public float brakeSeconds = 3f;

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
        private RectTransform stationRoot;
        private RectTransform tunnelRoot;
        private string stationCityId;
        private bool stationVisible;
        private float stationX;
        private float speedFactor = 1f;
        private readonly List<Image> decorCrowns = new List<Image>();
        private static Sprite circleSprite;
        private static Sprite triangleSprite;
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
        // Станция занимает примерно [x − 700, x + 700] от точки, где останавливается локомотив
        private const float StationHalfWidth = 700f;
        private const float PlatformTop = RailY + 16f;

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
            stationCityId = null;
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

            // Какой участок — от этого локация (сначала сама линия, потом город назначения)
            root.Trains.GetPosition(train, out string fromId, out string toId, out float legT);
            CityData from = root.Database.GetCity(fromId);
            CityData next = root.Database.GetCity(toId);
            TripBiome target = root.Database.GetBiome(from, next);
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
            float baseScroll = scrollPerSpeed50 * Mathf.Clamp(speed / 50f, 0.5f, 3f) * (moving ? 1f : 0f);
            PlaceStation(train, moving, baseScroll, fromId, toId);
            float scroll = baseScroll * speedFactor;
            float dt = Time.unscaledDeltaTime;
            float width = stage.rect.width;

            Scroll(decor, scroll * dt, width);
            HideDecorAtStation();
            Scroll(hillBumps, scroll * 0.3f * dt, width);
            UpdatePanorama(scroll * 0.3f * dt);
            UpdateSnow(dt, width);
            UpdateTrain(train, dt, moving);
            UpdateSmoke(dt, moving, scroll);

            if (caption != null)
            {
                CityData here = root.Database.GetCity(train.currentCityId);
                string state = train.state == TrainState.Stranded ? "<color=#ff6060>" + Loc.T("train_state.Stranded") + "</color>"
                    : moving && speedFactor < 1f && legT > 0.5f ? Loc.T("trip.approaching", next != null ? next.Name : "?")
                    : moving ? Loc.T("trip.progress", next != null ? next.Name : "?", legT * 100f, root.Trains.GetTripProgress(train) * 100f)
                    : Loc.T("trip.at_station_named", here != null ? here.Name : "");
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

            // Станция: за поездом, но перед землёй и холмами. Наполняется в BuildStation
            var stationGo = new GameObject("Station", typeof(RectTransform));
            stationGo.transform.SetParent(stage, false);
            stationRoot = (RectTransform)stationGo.transform;
            stationRoot.anchorMin = stationRoot.anchorMax = stationRoot.pivot = Vector2.zero;
            stationRoot.sizeDelta = Vector2.zero;
            stationGo.SetActive(false);

            for (int i = 0; i < 10; i++)
            {
                Image d = MakeImage("Decor", stage, Color.green);
                RectTransform r = d.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 0f);
                r.anchoredPosition = new Vector2(i * 140f + Random.Range(0f, 60f), Random.Range(20f, 80f));
                decor.Add(r);
                decorImages.Add(d);

                // Крона для акаций: сам объект — ствол, крона — плоский овал сверху
                Image crown = MakeImage("Crown", r, Color.green);
                crown.sprite = Circle;
                RectTransform cr = crown.rectTransform;
                cr.anchorMin = cr.anchorMax = new Vector2(0.5f, 1f);
                cr.pivot = new Vector2(0.5f, 0.5f);
                cr.anchoredPosition = Vector2.zero;
                crown.gameObject.SetActive(false);
                decorCrowns.Add(crown);
            }

            var trainGo = new GameObject("Train", typeof(RectTransform));
            trainGo.transform.SetParent(stage, false);
            trainRoot = (RectTransform)trainGo.transform;
            trainRoot.anchorMin = trainRoot.anchorMax = trainRoot.pivot = new Vector2(0f, 0f);
            trainRoot.anchoredPosition = new Vector2(0f, RailY);

            // Стеклянная труба подводного тоннеля — поверх поезда, почти прозрачная
            var tunnelGo = new GameObject("Tunnel", typeof(RectTransform));
            tunnelGo.transform.SetParent(stage, false);
            tunnelRoot = (RectTransform)tunnelGo.transform;
            Stretch(tunnelRoot, 0f, 1f);
            Band(MakeImage("Glass", tunnelRoot, new Color(0.75f, 0.92f, 1f, 0.12f)).rectTransform, RailY - 14f, 190f);
            Band(MakeImage("RimTop", tunnelRoot, new Color(0.85f, 0.96f, 1f, 0.55f)).rectTransform, RailY + 176f, 5f);
            Band(MakeImage("RimBottom", tunnelRoot, new Color(0.85f, 0.96f, 1f, 0.55f)).rectTransform, RailY - 14f, 5f);
            tunnelGo.SetActive(false);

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
                    decorCrowns[i].gameObject.SetActive(false);
                    Sprite sp = RandomDecorSprite();
                    img.sprite = sp;
                    img.color = Color.white;
                    float h = Random.Range(50f, 105f);
                    r.sizeDelta = new Vector2(h * sp.rect.width / sp.rect.height, h);
                    continue;
                }
                img.sprite = null;
                decorCrowns[i].gameObject.SetActive(biome.decor == BiomeDecor.Acacia);
                switch (biome.decor)
                {
                    case BiomeDecor.Dunes:
                        img.sprite = Triangle;
                        r.sizeDelta = new Vector2(Random.Range(160f, 280f), Random.Range(30f, 60f));
                        break;
                    case BiomeDecor.Seaweed: r.sizeDelta = new Vector2(Random.Range(8f, 14f), Random.Range(40f, 110f)); break;
                    case BiomeDecor.Acacia:
                        r.sizeDelta = new Vector2(Random.Range(7f, 10f), Random.Range(55f, 80f));
                        decorCrowns[i].rectTransform.sizeDelta = new Vector2(Random.Range(80f, 120f), Random.Range(22f, 32f));
                        break;
                    case BiomeDecor.Cactus: r.sizeDelta = new Vector2(Random.Range(14f, 22f), Random.Range(40f, 80f)); break;
                    case BiomeDecor.Rocks: r.sizeDelta = new Vector2(Random.Range(40f, 90f), Random.Range(20f, 45f)); break;
                    case BiomeDecor.Palms: r.sizeDelta = new Vector2(Random.Range(10f, 14f), Random.Range(90f, 140f)); break;
                    default: r.sizeDelta = new Vector2(Random.Range(26f, 40f), Random.Range(60f, 120f)); break;
                }
            }
            // Пузыри под водой — те же частицы, что снег, только светлее, крупнее и летят вверх
            foreach (RectTransform s in snow)
            {
                s.gameObject.SetActive(biome.snow || biome.underwater);
                s.sizeDelta = biome.underwater ? new Vector2(9f, 9f) : new Vector2(5f, 5f);
                Image img = s.GetComponent<Image>();
                img.sprite = biome.underwater ? Circle : null;
                img.color = biome.underwater ? new Color(0.85f, 0.97f, 1f, 0.6f) : Color.white;
            }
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
            {
                foreach (Image d in decorImages) d.color = curDecor;
                foreach (Image c in decorCrowns) c.color = curDecor;
            }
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
            if (biome == null) return;
            if (tunnelRoot != null) tunnelRoot.gameObject.SetActive(biome.underwater && !stationVisible);
            float height = stage.rect.height;
            if (biome.underwater)
            {
                foreach (RectTransform r in snow)
                {
                    Vector2 p = r.anchoredPosition + new Vector2(-20f + Mathf.Sin(r.anchoredPosition.y * 0.05f) * 10f, 70f) * dt;
                    if (p.y > height) p = new Vector2(Random.Range(0f, width + 100f), 0f);
                    if (p.x < 0f) p.x += width;
                    r.anchoredPosition = p;
                }
                return;
            }
            if (!biome.snow) return;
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
            Image loco = SpritePart("Loco", model.sprite, 0f, locoWidth, LocoHeight);
            loco.color = root.Branches.GetBodyTint(train); // свой цвет у каждого поезда (Ф-1)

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
        private Image SpritePart(string name, Sprite sprite, float x, float width, float height)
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
            return img;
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

        // ================= Станция =================

        /// <summary>
        /// Где сейчас станция и с какой долей скорости едет поезд.
        /// Перед остановкой поезд тормозит до нуля за brakeSeconds, после неё столько же разгоняется.
        /// Путь при торможении считается от оставшегося времени, поэтому поезд встаёт ровно у перрона
        /// в момент прибытия по логике игры.
        /// </summary>
        private void PlaceStation(TrainInstance train, bool moving, float baseScroll, string fromId, string toId)
        {
            speedFactor = 1f;
            string cityId = null;
            float offset = 0f;

            if (train.state == TrainState.Stranded)
            {
                speedFactor = 0f; // стоит на линии — станции рядом нет
            }
            else if (!moving)
            {
                cityId = train.currentCityId;
            }
            else if (root.Trains.GetLegTiming(train, out float sinceStart, out float toEnd))
            {
                float brake = Mathf.Max(0.05f, Mathf.Min(brakeSeconds, (sinceStart + toEnd) * 0.3f));
                speedFactor = Mathf.Clamp01(Mathf.Min(sinceStart, toEnd) / brake);
                float ahead = baseScroll * BrakeDistance(toEnd, brake);
                float behind = baseScroll * BrakeDistance(sinceStart, brake);
                if (ahead <= behind) { cityId = toId; offset = ahead; }
                else { cityId = fromId; offset = -behind; }
            }

            float width = stage.rect.width;
            float anchorX = width * 0.62f;
            float x = anchorX + offset;
            stationVisible = !string.IsNullOrEmpty(cityId)
                && x - StationHalfWidth < width && x + StationHalfWidth > 0f;
            if (stationVisible && cityId != stationCityId) BuildStation(cityId);
            if (stationRoot.gameObject.activeSelf != stationVisible) stationRoot.gameObject.SetActive(stationVisible);
            if (stationVisible) stationRoot.anchoredPosition = new Vector2(x, 0f);
            stationX = x;
        }

        /// <summary>Путь за время t при торможении (или разгоне) за brake секунд, в долях полной скорости × секунды.</summary>
        private static float BrakeDistance(float t, float brake) =>
            t >= brake ? t - brake * 0.5f : t * t / (2f * brake);

        /// <summary>Деревья, кактусы и т. п. не растут на перроне.</summary>
        private void HideDecorAtStation()
        {
            foreach (RectTransform r in decor)
            {
                float left = r.anchoredPosition.x;
                float right = left + r.sizeDelta.x;
                bool onStation = stationVisible && right > stationX - 520f && left < stationX + 300f;
                if (r.gameObject.activeSelf == onStation) r.gameObject.SetActive(!onStation);
            }
        }

        /// <summary>
        /// Собрать станцию города: застройка сзади, достопримечательность, вокзал с табличкой, перрон, фонари.
        /// x = 0 — место, где останавливается локомотив; вагоны стоят левее.
        /// </summary>
        private void BuildStation(string cityId)
        {
            stationCityId = cityId;
            for (int i = stationRoot.childCount - 1; i >= 0; i--) Destroy(stationRoot.GetChild(i).gameObject);

            CityData city = root.Database.GetCity(cityId);
            StationStyle style = root.Database.GetStationStyle(city) ?? new StationStyle();
            CityLandmark landmark = root.Database.GetLandmark(city);
            var rng = new System.Random(StableHash(cityId)); // у города всегда одна и та же застройка

            // Застройка на заднем плане
            if (style.skylineSprite != null)
            {
                Image sk = Shape(stationRoot, style.skylineSprite, Color.white, 0f, GroundHeight, StationHalfWidth * 2f, style.skylineHeight.y);
                sk.preserveAspect = false;
            }
            else
            {
                float x = -StationHalfWidth;
                while (x < StationHalfWidth)
                {
                    float w = 50f + (float)rng.NextDouble() * 60f;
                    float h = Mathf.Lerp(style.skylineHeight.x, style.skylineHeight.y, (float)rng.NextDouble());
                    float tint = ((float)rng.NextDouble() - 0.5f) * 0.12f;
                    Color c = new Color(style.skylineColor.r + tint, style.skylineColor.g + tint, style.skylineColor.b + tint);
                    Shape(stationRoot, null, c, x + w * 0.5f, GroundHeight, w, h);
                    x += w + (float)rng.NextDouble() * 12f;
                }
            }

            // Достопримечательность справа от вокзала
            if (landmark != null) BuildLandmark(landmark, 380f, GroundHeight);

            // Вокзал
            const float bodyX = -170f, bodyW = 300f, bodyH = 120f;
            if (style.stationSprite != null)
            {
                Image st = Shape(stationRoot, style.stationSprite, Color.white, bodyX, PlatformTop, bodyW + 40f, bodyH + 60f);
                st.preserveAspect = true;
            }
            else
            {
                if (style.domedRoof) Shape(stationRoot, Circle, style.roofColor, bodyX, PlatformTop + bodyH - 60f, 150f, 120f);
                else Shape(stationRoot, Triangle, style.roofColor, bodyX, PlatformTop + bodyH, bodyW + 30f, 50f);
                Shape(stationRoot, null, style.buildingColor, bodyX, PlatformTop, bodyW, bodyH);
                Color window = new Color(0.95f, 0.9f, 0.65f);
                for (int i = 0; i < 4; i++)
                {
                    float wx = bodyX - bodyW * 0.5f + 40f + i * 73f;
                    if (i == 2) continue; // место под дверь
                    Shape(stationRoot, null, window, wx, PlatformTop + 30f, 30f, 40f);
                }
                Shape(stationRoot, null, style.roofColor, bodyX - bodyW * 0.5f + 40f + 2 * 73f, PlatformTop, 34f, 62f);
            }

            // Табличка с названием города
            Shape(stationRoot, null, new Color(0.12f, 0.2f, 0.4f), bodyX, PlatformTop + bodyH - 36f, 220f, 30f);
            MakeLabel(city != null ? city.Name : cityId, bodyX, PlatformTop + bodyH - 36f, 210f, 30f);

            // Перрон и фонари
            Shape(stationRoot, null, style.platformColor, -100f, RailY, 760f, 16f);
            Shape(stationRoot, null, new Color(0.95f, 0.8f, 0.2f), -100f, PlatformTop - 4f, 760f, 4f);
            foreach (float lx in new[] { -430f, 20f, 230f })
            {
                Shape(stationRoot, null, new Color(0.2f, 0.2f, 0.22f), lx, PlatformTop, 5f, 90f);
                Shape(stationRoot, Circle, new Color(1f, 0.92f, 0.6f), lx, PlatformTop + 84f, 14f, 14f);
            }
        }

        private void MakeLabel(string text, float x, float y, float w, float h)
        {
            var go = new GameObject("CityName", typeof(RectTransform));
            go.transform.SetParent(stationRoot, false);
            var label = go.AddComponent<TextMeshProUGUI>();
            if (caption != null) label.font = caption.font;
            label.text = text;
            label.color = Color.white;
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10f;
            label.fontSizeMax = 22f;
            label.raycastTarget = false;
            RectTransform r = label.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, 0f);
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(w, h);
        }

        /// <summary>Достопримечательность: картинка, если есть, иначе силуэт из простых фигур. (x, y) — низ по центру.</summary>
        private void BuildLandmark(CityLandmark lm, float x, float y)
        {
            if (lm.sprite != null)
            {
                const float artHeight = 240f;
                Shape(stationRoot, lm.sprite, Color.white, x, y, artHeight * lm.sprite.rect.width / lm.sprite.rect.height, artHeight);
                return;
            }

            Color c = lm.color;
            Color dark = new Color(c.r * 0.78f, c.g * 0.78f, c.b * 0.78f);
            Color light = new Color(0.97f, 0.95f, 0.85f);
            Color gold = new Color(0.95f, 0.8f, 0.3f);
            Transform p = stationRoot;
            Image R(float ox, float oy, float ow, float oh, Color oc) => Shape(p, null, oc, x + ox, y + oy, ow, oh);
            Image T(float ox, float oy, float ow, float oh, Color oc) => Shape(p, Triangle, oc, x + ox, y + oy, ow, oh);
            Image C(float ox, float oy, float ow, float oh, Color oc) => Shape(p, Circle, oc, x + ox, y + oy, ow, oh);

            switch (lm.kind)
            {
                case LandmarkKind.LatticeTower:
                    T(0f, 0f, 140f, 130f, c);
                    T(0f, 95f, 70f, 170f, c);
                    R(0f, 70f, 90f, 8f, dark);
                    R(0f, 150f, 50f, 6f, dark);
                    R(0f, 255f, 4f, 30f, c);
                    break;
                case LandmarkKind.ClockTower:
                    R(0f, 0f, 54f, 220f, c);
                    C(0f, 160f, 38f, 38f, light);
                    T(0f, 220f, 64f, 55f, dark);
                    R(0f, 270f, 4f, 20f, dark);
                    break;
                case LandmarkKind.KremlinTowers:
                    R(-280f, 0f, 520f, 50f, c); // стена
                    foreach (float tx in new[] { -200f, 0f, 160f })
                    {
                        float th = tx == 0f ? 190f : 140f;
                        R(tx, 0f, 40f, th, c);
                        T(tx, th, 50f, 70f, new Color(0.2f, 0.45f, 0.3f));
                        C(tx, th + 66f, 10f, 10f, new Color(0.9f, 0.15f, 0.15f));
                    }
                    break;
                case LandmarkKind.Colosseum:
                    R(0f, 0f, 280f, 120f, c);
                    R(-70f, 120f, 140f, 20f, c);
                    for (int row = 0; row < 3; row++)
                        for (int i = 0; i < 8; i++)
                            R(-122f + i * 35f, 12f + row * 36f, 18f, 24f, dark);
                    break;
                case LandmarkKind.Gate:
                    for (int i = 0; i < 6; i++) R(-100f + i * 40f, 0f, 14f, 110f, c);
                    R(0f, 110f, 230f, 30f, c);
                    R(0f, 140f, 50f, 22f, dark);
                    break;
                case LandmarkKind.Windmills:
                    foreach (float mx in new[] { -80f, 80f })
                    {
                        R(mx, 0f, 38f, 100f, c);
                        T(mx, 100f, 50f, 30f, dark);
                        Shape(p, null, light, x + mx, y + 108f, 8f, 120f, 40f, 0.5f);
                        Shape(p, null, light, x + mx, y + 108f, 8f, 120f, -50f, 0.5f);
                    }
                    break;
                case LandmarkKind.Temple:
                    R(0f, 0f, 250f, 16f, c);
                    for (int i = 0; i < 7; i++) R(-108f + i * 36f, 16f, 14f, 90f, c);
                    R(0f, 106f, 250f, 16f, c);
                    T(0f, 122f, 260f, 40f, c);
                    break;
                case LandmarkKind.Mosque:
                    C(0f, 30f, 150f, 150f, c);
                    R(0f, 0f, 190f, 95f, c);
                    C(0f, 175f, 10f, 10f, gold);
                    foreach (float mx in new[] { -150f, -120f, 120f, 150f })
                    {
                        float mh = Mathf.Abs(mx) > 130f ? 190f : 210f;
                        R(mx, 0f, 12f, mh, c);
                        T(mx, mh, 16f, 40f, dark);
                    }
                    break;
                case LandmarkKind.Pyramids:
                    T(-150f, 0f, 130f, 85f, dark);
                    T(160f, 0f, 190f, 125f, dark);
                    T(0f, 0f, 260f, 175f, c);
                    break;
                case LandmarkKind.TableMountain:
                    T(-170f, 0f, 160f, 130f, c);
                    T(170f, 0f, 160f, 130f, c);
                    R(0f, 0f, 340f, 130f, c);
                    break;
                case LandmarkKind.NeedleTower:
                    R(0f, 0f, 54f, 200f, c);
                    R(0f, 200f, 38f, 80f, c);
                    R(0f, 280f, 22f, 50f, c);
                    R(0f, 330f, 6f, 50f, dark);
                    break;
                case LandmarkKind.DomePalace:
                    C(0f, 40f, 130f, 130f, c);
                    R(0f, 0f, 220f, 95f, c);
                    C(0f, 168f, 10f, 14f, gold);
                    foreach (float mx in new[] { -135f, 135f })
                    {
                        R(mx, 0f, 12f, 160f, c);
                        C(mx, 156f, 18f, 18f, c);
                    }
                    break;
                case LandmarkKind.Pagoda:
                    for (int i = 0; i < 5; i++)
                    {
                        float pw = 130f - i * 20f;
                        R(0f, i * 44f, pw, 30f, c);
                        T(0f, i * 44f + 26f, pw + 50f, 20f, dark);
                    }
                    R(0f, 5 * 44f, 5f, 30f, dark);
                    break;
                case LandmarkKind.Skyscrapers:
                    {
                        float[] heights = { 190f, 300f, 240f, 330f, 210f };
                        for (int i = 0; i < heights.Length; i++)
                        {
                            Color col = i % 2 == 0 ? c : dark;
                            R(-130f + i * 62f, 0f, 50f, heights[i], col);
                        }
                        R(-130f + 3 * 62f, 330f, 5f, 40f, dark);
                    }
                    break;
                case LandmarkKind.Volcano:
                    T(0f, 0f, 440f, 230f, c);
                    T(0f, 160f, 136f, 70f, light);
                    break;
                case LandmarkKind.OperaSails:
                    R(0f, 0f, 300f, 22f, dark);
                    Shape(p, Triangle, c, x - 90f, y + 22f, 90f, 100f, 12f);
                    Shape(p, Triangle, c, x - 20f, y + 22f, 110f, 140f, 12f);
                    Shape(p, Triangle, c, x + 60f, y + 22f, 90f, 110f, 12f);
                    Shape(p, Triangle, c, x + 120f, y + 22f, 60f, 70f, 12f);
                    break;
                case LandmarkKind.Statue:
                    R(0f, 0f, 70f, 90f, new Color(0.6f, 0.55f, 0.45f));
                    R(0f, 90f, 46f, 26f, new Color(0.6f, 0.55f, 0.45f));
                    T(0f, 116f, 50f, 110f, c);
                    C(0f, 218f, 24f, 24f, c);
                    R(20f, 200f, 8f, 56f, c);
                    C(20f, 254f, 14f, 18f, gold);
                    break;
                case LandmarkKind.RedBridge:
                    R(0f, 50f, 560f, 12f, c);
                    foreach (float tx in new[] { -150f, 150f })
                    {
                        R(tx, 0f, 18f, 210f, c);
                        Shape(p, null, c, x + tx - 75f, y + 135f, 4f, 170f, -60f, 0.5f);
                        Shape(p, null, c, x + tx + 75f, y + 135f, 4f, 170f, 60f, 0.5f);
                    }
                    break;
                case LandmarkKind.TvTower:
                    R(0f, 0f, 16f, 280f, c);
                    C(0f, 190f, 64f, 30f, c);
                    R(0f, 280f, 4f, 70f, dark);
                    break;
                case LandmarkKind.StepPyramid:
                    for (int i = 0; i < 5; i++) R(0f, i * 30f, 250f - i * 42f, 30f, i % 2 == 0 ? c : dark);
                    R(0f, 150f, 50f, 34f, dark);
                    break;
                case LandmarkKind.StatueOnHill:
                    T(0f, 0f, 380f, 180f, c);
                    R(0f, 176f, 10f, 64f, light);
                    R(0f, 222f, 64f, 8f, light);
                    C(0f, 238f, 12f, 12f, light);
                    break;
            }
        }

        private static int StableHash(string s)
        {
            int h = 17;
            if (s != null) foreach (char ch in s) h = unchecked(h * 31 + ch);
            return h;
        }

        /// <summary>Фигура в группе: (x, y) — низ по центру (или центр, если pivotY = 0.5), поворот в градусах.</summary>
        private static Image Shape(Transform parent, Sprite sprite, Color color, float x, float y, float w, float h,
            float rotation = 0f, float pivotY = 0f)
        {
            Image img = MakeImage("Shape", parent, color);
            img.sprite = sprite;
            RectTransform r = img.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.pivot = new Vector2(0.5f, pivotY);
            r.anchoredPosition = new Vector2(x, y);
            r.sizeDelta = new Vector2(w, h);
            if (rotation != 0f) r.localRotation = Quaternion.Euler(0f, 0f, rotation);
            return img;
        }

        /// <summary>Круг (овал) для куполов, крон, пузырей — рисуется из кода, арт не нужен.</summary>
        private static Sprite Circle => circleSprite != null ? circleSprite : circleSprite = MakeShapeSprite(false);

        /// <summary>Треугольник вершиной вверх: крыши, пирамиды, горы, барханы.</summary>
        private static Sprite Triangle => triangleSprite != null ? triangleSprite : triangleSprite = MakeShapeSprite(true);

        private static Sprite MakeShapeSprite(bool triangle)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fx = x + 0.5f, fy = y + 0.5f;
                    bool inside;
                    if (triangle)
                        inside = Mathf.Abs(fx - size * 0.5f) <= (size - fy) * 0.5f;
                    else
                    {
                        float dx = fx - size * 0.5f, dy = fy - size * 0.5f;
                        inside = dx * dx + dy * dy <= size * size * 0.25f;
                    }
                    pixels[y * size + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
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
