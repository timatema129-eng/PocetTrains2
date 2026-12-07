using System.Collections.Generic;
using UnityEngine;
using TrainManager.Data;
using TrainManager.Trains;

namespace TrainManager.Core
{
    /// <summary>
    /// СТРЕСС-ТЕСТ нагрузки (включается полем GameDatabase.stressTestTrains, например 40).
    /// Работает на отдельном сохранении (save_stress.json), настоящую игру не трогает.
    /// • открывает всю карту и покупает все линии;
    /// • доводит число поездов до заданного, расставляя их по случайным городам;
    /// • каждые полсекунды отправляет стоящие поезда по случайному маршруту из 2–4 участков,
    ///   цепляя по 3 тестовых вагона (чтобы шла выгрузка, доход и сохранения, как в живой игре);
    /// • в левом верхнем углу показывает FPS, худший кадр, время и размер сохранения, сборки мусора.
    /// Создаёт его GameRoot, в сцену добавлять не нужно.
    /// </summary>
    public class StressTestRunner : MonoBehaviour
    {
        private GameRoot root;
        private int targetTrains;
        private float nextDispatch;

        // Замеры за последнюю секунду
        private float windowStart;
        private int windowFrames;
        private float windowWorstMs;
        private float fps, worstMs;
        private int gcAtStart;
        private float startTime;
        private readonly System.Random random = new System.Random(12345);

        private GUIStyle style;
        private string report = "";

        public void Setup(GameRoot gameRoot, int trains)
        {
            root = gameRoot;
            targetTrains = Mathf.Max(1, trains);

            root.Network.DebugOwnEverything();
            SpawnTrains();
            root.RequestSave();

            gcAtStart = System.GC.CollectionCount(0);
            startTime = windowStart = Time.unscaledTime;
            Debug.Log($"[Stress] Стресс-тест: поездов {root.State.trains.Count}, вагонов {root.State.wagons.Count}");
        }

        private void SpawnTrains()
        {
            var cities = new List<CityData>();
            foreach (CityData city in root.Database.cities)
                if (city != null && root.Database.GetLines(city).Count > 0) cities.Add(city);
            if (cities.Count == 0 || root.Database.startTrain == null) return;

            while (root.State.trains.Count < targetTrains)
            {
                CityData city = cities[random.Next(cities.Count)];
                root.Trains.CreateTrain(root.Database.startTrain, city);
            }
        }

        private void Update()
        {
            if (root == null || !root.IsReady) return;

            Measure();

            if (Time.unscaledTime < nextDispatch) return;
            nextDispatch = Time.unscaledTime + 0.5f;

            foreach (TrainInstance train in root.State.trains)
            {
                if (train == null) continue;
                if (train.state == TrainState.Stranded) Rescue(train);
                if (train.IsMoving) continue;
                Dispatch(train);
            }
        }

        /// <summary>Сломанный на линии — сразу «отбуксировать» в город, откуда ехал (в тесте бесплатно).</summary>
        private static void Rescue(TrainInstance train)
        {
            TripState trip = train.trip;
            int leg = trip != null && trip.IsActive ? Mathf.Clamp(trip.failLegIndex, 0, trip.LastIndex) : -1;
            if (leg >= 0) train.currentCityId = trip.stopIds[leg];
            train.trip = new TripState();
            train.state = TrainState.Idle;
            train.breakdown = BreakdownState.None;
        }

        private void Dispatch(TrainInstance train)
        {
            CityData city = root.Database.GetCity(train.currentCityId);
            if (city == null) return;

            // В тесте поезд всегда исправен и заправлен
            train.breakdown = BreakdownState.None;
            train.condition = 100f;
            if (train.wagonIds.Count == 0) root.Wagons.GiveTestWagons(train, city, 3);
            train.fuel = root.Fuel.GetCapacity(train);
            if (train.state == TrainState.OutOfFuel) train.state = TrainState.Idle;

            List<CityData> stops = RandomRoute(city, 2 + random.Next(3));
            if (stops.Count < 2) return;
            root.Branches.DebugSetBranch(train, stops); // в тесте ветка = случайная цепочка, без оплаты
            root.Trains.TryStartTrip(train, stops);
        }

        /// <summary>Случайная цепочка городов по купленным линиям без возврата назад.</summary>
        private List<CityData> RandomRoute(CityData from, int legs)
        {
            var stops = new List<CityData> { from };
            CityData previous = null, current = from;
            var options = new List<CityData>();
            for (int i = 0; i < legs; i++)
            {
                options.Clear();
                foreach (RailwayLineData line in root.Database.GetLines(current))
                {
                    if (!root.Network.IsLineOwned(line)) continue;
                    CityData other = line.cityA == current ? line.cityB : line.cityA;
                    if (other != null && other != previous && !stops.Contains(other)) options.Add(other);
                }
                if (options.Count == 0) break;
                previous = current;
                current = options[random.Next(options.Count)];
                stops.Add(current);
            }
            return stops;
        }

        private void Measure()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            windowFrames++;
            if (ms > windowWorstMs) windowWorstMs = ms;

            float elapsed = Time.unscaledTime - windowStart;
            if (elapsed < 1f) return;

            fps = windowFrames / elapsed;
            worstMs = windowWorstMs;
            windowFrames = 0;
            windowWorstMs = 0f;
            windowStart = Time.unscaledTime;

            int moving = 0;
            foreach (TrainInstance t in root.State.trains) if (t != null && t.IsMoving) moving++;
            SaveService saves = root.Saves;
            float minutes = Mathf.Max(1f / 60f, (Time.unscaledTime - startTime) / 60f);
            long heapMb = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / (1024 * 1024);

            report = $"СТРЕСС-ТЕСТ  FPS {fps:0}  худший кадр {worstMs:0} мс\n" +
                     $"поездов {root.State.trains.Count}, в пути {moving}, вагонов {root.State.wagons.Count}\n" +
                     (saves != null
                         ? $"сохранение {saves.LastSaveMs:0.0} мс, {saves.LastSaveChars / 1024f:0} КБ, " +
                           $"записей {saves.SaveCount / minutes:0}/мин\n"
                         : "") +
                     $"сборок мусора {(System.GC.CollectionCount(0) - gcAtStart) / minutes:0.0}/мин, куча {heapMb} МБ";
        }

        private void OnGUI()
        {
            if (string.IsNullOrEmpty(report)) return;
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = Mathf.Max(14, Screen.height / 40),
                    richText = false
                };
                style.normal.textColor = Color.yellow;
            }
            var area = new Rect(10f, 10f, Screen.width * 0.6f, Screen.height * 0.25f);
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(new Rect(area.x - 5f, area.y - 5f, area.width, style.fontSize * 5.5f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(area, report, style);
        }
    }
}
