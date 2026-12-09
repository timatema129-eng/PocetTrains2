using System;
using System.Collections.Generic;
using UnityEngine;
using TrainManager.Data;
using TrainManager.Localization;

namespace TrainManager.Core
{
    /// <summary>Одна ступень карточки достижения: цель, награда, ID для сохранения.</summary>
    public class AchievementStep
    {
        public string id;
        public long target;
        public RewardData reward;
        public AchievementCard card;
    }

    /// <summary>Карточка в окне достижений: одно достижение со ступенями (10 → 100 → 1000) или чудо света.</summary>
    public class AchievementCard
    {
        public string id;
        public AchievementGroup group;
        public List<AchievementStep> steps = new List<AchievementStep>();
        public AchievementLine line;
        /// <summary>Чудо света: город достопримечательности.</summary>
        public CityLandmark landmark;
        /// <summary>Коллекция «все чудеса материка»: регион.</summary>
        public string regionId;
        public bool IsLandmark => landmark != null;
    }

    /// <summary>
    /// Достижения (пакет 6, Ф-6/7/8). Карточки со ступенями из GameDatabase.achievementLines и «Чудеса мира»
    /// из GameDatabase.cityLandmarks (каждая достопримечательность + коллекции по материкам).
    /// Ступень достигнута → событие AchievementReady (баннер), награда — кнопкой «Забрать» (Claim).
    /// ID ступени = lineId_target; у старых достижений ID те же, полученные раньше считаются забранными.
    /// Создаётся после стартовой сети, чтобы стартовый регион и бесплатные линии не считались.
    /// </summary>
    public class AchievementService
    {
        private readonly GameState state;
        private readonly GameDatabase db;
        private readonly GameEvents events;
        private readonly RewardService rewards;
        private readonly List<AchievementCard> cards = new List<AchievementCard>();
        private bool silent;

        public AchievementService(GameState state, GameDatabase db, GameEvents events, RewardService rewards)
        {
            this.state = state;
            this.db = db;
            this.events = events;
            this.rewards = rewards;
            if (state.stats == null) state.stats = new PlayerStats();
            if (state.claimedAchievementIds == null) state.claimedAchievementIds = new List<string>();
            if (state.notifiedAchievementIds == null) state.notifiedAchievementIds = new List<string>();
            if (state.visitedLandmarkCityIds == null) state.visitedLandmarkCityIds = new List<string>();

            // Старое сохранение: регионы уже открывались до появления счётчиков
            state.stats.regionsUnlocked = Math.Max(state.stats.regionsUnlocked, state.unlockedRegionIds.Count - 1);

            BuildCards();

            events.RegionUnlocked += r => { state.stats.regionsUnlocked++; CheckAll(); };
            events.LineBought += l => { state.stats.linesBought++; CheckAll(); };
            events.WagonBought += w => { state.stats.wagonsBought++; CheckAll(); };
            events.WagonDelivered += (w, c, income) =>
            {
                state.stats.wagonsDelivered++;
                state.stats.coinsEarned += Math.Max(0, income);
                CheckAll();
            };
            events.TrainAssembled += t => { state.stats.trainsAssembled++; CheckAll(); };
            events.TrainDeparted += (t, trip) => { state.stats.distanceKm += TripKm(trip); CheckAll(); };
            events.TrainReachedStop += (t, city, isFinal) => OnReachedCity(city);
            events.QuestsChanged += CheckAll;
            events.MetroChanged += id => CheckAll();

            // Старое сохранение: всё, что уже достигнуто, — без баннеров (награды ждут во вкладках)
            silent = state.achievementsVersion < 1;
            CheckAll();
            silent = false;
            state.achievementsVersion = 1;
        }

        public IReadOnlyList<AchievementCard> Cards => cards;

        // ================= Карточки =================

        private void BuildCards()
        {
            cards.Clear();
            if (db.achievementLines != null)
                foreach (AchievementLine line in db.achievementLines)
                {
                    if (line == null || string.IsNullOrEmpty(line.lineId) || line.tiers == null) continue;
                    var card = new AchievementCard { id = line.lineId, group = line.group, line = line };
                    var tiers = new List<AchievementTier>(line.tiers);
                    tiers.Sort((a, b) => a.target.CompareTo(b.target));
                    foreach (AchievementTier t in tiers)
                        if (t != null)
                            card.steps.Add(new AchievementStep { id = line.lineId + "_" + t.target, target = t.target, reward = t.reward, card = card });
                    if (card.steps.Count > 0) cards.Add(card);
                }

            // Чудеса мира: каждая достопримечательность — карточка, награды по кругу; коллекция — по материку
            if (db.cityLandmarks == null) return;
            var perRegion = new Dictionary<string, int>();
            var regionOrder = new List<string>();
            int index = 0;
            foreach (CityLandmark l in db.cityLandmarks)
            {
                CityData city = l != null ? db.GetCity(l.cityId) : null;
                if (city == null) continue;
                var card = new AchievementCard { id = "landmark_" + l.cityId, group = AchievementGroup.World, landmark = l };
                card.steps.Add(new AchievementStep { id = card.id, target = 1, reward = LandmarkReward(index++), card = card });
                cards.Add(card);

                string regionId = city.region != null ? city.region.regionId : "";
                if (string.IsNullOrEmpty(regionId)) continue;
                if (!perRegion.ContainsKey(regionId)) { perRegion[regionId] = 0; regionOrder.Add(regionId); }
                perRegion[regionId]++;
            }
            foreach (string regionId in regionOrder)
            {
                if (perRegion[regionId] < 2) continue; // коллекция из одного чуда не нужна
                var card = new AchievementCard { id = "wonders_" + regionId, group = AchievementGroup.World, regionId = regionId };
                card.steps.Add(new AchievementStep
                {
                    id = card.id, target = perRegion[regionId], card = card,
                    reward = new RewardData { dollars = db.landmarkCollectionDollars, boxIds = new List<string> { "box_epic" } }
                });
                cards.Add(card);
            }
        }

        private RewardData LandmarkReward(int index)
        {
            switch (index % 3)
            {
                case 0: return new RewardData { coins = db.landmarkRewardCoins };
                case 1: return new RewardData { dollars = db.landmarkRewardDollars };
                default: return new RewardData { boxIds = new List<string> { "box_common" } };
            }
        }

        // ================= Прогресс =================

        public long GetValue(AchievementCard card)
        {
            if (card == null) return 0;
            if (card.landmark != null) return state.visitedLandmarkCityIds.Contains(card.landmark.cityId) ? 1 : 0;
            if (!string.IsNullOrEmpty(card.regionId))
            {
                int n = 0;
                foreach (string cityId in state.visitedLandmarkCityIds)
                {
                    CityData c = db.GetCity(cityId);
                    if (c != null && c.region != null && c.region.regionId == card.regionId) n++;
                }
                return n;
            }
            return card.line != null ? GetValue(card.line.stat) : 0;
        }

        public long GetValue(AchievementStat stat)
        {
            PlayerStats s = state.stats;
            switch (stat)
            {
                case AchievementStat.RegionsUnlocked: return s.regionsUnlocked;
                case AchievementStat.LinesBought: return s.linesBought;
                case AchievementStat.WagonsDelivered: return s.wagonsDelivered;
                case AchievementStat.TrainsAssembled: return s.trainsAssembled;
                case AchievementStat.DistanceKm: return (long)s.distanceKm;
                case AchievementStat.QuestsCompleted: return s.questsCompleted;
                case AchievementStat.CoinsEarned: return s.coinsEarned;
                case AchievementStat.WagonsBought: return s.wagonsBought;
                case AchievementStat.MetrosBuilt: return state.metros != null ? state.metros.Count : 0;
                case AchievementStat.TrainsOwned: return state.trains.Count;
                case AchievementStat.ChaptersOpened: return OpenedChapters();
                case AchievementStat.DialoguesSeen: return state.seenDialogues != null ? state.seenDialogues.Count : 0;
                default: return 0;
            }
        }

        private int OpenedChapters()
        {
            int n = 0;
            if (db.continentOrder != null)
                foreach (ContinentStep step in db.continentOrder)
                    if (step != null && state.unlockedRegionIds.Contains(step.regionId)) n++;
            return n;
        }

        public bool IsClaimed(AchievementStep step) => step != null && state.claimedAchievementIds.Contains(step.id);

        public bool IsReached(AchievementStep step) => step != null && GetValue(step.card) >= step.target;

        public bool IsReady(AchievementStep step) => IsReached(step) && !IsClaimed(step);

        /// <summary>Текущая ступень карточки: первая не забранная; все забраны — null.</summary>
        public AchievementStep CurrentStep(AchievementCard card)
        {
            if (card == null) return null;
            foreach (AchievementStep s in card.steps)
                if (!IsClaimed(s)) return s;
            return null;
        }

        public int ClaimedSteps(AchievementCard card)
        {
            int n = 0;
            foreach (AchievementStep s in card.steps) if (IsClaimed(s)) n++;
            return n;
        }

        /// <summary>Сколько наград ждут кнопки «Забрать» (всего или в группе).</summary>
        public int ReadyCount(AchievementGroup? group = null)
        {
            int n = 0;
            foreach (AchievementCard c in cards)
            {
                if (group.HasValue && c.group != group.Value) continue;
                foreach (AchievementStep s in c.steps) if (IsReady(s)) n++;
            }
            return n;
        }

        public string DescribeReward(AchievementStep step) => rewards.Describe(step != null ? step.reward : null);

        // ================= Названия =================

        public string GetName(AchievementCard card)
        {
            if (card == null) return "";
            if (card.landmark != null) return Loc.Name("landmark." + card.landmark.cityId, card.landmark.displayName);
            if (!string.IsNullOrEmpty(card.regionId))
            {
                RegionData r = db.GetRegion(card.regionId);
                return Loc.T("ach.wonders", r != null ? r.Name : card.regionId);
            }
            return Loc.T("ach." + card.id);
        }

        public string GetDescription(AchievementCard card, AchievementStep step)
        {
            if (card == null) return "";
            if (card.landmark != null)
            {
                CityData city = db.GetCity(card.landmark.cityId);
                return Loc.T("ach.landmark.desc", city != null ? city.Name : card.landmark.cityId);
            }
            if (!string.IsNullOrEmpty(card.regionId))
                return Loc.T("ach.wonders.desc", step != null ? step.target : 0);
            return Loc.T("ach." + card.id + ".desc", FormatNumber(step != null ? step.target : 0));
        }

        public static string FormatNumber(long value) =>
            value.ToString("#,0", System.Globalization.CultureInfo.InvariantCulture).Replace(',', ' ');

        // ================= Получение =================

        private bool checking;

        public void CheckAll()
        {
            if (checking) return; // награда может вызвать события — без повторного входа
            checking = true;
            try
            {
                foreach (AchievementCard card in cards)
                {
                    long value = GetValue(card);
                    foreach (AchievementStep s in card.steps)
                    {
                        if (value < s.target) break; // ступени по возрастанию
                        if (IsClaimed(s) || state.notifiedAchievementIds.Contains(s.id)) continue;
                        state.notifiedAchievementIds.Add(s.id);
                        Debug.Log($"[Achievement] Достигнуто: {GetName(card)} ({s.id})");
                        if (!silent) events.RaiseAchievementReady(s);
                    }
                }
            }
            finally
            {
                checking = false;
            }
        }

        /// <summary>Кнопка «Забрать»: выдать награду ступени.</summary>
        public bool Claim(AchievementStep step)
        {
            if (!IsReady(step)) return false;
            state.claimedAchievementIds.Add(step.id);
            rewards.Grant(step.reward, $"достижение «{GetName(step.card)}»");
            Debug.Log($"[Achievement] Награда забрана: {step.id}");
            events.RaiseAchievementClaimed(step);
            CheckAll();
            return true;
        }

        private void OnReachedCity(CityData city)
        {
            if (city == null || db.GetLandmark(city) == null) return;
            if (state.visitedLandmarkCityIds.Contains(city.cityId)) return;
            state.visitedLandmarkCityIds.Add(city.cityId);
            CheckAll();
        }

        /// <summary>DEV: засчитать следующую ступень первой незавершённой карточки (проверка баннера и очереди).</summary>
        public void DevReachNext()
        {
            foreach (AchievementCard card in cards)
            {
                if (card.landmark == null) continue;
                if (state.visitedLandmarkCityIds.Contains(card.landmark.cityId)) continue;
                state.visitedLandmarkCityIds.Add(card.landmark.cityId);
                CheckAll();
                return;
            }
        }

        private float TripKm(TripState trip)
        {
            if (trip == null || !trip.IsActive) return 0f;
            float km = 0f;
            for (int i = 1; i < trip.stopIds.Count; i++)
            {
                RailwayLineData line = db.FindLine(db.GetCity(trip.stopIds[i - 1]), db.GetCity(trip.stopIds[i]));
                if (line != null) km += line.distance;
            }
            return km;
        }
    }
}
