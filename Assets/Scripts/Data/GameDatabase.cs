using System.Collections.Generic;
using UnityEngine;

namespace TrainManager.Data
{
    /// <summary>
    /// Каталог всех конфигов игры. Через него код находит конфиг по строковому ID.
    /// Зачем: в сохранение пишутся только ID (ссылку на ассет в файл не сохранить),
    /// а при загрузке по ID находится нужный конфиг.
    /// Новый город, линию, маршрут или поезд нужно добавить сюда в список.
    /// </summary>
    [CreateAssetMenu(fileName = "GameDatabase", menuName = "Train Manager/Game Database")]
    public class GameDatabase : ScriptableObject
    {
        [Header("Catalog")]
        public List<RegionData> regions = new List<RegionData>();
        public List<CityData> cities = new List<CityData>();
        public List<RailwayLineData> lines = new List<RailwayLineData>();
        public List<RouteData> routes = new List<RouteData>();
        public List<TrainData> trains = new List<TrainData>();
        public List<WagonData> wagons = new List<WagonData>();

        [Header("New game")]
        [Tooltip("Где стоит первый поезд в новой игре")]
        public CityData startCity;
        [Tooltip("Какой поезд есть у игрока в новой игре")]
        public TrainData startTrain;

        [Tooltip("Монеты в новой игре (10 000 — после плейтеста 08.12)")]
        public long startCoins = 10000;
        [Tooltip("Доллары в новой игре")]
        public long startDollars = 20;
        [Tooltip("ДЛЯ ТЕСТА: сколько дополнительных поездов той же модели дать в новой игре (проверка переключения поездов)")]
        [Min(0)] public int extraStartTrainsForTesting = 1;
        [Tooltip("СТРЕСС-ТЕСТ: 0 — выключен. Например 40: игра берёт отдельное сохранение (save_stress.json), " +
                 "открывает всю карту, создаёт столько поездов и сама гоняет их по случайным маршрутам. " +
                 "В углу экрана — FPS, худший кадр, время сохранения. Перед релизом вернуть 0!")]
        [Min(0)] public int stressTestTrains = 0;

        [Header("Continents (очередь открытия материков)")]
        [Tooltip("Материки открываются строго по этому списку сверху вниз: следующий можно купить, " +
                 "только когда открыты все выше. Порядок меняется перетаскиванием строк. " +
                 "Материки не из списка открываются в любой момент. Цена — в файле карты (строка region)")]
        public List<ContinentStep> continentOrder = new List<ContinentStep>
        {
            new ContinentStep { regionId = "europe", chapterName = "Глава 1. Европа",
                rewardText = "старт игры: вагоны, маршруты, толчок" },
            new ContinentStep { regionId = "asia", chapterName = "Глава 2. Россия и Азия",
                rewardText = "метро в Москве, широкие пути (скоро)",
                unlocksFeatures = new List<string> { ContinentFeatures.Metro, ContinentFeatures.WideGauge } },
            new ContinentStep { regionId = "africa", chapterName = "Глава 3. Африка",
                rewardText = "ценные и срочные грузы (скоро)", unlocksFeatures = new List<string> { ContinentFeatures.CargoTypes } },
            new ContinentStep { regionId = "south_america", chapterName = "Глава 4. Южная Америка",
                rewardText = "телепорт (скоро)", unlocksFeatures = new List<string> { ContinentFeatures.Teleport } },
            new ContinentStep { regionId = "oceania", chapterName = "Глава 5. Океания",
                rewardText = "подводный путь в Америку (скоро)", unlocksFeatures = new List<string> { ContinentFeatures.UnderseaLine } },
            // Финал. Когда появится сюжет, сюда можно поставить requiresFeature = ContinentFeatures.StoryFinale:
            // тогда Америку не купить, пока сюжет не вызовет Network.GrantFeature("story_finale").
            new ContinentStep { regionId = "north_america", chapterName = "Глава 6. Северная Америка",
                rewardText = "финал: Бостон" },
        };

        [Header("Economy (черновик баланса, числа меняются здесь)")]
        [Tooltip("Цена вагона = база + за км × расстояние до города назначения (по прямой)")]
        [Min(0f)] public float wagonBasePrice = 20f;
        [Min(0f)] public float wagonPricePerKm = 0.1f;
        [Tooltip("Доход за доставку = база + за км × расстояние от города покупки до города назначения")]
        [Min(0f)] public float deliveryBaseIncome = 40f;
        [Min(0f)] public float deliveryIncomePerKm = 0.3f;
        [Tooltip("Сколько вагонов в списке предложений станции")]
        [Min(1)] public int wagonOfferCount = 6;
        [Tooltip("Из скольких ближайших городов случайно выбираются города назначения")]
        [Min(1)] public int wagonOfferPool = 20;
        [Tooltip("Раз во сколько минут меняется бонус станции (подарок/реклама). С 09.12 вагоны так не обновляются — см. ниже")]
        [Min(1)] public int wagonOfferRefreshMinutes = 30;

        [Header("Wagon offers (пакет 3, 09.12; числа — черновик)")]
        [Tooltip("Купленная позиция заменяется новым вагоном через столько секунд (минимум)")]
        [Min(0)] public int wagonRespawnSecondsMin = 20;
        [Tooltip("…и максимум (для каждой покупки случайно между min и max)")]
        [Min(0)] public int wagonRespawnSecondsMax = 60;
        [Tooltip("Непроданный вагон в списке сменяется новым через столько минут (минимум). У каждой позиции свой срок")]
        [Min(1)] public int wagonOfferLifeMinutesMin = 3;
        [Tooltip("…и максимум")]
        [Min(1)] public int wagonOfferLifeMinutesMax = 10;
        [Tooltip("Доля вагонов «по линии» (город назначения на ветке поезда, которая проходит через станцию)")]
        [Range(0f, 1f)] public float wagonOnLineShare = 0.6f;
        [Tooltip("Сколько первых позиций списка всегда «по линии», если через станцию проходит ветка")]
        [Min(0)] public int wagonOnLineGuaranteed = 2;
        [Tooltip("Цена вагона «по линии» относительно нормы (дешевле)")]
        [Min(0.01f)] public float wagonOnLinePriceMultiplier = 0.85f;
        [Tooltip("Цена вагона «вне линии» относительно нормы (дороже)")]
        [Min(0.01f)] public float wagonOffLinePriceMultiplier = 1.2f;
        [Tooltip("Разброс цены обычного вагона: 0.3 = от −30 % до +30 %")]
        [Range(0f, 0.9f)] public float wagonPriceSpread = 0.3f;
        [Tooltip("Во сколько раз путь по рельсам длиннее прямой (для правила «в ноль»: худший расход топлива)")]
        [Min(1f)] public float wagonRouteDetour = 1.3f;

        [Header("Dollar wagons (Ф-4, 09.12)")]
        [Tooltip("Шанс вагона за доллары = шанс редкого бокса × это число (решение Артема 08.12: в 2 раза чаще)")]
        [Min(0f)] public float dollarWagonChanceMultiplier = 2f;
        [Tooltip("Вагон за доллары и платят за него, и приносит он доллары (09.12). Цена = цена вагона «вне линии» по среднему курсу (мин. 1 $). " +
                 "Доход в $ = обычный доход × это число по среднему курсу (минимум цена + 1 $). Выгода в монетах зависит от курса обмена")]
        [Min(1f)] public float dollarWagonIncomeMultiplier = 3f;

        [Header("Fuel (черновик баланса)")]
        [Tooltip("Топлива на 1 км пути")]
        [Min(0f)] public float fuelPerKm = 0.01f;
        [Tooltip("Толчок: топливо на каждое НОВОЕ отправление (проезд промежуточной станции — без толчка)")]
        [Min(0f)] public float fuelPushBase = 2f;
        [Tooltip("Добавка к толчку за каждый грузовой вагон в составе")]
        [Min(0f)] public float fuelPushPerWagon = 0.25f;
        [Tooltip("Цена 1 единицы топлива при заправке, монет")]
        [Min(0f)] public float fuelPriceCoins = 2f;

        [Header("Network (черновик баланса)")]
        [Tooltip("Цена линии = база + за км × дистанция линии, монет")]
        [Min(0f)] public float linePriceBase = 50f;
        [Min(0f)] public float linePricePerKm = 0.5f;
        [Tooltip("В новой игре бесплатно даются все линии из стартового города")]
        public bool freeLinesFromStartCity = true;
        [Tooltip("НЕ ИСПОЛЬЗУЕТСЯ с 07.12: путь = место для ветки, цена пути N = цена дороги × N (NetworkService.GetTrackPrice)")]
        [Min(0f)] public float trackPriceBase = 300f;
        [Tooltip("НЕ ИСПОЛЬЗУЕТСЯ с 07.12 (см. выше)")]
        [Min(0f)] public float trackPriceStep = 200f;
        [Tooltip("Максимум путей на одной линии = максимум веток (маршрутов) на участке")]
        [Min(1)] public int maxTracksPerLine = 5;
        [Tooltip("Электрификация линии (дорого) = база + за км × дистанция, монет")]
        [Min(0f)] public float electrifyPriceBase = 1000f;
        [Min(0f)] public float electrifyPricePerKm = 3f;

        [Header("Stations")]
        [Tooltip("Мест для вагонов на складе станции в начале")]
        [Min(0)] public int stationBaseSlots = 5;
        [Tooltip("Сколько мест добавляет одно расширение склада")]
        [Min(1)] public int stationExpandSlots = 5;
        [Tooltip("Цена первого расширения, доллары")]
        [Min(0)] public int stationExpandPriceDollars = 10;
        [Tooltip("На сколько долларов дорожает каждое следующее расширение (0 — всегда одна цена)")]
        [Min(0)] public int stationExpandPriceStep = 0;

        [Header("Boxes and parts (черновик баланса)")]
        [Tooltip("Обычный, редкий, эпический (детали маглевов любых открытых регионов). Не продаются: находят и открывают за доллары. " +
                 "Маглев-боксы регионов сюда добавлять не нужно — они создаются сами (box_maglev_ИД)")]
        public List<BoxConfig> boxes = new List<BoxConfig>
        {
            new BoxConfig { boxId = "box_common", displayName = "Обычный бокс", rarity = TrainRarity.Common, priceDollars = 5 },
            new BoxConfig { boxId = "box_rare", displayName = "Редкий бокс", rarity = TrainRarity.Rare, priceDollars = 20 },
            new BoxConfig { boxId = "box_epic", displayName = "Эпический бокс", rarity = TrainRarity.Maglev, priceDollars = 100 },
        };
        [Tooltip("Сколько лома даёт разборка поезда за каждую деталь, нужную для его сборки")]
        [Min(0)] public int scrapPerPart = 1;

        [Header("Box drops (07.12, числа — черновик)")]
        [Tooltip("Шанс, что после рейса (поезд доехал до конечной) в случайном городе появится обычный бокс")]
        [Range(0f, 1f)] public float commonBoxDropChance = 0.2f;
        [Tooltip("Шанс редкого бокса после рейса (только когда открыт регион rareBoxRegionId)")]
        [Range(0f, 1f)] public float rareBoxDropChance = 0.05f;
        [Tooltip("Редкие боксы появляются и открываются только после открытия этого региона")]
        public string rareBoxRegionId = "africa";
        [Tooltip("Сколько вагонов привезти в город, чтобы забрать обычный бокс")]
        [Min(1)] public int commonBoxClaimWagons = 1;
        [Tooltip("Сколько вагонов привезти в город, чтобы забрать редкий бокс")]
        [Min(1)] public int rareBoxClaimWagons = 2;
        [Tooltip("Обычный бокс лежит в городе столько минут (0 — пока не заберут)")]
        [Min(0)] public int commonBoxLifetimeMinutes = 0;
        [Tooltip("Срок годности редкого бокса: успей привезти вагоны за столько минут")]
        [Min(1)] public int rareBoxLifetimeMinutes = 120;
        [Tooltip("Больше стольких боксов одновременно на карте не лежит")]
        [Min(1)] public int maxBoxDropsOnMap = 3;
        [Tooltip("После кампании региона: каждые N вагонов, привезённых в его города, — маглев-бокс региона")]
        [Min(1)] public int maglevBoxEveryWagons = 50;
        [Tooltip("Цена открытия маглев-бокса региона, $")]
        [Min(0)] public int maglevBoxPriceDollars = 100;
        [Tooltip("Кампании регионов: привези N вагонов в регион → готовый легендарный поезд")]
        public List<RegionCampaign> regionCampaigns = DefaultRegionCampaigns();

        public static List<RegionCampaign> DefaultRegionCampaigns() => new List<RegionCampaign>
        {
            new RegionCampaign { regionId = "europe", displayName = "Европа: восстанови сообщение между столицами" },
            new RegionCampaign { regionId = "asia", displayName = "Азия: проложи Великий шёлковый путь" },
            new RegionCampaign { regionId = "africa", displayName = "Помоги Африке: довези лекарства" },
            new RegionCampaign { regionId = "south_america", displayName = "Южная Америка: вывези урожай кофе" },
            new RegionCampaign { regionId = "oceania", displayName = "Океания: доставь воду в глубь материка" },
            new RegionCampaign { regionId = "north_america", displayName = "Северная Америка: построй трансконтинентальную магистраль" },
        };

        [Header("Wear and repair (черновик баланса)")]
        [Tooltip("Техобслуживание (до 100%) = база + k × (недостающие %)². Чем раньше, тем дешевле")]
        [Min(0f)] public float maintenanceBaseCoins = 10f;
        [Min(0f)] public float maintenanceCoinsPerMissingSq = 0.03f;
        [Tooltip("Шанс случайной поломки по прибытии при 100% состояния")]
        [Range(0f, 1f)] public float breakdownChanceAtFull = 0.02f;
        [Tooltip("Добавка к шансу при 0% состояния (растёт по квадрату износа)")]
        [Range(0f, 1f)] public float breakdownChanceAtZero = 0.35f;
        [Tooltip("Какая доля случайных поломок — лёгкие (остальные — «сломан»)")]
        [Range(0f, 1f)] public float lightBreakdownShare = 0.5f;
        [Tooltip("С лёгкой поломкой: шанс сломаться на каждом участке пути")]
        [Range(0f, 1f)] public float lightFailChancePerLeg = 0.25f;
        [Tooltip("Ремонт лёгкой поломки: монеты или лом")]
        [Min(0)] public int repairLightCoins = 25;
        [Min(0)] public int repairLightScrap = 2;
        [Tooltip("Ремонт «сломан»: монеты или лом")]
        [Min(0)] public int repairBrokenCoins = 60;
        [Min(0)] public int repairBrokenScrap = 5;
        [Tooltip("Буксировка поезда, вставшего на линии, до города, откуда он ехал")]
        [Min(0)] public int towCoins = 100;

        [Header("Exchange and selling (черновик баланса)")]
        [Tooltip("Курс: монет за 1 $. Минимум (начало и конец цикла)")]
        [Min(1)] public int exchangeMinRate = 120;
        [Tooltip("Курс: максимум возможного пика цикла")]
        [Min(1)] public int exchangeMaxRate = 400;
        [Tooltip("Длина цикла курса, реальных дней")]
        [Min(1)] public int exchangeCycleDays = 3;
        [Tooltip("Курс меняется раз в столько минут")]
        [Min(1)] public int exchangeStepMinutes = 60;
        [Tooltip("Продажа вагона: доля от цены покупки")]
        [Range(0f, 1f)] public float wagonSellShare = 0.5f;

        [Header("Quests (черновик: частота, количество, длительность — уточнить)")]
        [Tooltip("Сколько заданий может быть одновременно")]
        [Min(0)] public int maxActiveQuests = 2;
        [Tooltip("Раз во сколько реальных минут появляется новое задание (если есть место)")]
        [Min(1)] public int questSpawnMinutes = 60;
        public List<QuestTemplate> questTemplates = new List<QuestTemplate>
        {
            new QuestTemplate { templateId = "deliver_epic", kind = QuestKind.DeliverTo, minWagons = 3, maxWagons = 5,
                durationMinutes = 180, reward = new RewardData { boxIds = new List<string> { "box_epic" } } },
            new QuestTemplate { templateId = "take_epic", kind = QuestKind.TakeFrom, minWagons = 3, maxWagons = 5,
                durationMinutes = 180, reward = new RewardData { boxIds = new List<string> { "box_epic" } } },
            // Побочные (пакет 5, Ф-5): без срока, монеты
            new QuestTemplate { templateId = "side_deliver", kind = QuestKind.DeliverTo, category = QuestCategory.Side,
                minWagons = 4, maxWagons = 8, reward = new RewardData { coins = 1500 } },
            new QuestTemplate { templateId = "side_take", kind = QuestKind.TakeFrom, category = QuestCategory.Side,
                minWagons = 4, maxWagons = 8, reward = new RewardData { coins = 1500 } },
        };
        [Tooltip("Сколько побочных заданий (без срока) может висеть одновременно; новые появляются сразу, как место освободилось")]
        [Min(0)] public int maxSideQuests = 2;

        [Header("Achievements (черновик наград)")]
        public List<AchievementData> achievements = new List<AchievementData>
        {
            new AchievementData { achievementId = "region_1", displayName = "Новый регион", stat = AchievementStat.RegionsUnlocked, target = 1, reward = new RewardData { dollars = 5 } },
            new AchievementData { achievementId = "region_3", displayName = "Три региона", stat = AchievementStat.RegionsUnlocked, target = 3, reward = new RewardData { dollars = 15 } },
            new AchievementData { achievementId = "lines_10", displayName = "10 линий", stat = AchievementStat.LinesBought, target = 10, reward = new RewardData { coins = 300 } },
            new AchievementData { achievementId = "delivered_10", displayName = "10 вагонов доставлено", stat = AchievementStat.WagonsDelivered, target = 10, reward = new RewardData { coins = 200 } },
            new AchievementData { achievementId = "delivered_100", displayName = "100 вагонов доставлено", stat = AchievementStat.WagonsDelivered, target = 100, reward = new RewardData { dollars = 5 } },
            new AchievementData { achievementId = "assembled_1", displayName = "Первый собранный поезд", stat = AchievementStat.TrainsAssembled, target = 1, reward = new RewardData { coins = 200 } },
            new AchievementData { achievementId = "km_1000", displayName = "1000 км", stat = AchievementStat.DistanceKm, target = 1000, reward = new RewardData { dollars = 2 } },
            new AchievementData { achievementId = "km_10000", displayName = "10 000 км", stat = AchievementStat.DistanceKm, target = 10000, reward = new RewardData { dollars = 10 } },
            new AchievementData { achievementId = "quest_1", displayName = "Первое задание", stat = AchievementStat.QuestsCompleted, target = 1, reward = new RewardData { dollars = 5 } },
        };

        [Header("Achievements v2 (пакет 6): карточки со ступенями, награда кнопкой «Забрать»")]
        [Tooltip("Старый список achievements выше больше не используется. ID ступени = lineId_target; " +
                 "у старых достижений ID совпадают, полученные раньше не выдаются второй раз")]
        public List<AchievementLine> achievementLines = DefaultAchievementLines();
        [Tooltip("Чудеса мира: награды за достопримечательности по кругу (монеты → доллары → обычный бокс)")]
        public long landmarkRewardCoins = 1000;
        public long landmarkRewardDollars = 5;
        [Tooltip("Коллекция «все чудеса материка»: эпический бокс + доллары")]
        public long landmarkCollectionDollars = 10;

        public static List<AchievementLine> DefaultAchievementLines()
        {
            const AchievementGroup L = AchievementGroup.Logistics, N = AchievementGroup.Network,
                T = AchievementGroup.Trains, S = AchievementGroup.Story;
            return new List<AchievementLine>
            {
                AchievementLine.Make("delivered", L, AchievementStat.WagonsDelivered,
                    AchievementLine.Coins(10, 200), AchievementLine.Dollars(100, 5), AchievementLine.Box(500, "box_rare"), AchievementLine.Box(1000, "box_epic")),
                AchievementLine.Make("coins", L, AchievementStat.CoinsEarned,
                    AchievementLine.Dollars(10000, 3), AchievementLine.Dollars(100000, 10), AchievementLine.Box(1000000, "box_epic")),
                AchievementLine.Make("bought", L, AchievementStat.WagonsBought,
                    AchievementLine.Coins(25, 500), AchievementLine.Box(250, "box_common", 5)),
                AchievementLine.Make("quest", L, AchievementStat.QuestsCompleted,
                    AchievementLine.Dollars(1, 5), AchievementLine.Box(5, "box_common"), AchievementLine.Box(25, "box_rare")),
                AchievementLine.Make("region", N, AchievementStat.RegionsUnlocked,
                    AchievementLine.Dollars(1, 5), AchievementLine.Dollars(3, 15), AchievementLine.Box(6, "box_epic")),
                AchievementLine.Make("lines", N, AchievementStat.LinesBought,
                    AchievementLine.Coins(10, 300), AchievementLine.Coins(25, 1500), AchievementLine.Dollars(50, 10)),
                AchievementLine.Make("metro", N, AchievementStat.MetrosBuilt,
                    AchievementLine.Dollars(1, 5), AchievementLine.Box(3, "box_rare")),
                AchievementLine.Make("km", T, AchievementStat.DistanceKm,
                    AchievementLine.Dollars(1000, 2), AchievementLine.Dollars(10000, 10), AchievementLine.Box(100000, "box_epic")),
                AchievementLine.Make("assembled", T, AchievementStat.TrainsAssembled,
                    AchievementLine.Coins(1, 200), AchievementLine.Box(5, "box_rare")),
                AchievementLine.Make("fleet", T, AchievementStat.TrainsOwned,
                    AchievementLine.Coins(5, 1000), AchievementLine.Dollars(10, 10)),
                AchievementLine.Make("chapters", S, AchievementStat.ChaptersOpened,
                    AchievementLine.Dollars(2, 5), AchievementLine.Box(4, "box_rare"), AchievementLine.Box(6, "box_epic", 20)),
                AchievementLine.Make("talks", S, AchievementStat.DialoguesSeen,
                    AchievementLine.Coins(1, 300), AchievementLine.Dollars(2, 3)),
            };
        }

        [Header("Ads (черновик: лимиты и награды — уточнить)")]
        [Tooltip("Ежедневная серия: награда за каждый просмотр по порядку; последняя — супербонус")]
        public List<RewardData> adSeriesRewards = new List<RewardData>
        {
            new RewardData { coins = 100 },
            new RewardData { dollars = 2 },
            new RewardData { coins = 200 },
            new RewardData { dollars = 10, boxIds = new List<string> { "box_rare" } },
        };
        [Tooltip("«Посмотри рекламу — получи N $»")]
        [Min(0)] public int adDollarReward = 15;
        [Tooltip("Сколько раз в день можно смотреть рекламу за доллары (вместе с бонусами станций и летящим призом)")]
        [Min(0)] public int adDollarsPerDay = 3;
        [Tooltip("Шанс, что у станции в текущем списке вагонов есть бонус")]
        [Range(0f, 1f)] public float stationBonusChance = 0.2f;
        [Tooltip("Летящий приз: раз во сколько минут игры появляется и сколько секунд висит")]
        [Min(1)] public int flyingPrizeMinutes = 5;
        [Min(1)] public int flyingPrizeSeconds = 20;
        [Tooltip("Доли исходов бонуса: просто монеты / просто доллар / предложение рекламы")]
        [Min(0f)] public float bonusShareCoins = 0.5f;
        [Min(0f)] public float bonusShareDollar = 0.2f;
        [Min(0f)] public float bonusShareAd = 0.3f;
        [Min(0)] public int bonusCoinsMin = 30;
        [Min(0)] public int bonusCoinsMax = 80;
        [Min(0)] public int bonusDollars = 1;

        [Header("Trip side view (только картинка)")]
        [Tooltip("Локации вида сбоку. Выбор: сначала по линии (lineIds), потом по городу назначения участка (cityIds), потом по региону")]
        public List<TripBiome> tripBiomes = DefaultTripBiomes();

        [Tooltip("Облик вокзала и застройки по регионам/городам (вид сбоку)")]
        public List<StationStyle> stationStyles = DefaultStationStyles();

        [Tooltip("Достопримечательности городов: видны за вокзалом в виде сбоку")]
        public List<CityLandmark> cityLandmarks = DefaultCityLandmarks();

        /// <summary>Локации по умолчанию. Публичный — чтобы редактор мог добавить новые в старую базу.</summary>
        public static List<TripBiome> DefaultTripBiomes() => new List<TripBiome>
        {
            new TripBiome { biomeId = "underwater", displayName = "Подводный тоннель", underwater = true, decor = BiomeDecor.Seaweed,
                skyColor = new Color(0.08f, 0.3f, 0.5f), hillsColor = new Color(0.1f, 0.38f, 0.55f),
                groundColor = new Color(0.55f, 0.5f, 0.38f), decorColor = new Color(0.15f, 0.55f, 0.35f),
                // Линии через проливы и моря. Лондон — Париж и Токио — Саппоро — настоящие подводные тоннели
                lineIds = new List<string> { "london-paris", "london-brussels", "manchester-dublin", "edinburgh-reykjavik",
                    "reykjavik-nuuk", "hamburg-copenhagen", "helsinki-tallinn", "seville-casablanca", "naples-tunis",
                    "busan-fukuoka", "tokyo-sapporo", "surabaya-darwin", "singapore-jakarta", "chennai-colombo",
                    "manila-hong_kong", "sydney-auckland", "wellington-christchurch", "miami-havana" } },
            new TripBiome { biomeId = "winter", displayName = "Зима", snow = true, decor = BiomeDecor.Trees,
                skyColor = new Color(0.72f, 0.8f, 0.88f), hillsColor = new Color(0.85f, 0.88f, 0.92f),
                groundColor = new Color(0.93f, 0.95f, 0.98f), decorColor = new Color(0.2f, 0.35f, 0.3f),
                cityIds = new List<string> { "st_petersburg", "moscow", "kazan", "yekaterinburg", "omsk", "novosibirsk",
                    "irkutsk", "yakutsk", "khabarovsk", "reykjavik", "oslo", "stockholm", "helsinki", "anchorage" } },
            new TripBiome { biomeId = "sahara", displayName = "Сахара", decor = BiomeDecor.Dunes,
                skyColor = new Color(0.98f, 0.86f, 0.6f), hillsColor = new Color(0.93f, 0.72f, 0.4f),
                groundColor = new Color(0.95f, 0.8f, 0.52f), decorColor = new Color(0.88f, 0.66f, 0.36f),
                cityIds = new List<string> { "casablanca", "algiers", "tunis", "tripoli", "cairo", "alexandria",
                    "khartoum", "ndjamena", "bamako", "dakar" } },
            new TripBiome { biomeId = "forest", displayName = "Лес", decor = BiomeDecor.Trees,
                regionIds = new List<string> { "europe", "north_america" } },
            new TripBiome { biomeId = "desert", displayName = "Пустыня", decor = BiomeDecor.Cactus,
                skyColor = new Color(0.95f, 0.85f, 0.6f), hillsColor = new Color(0.85f, 0.7f, 0.45f),
                groundColor = new Color(0.9f, 0.78f, 0.5f), decorColor = new Color(0.35f, 0.55f, 0.3f),
                cityIds = new List<string> { "riyadh", "jeddah", "dubai", "muscat", "baghdad", "tehran", "mashhad",
                    "ashgabat", "karachi", "alice_springs", "phoenix", "salt_lake" } },
            new TripBiome { biomeId = "savanna", displayName = "Саванна", decor = BiomeDecor.Acacia,
                skyColor = new Color(0.62f, 0.8f, 0.95f), hillsColor = new Color(0.72f, 0.66f, 0.38f),
                groundColor = new Color(0.82f, 0.72f, 0.4f), decorColor = new Color(0.3f, 0.4f, 0.18f),
                regionIds = new List<string> { "africa" } },
            new TripBiome { biomeId = "steppe", displayName = "Степь и горы", decor = BiomeDecor.Rocks,
                skyColor = new Color(0.6f, 0.75f, 0.9f), hillsColor = new Color(0.55f, 0.55f, 0.6f),
                groundColor = new Color(0.65f, 0.65f, 0.4f), decorColor = new Color(0.45f, 0.42f, 0.4f),
                regionIds = new List<string> { "asia" } },
            new TripBiome { biomeId = "tropics", displayName = "Тропики", decor = BiomeDecor.Palms,
                skyColor = new Color(0.5f, 0.8f, 0.95f), hillsColor = new Color(0.2f, 0.55f, 0.3f),
                groundColor = new Color(0.35f, 0.65f, 0.3f), decorColor = new Color(0.1f, 0.45f, 0.2f),
                regionIds = new List<string> { "south_america", "oceania" } },
        };

        /// <summary>Облик вокзалов по умолчанию (цвета — черновик до арта).</summary>
        public static List<StationStyle> DefaultStationStyles() => new List<StationStyle>
        {
            new StationStyle { styleId = "russian", displayName = "Русский",
                buildingColor = new Color(0.93f, 0.88f, 0.75f), roofColor = new Color(0.25f, 0.5f, 0.38f),
                skylineColor = new Color(0.6f, 0.62f, 0.68f), skylineHeight = new Vector2(70f, 150f),
                cityIds = new List<string> { "st_petersburg", "moscow", "kazan", "volgograd", "rostov", "minsk", "kyiv",
                    "odesa", "yekaterinburg", "omsk", "novosibirsk", "krasnoyarsk", "irkutsk", "yakutsk", "khabarovsk",
                    "vladivostok", "magadan", "almaty", "astana", "tashkent" } },
            new StationStyle { styleId = "oriental", displayName = "Восточный", domedRoof = true,
                buildingColor = new Color(0.92f, 0.82f, 0.62f), roofColor = new Color(0.25f, 0.55f, 0.6f),
                skylineColor = new Color(0.82f, 0.7f, 0.52f), skylineHeight = new Vector2(40f, 90f),
                cityIds = new List<string> { "casablanca", "algiers", "tunis", "tripoli", "cairo", "alexandria", "khartoum",
                    "istanbul", "ankara", "tel_aviv", "amman", "damascus", "baghdad", "riyadh", "jeddah", "dubai", "muscat",
                    "tehran", "mashhad", "ashgabat", "baku", "yerevan", "tbilisi", "kabul", "karachi", "lahore" } },
            new StationStyle { styleId = "latin", displayName = "Латиноамериканский",
                buildingColor = new Color(0.95f, 0.75f, 0.45f), roofColor = new Color(0.75f, 0.35f, 0.22f),
                skylineColor = new Color(0.85f, 0.6f, 0.55f), skylineHeight = new Vector2(40f, 100f),
                cityIds = new List<string> { "havana", "monterrey", "guadalajara", "mexico_city", "guatemala", "panama" },
                regionIds = new List<string> { "south_america" } },
            new StationStyle { styleId = "european", displayName = "Европейский",
                buildingColor = new Color(0.72f, 0.45f, 0.35f), roofColor = new Color(0.45f, 0.22f, 0.18f),
                skylineColor = new Color(0.6f, 0.58f, 0.62f), skylineHeight = new Vector2(55f, 120f),
                regionIds = new List<string> { "europe" } },
            new StationStyle { styleId = "asian", displayName = "Азиатский",
                buildingColor = new Color(0.85f, 0.3f, 0.25f), roofColor = new Color(0.2f, 0.22f, 0.25f),
                skylineColor = new Color(0.55f, 0.6f, 0.7f), skylineHeight = new Vector2(80f, 190f),
                regionIds = new List<string> { "asia" } },
            new StationStyle { styleId = "african", displayName = "Африканский",
                buildingColor = new Color(0.85f, 0.55f, 0.3f), roofColor = new Color(0.55f, 0.35f, 0.2f),
                skylineColor = new Color(0.75f, 0.6f, 0.45f), skylineHeight = new Vector2(35f, 80f),
                regionIds = new List<string> { "africa" } },
            new StationStyle { styleId = "american", displayName = "Американский",
                buildingColor = new Color(0.6f, 0.35f, 0.3f), roofColor = new Color(0.3f, 0.3f, 0.35f),
                skylineColor = new Color(0.5f, 0.58f, 0.7f), skylineHeight = new Vector2(90f, 220f),
                regionIds = new List<string> { "north_america" } },
            new StationStyle { styleId = "oceanian", displayName = "Океанийский",
                buildingColor = new Color(0.95f, 0.92f, 0.85f), roofColor = new Color(0.35f, 0.55f, 0.7f),
                skylineColor = new Color(0.7f, 0.75f, 0.8f), skylineHeight = new Vector2(40f, 110f),
                regionIds = new List<string> { "oceania" } },
        };

        /// <summary>Достопримечательности по умолчанию (первый набор, легко дополнить в инспекторе).</summary>
        public static List<CityLandmark> DefaultCityLandmarks() => new List<CityLandmark>
        {
            Landmark("paris", "Эйфелева башня", LandmarkKind.LatticeTower, new Color(0.45f, 0.38f, 0.32f)),
            Landmark("london", "Часовая башня", LandmarkKind.ClockTower, new Color(0.62f, 0.55f, 0.4f)),
            Landmark("moscow", "Кремлёвские башни", LandmarkKind.KremlinTowers, new Color(0.7f, 0.2f, 0.18f)),
            Landmark("rome", "Колизей", LandmarkKind.Colosseum, new Color(0.8f, 0.7f, 0.55f)),
            Landmark("berlin", "Бранденбургские ворота", LandmarkKind.Gate, new Color(0.78f, 0.72f, 0.6f)),
            Landmark("amsterdam", "Мельницы", LandmarkKind.Windmills, new Color(0.4f, 0.3f, 0.25f)),
            Landmark("athens", "Храм с колоннами", LandmarkKind.Temple, new Color(0.88f, 0.85f, 0.78f)),
            Landmark("istanbul", "Мечеть с минаретами", LandmarkKind.Mosque, new Color(0.6f, 0.6f, 0.65f)),
            Landmark("cairo", "Пирамиды", LandmarkKind.Pyramids, new Color(0.85f, 0.7f, 0.45f)),
            Landmark("cape_town", "Столовая гора", LandmarkKind.TableMountain, new Color(0.45f, 0.45f, 0.5f)),
            Landmark("dubai", "Небоскрёб-игла", LandmarkKind.NeedleTower, new Color(0.65f, 0.72f, 0.8f)),
            Landmark("delhi", "Дворец с куполом", LandmarkKind.DomePalace, new Color(0.92f, 0.9f, 0.86f)),
            Landmark("beijing", "Пагода", LandmarkKind.Pagoda, new Color(0.72f, 0.2f, 0.18f)),
            Landmark("shanghai", "Небоскрёбы", LandmarkKind.Skyscrapers, new Color(0.45f, 0.52f, 0.65f)),
            Landmark("hong_kong", "Небоскрёбы", LandmarkKind.Skyscrapers, new Color(0.4f, 0.48f, 0.6f)),
            Landmark("tokyo", "Гора Фудзи", LandmarkKind.Volcano, new Color(0.45f, 0.5f, 0.65f)),
            Landmark("sydney", "Опера-«паруса»", LandmarkKind.OperaSails, new Color(0.95f, 0.95f, 0.92f)),
            Landmark("new_york", "Статуя Свободы", LandmarkKind.Statue, new Color(0.45f, 0.7f, 0.62f)),
            Landmark("chicago", "Небоскрёбы", LandmarkKind.Skyscrapers, new Color(0.35f, 0.38f, 0.45f)),
            Landmark("san_francisco", "Красный мост", LandmarkKind.RedBridge, new Color(0.8f, 0.3f, 0.2f)),
            Landmark("seattle", "Телебашня", LandmarkKind.TvTower, new Color(0.75f, 0.75f, 0.78f)),
            Landmark("toronto", "Телебашня", LandmarkKind.TvTower, new Color(0.6f, 0.6f, 0.62f)),
            Landmark("mexico_city", "Ступенчатая пирамида", LandmarkKind.StepPyramid, new Color(0.65f, 0.58f, 0.48f)),
            Landmark("rio", "Статуя на горе", LandmarkKind.StatueOnHill, new Color(0.3f, 0.5f, 0.3f)),
        };

        private static CityLandmark Landmark(string cityId, string name, LandmarkKind kind, Color color) =>
            new CityLandmark { cityId = cityId, displayName = name, kind = kind, color = color };

        [Header("Metro (поздняя игра; числа — черновик)")]
        public List<MetroTier> metroTiers = new List<MetroTier>
        {
            new MetroTier { tierId = "mega", displayName = "мегаполис", maxBranches = 6, maxStationsPerBranch = 10, incomeMultiplier = 1.5f },
            new MetroTier { tierId = "big", displayName = "крупный город", maxBranches = 4, maxStationsPerBranch = 7, incomeMultiplier = 1f },
        };
        public List<MetroCity> metroCities = new List<MetroCity>
        {
            new MetroCity("moscow", "mega"),
            new MetroCity("london", "mega"),
            new MetroCity("paris", "mega"),
            new MetroCity("tokyo", "mega"),
            new MetroCity("new_york", "mega"),
            new MetroCity("shanghai", "mega"),
            new MetroCity("beijing", "mega"),
            new MetroCity("seoul", "mega"),
            new MetroCity("berlin", "big"),
            new MetroCity("rome", "big"),
            new MetroCity("madrid", "big"),
            new MetroCity("warsaw", "big"),
            new MetroCity("istanbul", "big"),
            new MetroCity("kyiv", "big"),
            new MetroCity("st_petersburg", "big"),
            new MetroCity("tehran", "big"),
            new MetroCity("karachi", "big"),
            new MetroCity("delhi", "big"),
            new MetroCity("mumbai", "big"),
            new MetroCity("bangkok", "big"),
            new MetroCity("singapore", "big"),
            new MetroCity("jakarta", "big"),
            new MetroCity("hong_kong", "big"),
            new MetroCity("osaka", "big"),
            new MetroCity("toronto", "big"),
            new MetroCity("los_angeles", "big"),
            new MetroCity("chicago", "big"),
            new MetroCity("mexico_city", "big"),
            new MetroCity("cairo", "big"),
            new MetroCity("lagos", "big"),
            new MetroCity("johannesburg", "big"),
            new MetroCity("buenos_aires", "big"),
            new MetroCity("sao_paulo", "big"),
            new MetroCity("rio", "big"),
            new MetroCity("melbourne", "big"),
            new MetroCity("sydney", "big")
        };
        [Tooltip("Первое метро (пакет 5, Ф-10): открывается вместе с механикой metro (глава «Россия и Азия»)")]
        public string metroFirstCityId = "moscow";
        [Tooltip("В остальных городах из списка метро открывается, когда открыто столько глав (материков из Continents). " +
                 "3 = после главы, выбранной следующей после «Россия и Азия»")]
        [Min(1)] public int metroOtherCitiesChapters = 3;
        [Tooltip("Построить метро (первая ветка с одной станцией), монет")]
        [Min(0)] public int metroBuildCoins = 5000;
        [Tooltip("Новая станция = база + шаг × уже открытых станций в этом метро")]
        [Min(0)] public int metroStationBase = 500;
        [Min(0)] public int metroStationStep = 150;
        [Tooltip("Новая ветка = база + шаг × уже открытых веток")]
        [Min(0)] public int metroBranchBase = 3000;
        [Min(0)] public int metroBranchStep = 2000;
        [Tooltip("Доход: при referenceStations станциях метро даёт эту долю от среднего дохода логистики (в час)")]
        [Range(0f, 2f)] public float metroShareOfLogistics = 0.3f;
        [Min(1)] public int metroReferenceStations = 10;
        [Tooltip("Минимальный доход станции в час (пока доходов с логистики почти нет)")]
        [Min(0f)] public float metroMinIncomePerStationHour = 10f;
        [Tooltip("Пока игра закрыта (АФК): доля от обычного дохода метро")]
        [Range(0f, 1f)] public float metroOfflineShare = 0.1f;
        [Tooltip("Сколько часов офлайна максимум копится")]
        [Min(1)] public int metroMaxOfflineHours = 12;
        [Tooltip("Износ поездов метро, % в час (в 2 раза медленнее обычных поездов — закрытая система)")]
        [Min(0f)] public float metroWearPerHour = 1f;
        [Tooltip("ТО метро = (база + k × износ²) × множитель (0.5 — вдвое дешевле обычных поездов)")]
        [Min(0f)] public float metroMaintenanceMultiplier = 0.5f;
        [Tooltip("Выпустить новые поезда метро, когда старые износились до 0%")]
        [Min(0)] public int metroRenewCoins = 2000;

        [Header("Time")]
        [Min(0.01f)]
        [Tooltip("Сколько реальных секунд длится 1 единица времени (дистанция / скорость). " +
                 "2.5 — после плейтеста 08.12: поездки были слишком быстрыми")]
        public float secondsPerTimeUnit = 2.5f;

        /// <summary>
        /// Версия правок баланса, которые сборщик сцены один раз вносит в уже существующую базу
        /// (ParisPrototypeBuilder.ApplyBalanceUpdates). Руками не менять. По умолчанию 0: у старой базы поля нет.
        /// </summary>
        [HideInInspector] public int balanceVersion = 0;

        /// <summary>Место материка в очереди открытия (0 — первый) или -1, если его нет в списке.</summary>
        public int GetContinentIndex(string regionId)
        {
            if (continentOrder == null || regionId == null) return -1;
            for (int i = 0; i < continentOrder.Count; i++)
                if (continentOrder[i] != null && continentOrder[i].regionId == regionId) return i;
            return -1;
        }

        public ContinentStep GetContinentStep(string regionId)
        {
            int i = GetContinentIndex(regionId);
            return i >= 0 ? continentOrder[i] : null;
        }

        public RegionData GetRegion(string regionId)
        {
            foreach (RegionData r in regions)
                if (r != null && r.regionId == regionId) return r;
            return null;
        }

        public QuestTemplate GetQuestTemplate(string templateId)
        {
            foreach (QuestTemplate q in questTemplates)
                if (q != null && q.templateId == templateId) return q;
            return null;
        }

        /// <summary>Локация вида сбоку для города: по городу, потом по региону, иначе «лес» (или первая в списке).</summary>
        public TripBiome GetBiome(CityData city) => GetBiome(null, city);

        /// <summary>
        /// Локация вида сбоку для участка from → to: сначала по самой линии (lineIds), потом по городу to,
        /// потом по его региону, иначе «лес» (или первая в списке).
        /// </summary>
        public TripBiome GetBiome(CityData from, CityData to)
        {
            if (tripBiomes == null || tripBiomes.Count == 0) return null;
            if (from != null && to != null && from != to)
            {
                string ab = from.cityId + "-" + to.cityId;
                string ba = to.cityId + "-" + from.cityId;
                foreach (TripBiome b in tripBiomes)
                    if (b != null && b.lineIds != null && (b.lineIds.Contains(ab) || b.lineIds.Contains(ba))) return b;
            }
            CityData city = to;
            if (city != null)
            {
                foreach (TripBiome b in tripBiomes)
                    if (b != null && b.cityIds != null && b.cityIds.Contains(city.cityId)) return b;
                string regionId = city.region != null ? city.region.regionId : null;
                foreach (TripBiome b in tripBiomes)
                    if (b != null && b.regionIds != null && regionId != null && b.regionIds.Contains(regionId)) return b;
            }
            foreach (TripBiome b in tripBiomes)
                if (b != null && b.biomeId == "forest") return b;
            return tripBiomes[0];
        }

        /// <summary>Облик вокзала города: по городу, потом по региону, иначе «европейский» (или первый в списке).</summary>
        public StationStyle GetStationStyle(CityData city)
        {
            if (stationStyles == null || stationStyles.Count == 0) return null;
            if (city != null)
            {
                foreach (StationStyle s in stationStyles)
                    if (s != null && s.cityIds != null && s.cityIds.Contains(city.cityId)) return s;
                string regionId = city.region != null ? city.region.regionId : null;
                foreach (StationStyle s in stationStyles)
                    if (s != null && s.regionIds != null && regionId != null && s.regionIds.Contains(regionId)) return s;
            }
            foreach (StationStyle s in stationStyles)
                if (s != null && s.styleId == "european") return s;
            return stationStyles[0];
        }

        /// <summary>Достопримечательность города или null, если её нет.</summary>
        public CityLandmark GetLandmark(CityData city)
        {
            if (city == null || cityLandmarks == null) return null;
            foreach (CityLandmark l in cityLandmarks)
                if (l != null && l.cityId == city.cityId) return l;
            return null;
        }

        public MetroTier GetMetroTier(CityData city)
        {
            if (city == null) return null;
            foreach (MetroCity m in metroCities)
            {
                if (m == null || m.cityId != city.cityId) continue;
                foreach (MetroTier t in metroTiers)
                    if (t != null && t.tierId == m.tierId) return t;
            }
            return null;
        }

        public const string MaglevBoxPrefix = "box_maglev_";

        public static string MaglevBoxId(string regionId) => MaglevBoxPrefix + regionId;

        private List<BoxConfig> allBoxes;

        /// <summary>Боксы из списка boxes + маглев-бокс каждого региона (создаются сами, в ассете их нет).</summary>
        public List<BoxConfig> GetAllBoxes()
        {
            if (allBoxes != null) return allBoxes;
            allBoxes = new List<BoxConfig>();
            UnityEngine.Sprite maglevIcon = null;
            foreach (BoxConfig b in boxes)
            {
                if (b == null || string.IsNullOrEmpty(b.boxId)) continue;
                allBoxes.Add(b);
                if (b.rarity == TrainRarity.Maglev && b.icon != null && maglevIcon == null) maglevIcon = b.icon;
            }
            foreach (RegionData r in regions)
            {
                if (r == null || string.IsNullOrEmpty(r.regionId)) continue;
                string id = MaglevBoxId(r.regionId);
                bool exists = false;
                foreach (BoxConfig b in allBoxes)
                    if (b.boxId == id) { exists = true; b.region = r; b.regionId = r.regionId; }
                if (exists) continue;
                allBoxes.Add(new BoxConfig
                {
                    boxId = id, displayName = "Маглев-бокс: " + r.displayName, rarity = TrainRarity.Maglev,
                    priceDollars = maglevBoxPriceDollars, icon = maglevIcon, regionId = r.regionId, region = r
                });
            }
            return allBoxes;
        }

        public BoxConfig GetBox(string boxId)
        {
            if (string.IsNullOrEmpty(boxId)) return null;
            foreach (BoxConfig b in GetAllBoxes())
                if (b.boxId == boxId) return b;
            return null;
        }

        public RegionCampaign GetCampaign(string regionId)
        {
            if (regionCampaigns == null || regionId == null) return null;
            foreach (RegionCampaign c in regionCampaigns)
                if (c != null && c.regionId == regionId) return c;
            return null;
        }

        /// <summary>Все модели поездов этой редкости.</summary>
        public List<TrainData> GetTrainsOfRarity(TrainRarity rarity)
        {
            var result = new List<TrainData>();
            foreach (TrainData t in trains)
                if (t != null && t.rarity == rarity && !string.IsNullOrEmpty(t.trainId)) result.Add(t);
            return result;
        }

        private Dictionary<string, CityData> cityById;
        private Dictionary<string, RouteData> routeById;
        private Dictionary<string, TrainData> trainById;
        private Dictionary<string, WagonData> wagonById;
        private Dictionary<CityData, List<RailwayLineData>> linesByCity;

        private void OnEnable() => ClearCache();
        private void OnValidate() => ClearCache();

        public void ClearCache()
        {
            cityById = null;
            routeById = null;
            trainById = null;
            wagonById = null;
            linesByCity = null;
            allBoxes = null;
        }

        public CityData GetCity(string cityId)
        {
            if (cityById == null) cityById = BuildIndex(cities, c => c.cityId, "City");
            return Find(cityById, cityId);
        }

        public RouteData GetRoute(string routeId)
        {
            if (routeById == null) routeById = BuildIndex(routes, r => r.routeId, "Route");
            return Find(routeById, routeId);
        }

        public TrainData GetTrain(string trainId)
        {
            if (trainById == null) trainById = BuildIndex(trains, t => t.trainId, "Train");
            return Find(trainById, trainId);
        }

        public WagonData GetWagonType(string wagonTypeId)
        {
            if (wagonById == null) wagonById = BuildIndex(wagons, w => w.wagonTypeId, "Wagon");
            return Find(wagonById, wagonTypeId);
        }

        /// <summary>Первый грузовой тип вагона — его покупает игрок, пока типов один.</summary>
        public WagonData DefaultCargoWagon => FirstWagonOfKind(WagonKind.Cargo);

        public WagonData FirstWagonOfKind(WagonKind kind)
        {
            foreach (WagonData w in wagons)
                if (w != null && w.kind == kind) return w;
            return null;
        }

        /// <summary>Линия между двумя городами (направление не важно). null — линии нет.</summary>
        public RailwayLineData FindLine(CityData a, CityData b)
        {
            if (a == null || b == null) return null;
            foreach (RailwayLineData line in GetLines(a))
            {
                if (line.Connects(a, b))
                    return line;
            }
            return null;
        }

        private static readonly List<RailwayLineData> NoLines = new List<RailwayLineData>();

        /// <summary>Все линии, которые выходят из города.</summary>
        public IReadOnlyList<RailwayLineData> GetLines(CityData city)
        {
            if (linesByCity == null)
            {
                linesByCity = new Dictionary<CityData, List<RailwayLineData>>();
                foreach (RailwayLineData line in lines)
                {
                    if (line == null || !line.IsValid) continue;
                    AddLine(line.cityA, line);
                    AddLine(line.cityB, line);
                }
            }
            return city != null && linesByCity.TryGetValue(city, out List<RailwayLineData> list) ? list : NoLines;
        }

        private void AddLine(CityData city, RailwayLineData line)
        {
            if (!linesByCity.TryGetValue(city, out List<RailwayLineData> list))
            {
                list = new List<RailwayLineData>();
                linesByCity.Add(city, list);
            }
            list.Add(line);
        }

        private static T Find<T>(Dictionary<string, T> index, string id) where T : class
        {
            if (string.IsNullOrEmpty(id)) return null;
            return index.TryGetValue(id, out T value) ? value : null;
        }

        private Dictionary<string, T> BuildIndex<T>(List<T> list, System.Func<T, string> getId, string kind)
            where T : Object
        {
            var index = new Dictionary<string, T>();
            foreach (T item in list)
            {
                if (item == null) continue;

                string id = getId(item);
                if (string.IsNullOrEmpty(id))
                {
                    Debug.LogWarning($"[Database] {kind} {item.name}: пустой ID", item);
                    continue;
                }
                if (index.ContainsKey(id))
                {
                    Debug.LogWarning($"[Database] {kind}: ID «{id}» повторяется ({item.name})", item);
                    continue;
                }
                index.Add(id, item);
            }
            return index;
        }
    }
}
