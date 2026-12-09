using System.Collections.Generic;
using System.Text;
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
    /// Окно станции города. Открывается нажатием на станцию (через MapInteraction).
    /// Показывает: поезда в городе с переключателем ◀ ▶, состав выбранного поезда (отцепить),
    /// склад станции (прицепить, расширить за доллары), список вагонов на покупку, кнопку «Маршрут».
    /// Дороги здесь только счётчиком: всё про дорогу — в окне дороги (LineWindow), по нажатию на линию.
    /// </summary>
    public class StationWindow : MonoBehaviour
    {
        public GameRoot root;
        public TrainSelection selection;
        public RoutePlanner planner;

        [Header("UI")]
        public TMP_Text titleText;
        public Button closeButton;
        public Button prevTrainButton;
        public Button nextTrainButton;
        public TMP_Text trainLabel;
        public Button routeButton;
        public Button expandButton;
        public TMP_Text expandLabel;
        public Button refuelButton;
        public TMP_Text refuelLabel;
        public RectTransform listContainer;
        public ListRow rowTemplate;
        [Tooltip("Окно метро (для крупных городов)")]
        public MetroWindow metroWindow;
        [Tooltip("Окно-сообщение (подарок станции)")]
        public AdPrompt prompt;

        public CityData City { get; private set; }
        public bool IsOpen => gameObject.activeSelf;

        private readonly List<ListRow> rows = new List<ListRow>();
        private ListRow offersHeader;
        private string signature;
        private float nextRefresh;

        private void Awake()
        {
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (prevTrainButton != null) prevTrainButton.onClick.AddListener(() => SwitchTrain(-1));
            if (nextTrainButton != null) nextTrainButton.onClick.AddListener(() => SwitchTrain(+1));
            if (routeButton != null) routeButton.onClick.AddListener(StartRoute);
            if (expandButton != null) expandButton.onClick.AddListener(Expand);
            if (refuelButton != null) refuelButton.onClick.AddListener(() => root.Fuel.TryRefuel(TrainHere()));
        }

        public void Open(CityData city)
        {
            if (city == null) return;

            City = city;
            signature = null;
            gameObject.SetActive(true);

            // Если выбранный поезд не здесь — выбрать первый поезд этого города
            List<TrainInstance> here = TrainsHere();
            TrainInstance selected = selection != null ? selection.Selected : null;
            if (selection != null && here.Count > 0 && (selected == null || !here.Contains(selected)))
                selection.Select(here[0]);
        }

        public void Close()
        {
            gameObject.SetActive(false);
        }

        /// <summary>Поезда, которые стоят в этом городе.</summary>
        public List<TrainInstance> TrainsHere()
        {
            var result = new List<TrainInstance>();
            if (root == null || !root.IsReady || City == null) return result;

            foreach (TrainInstance t in root.State.trains)
                if (!t.IsMoving && t.currentCityId == City.cityId) result.Add(t);
            return result;
        }

        /// <summary>Выбранный поезд, если он стоит в этом городе; иначе null.</summary>
        private TrainInstance TrainHere()
        {
            TrainInstance selected = selection != null ? selection.Selected : null;
            return selected != null && !selected.IsMoving && City != null && selected.currentCityId == City.cityId
                ? selected : null;
        }

        private void SwitchTrain(int step)
        {
            List<TrainInstance> here = TrainsHere();
            if (here.Count == 0) return;

            int index = here.IndexOf(TrainHere());
            index = index < 0 ? 0 : (index + step + here.Count) % here.Count;
            selection.Select(here[index]);
        }

        private void StartRoute()
        {
            TrainInstance train = TrainHere();
            if (train == null || planner == null) return;

            Close();
            planner.Begin(train);
        }

        /// <summary>
        /// Строки депо: «Снять в депо» для поезда, который стоит здесь; список поездов в депо с кнопками
        /// «Поставить сюда» и «Заменить» (новый забирает ветку стоящего здесь поезда).
        /// </summary>
        private void AddDepotRows(TrainInstance train)
        {
            if (train != null)
            {
                ListRow remove = AddRow(Loc.T("depot.remove_hint"), Loc.T("depot.remove"),
                    () => root.Depot.TryRemove(TrainHere()));
                if (remove.button != null) remove.button.interactable = root.Depot.CanRemove(train, out _);
            }

            List<TrainInstance> depot = root.Depot.GetDepotTrains();
            if (depot.Count == 0 || !root.Network.IsCityAccessible(City)) return;

            long price = root.Depot.GetPlacePrice();
            AddRow(Loc.T("depot.header", depot.Count));
            CityData here = City;
            foreach (TrainInstance d in depot)
            {
                string id = d.instanceId;
                TrainData model = root.Trains.GetModel(d);
                ListRow row = AddRow("  " + Loc.T("common.quoted", root.Trains.GetDisplayName(d)) + " · " +
                                     TrainStats.Describe(d, model),
                    Loc.T("depot.place", price), () =>
                    {
                        TrainInstance placed = root.State.FindTrain(id);
                        if (root.Depot.TryPlace(placed, here) && selection != null) selection.Select(placed);
                    });
                if (row.button != null) row.button.interactable = root.Depot.CanPlace(d, here, out _);
                if (train != null)
                {
                    row.SetSecond(Loc.T("depot.swap", price), () =>
                    {
                        TrainInstance incoming = root.State.FindTrain(id);
                        if (root.Depot.TrySwap(TrainHere(), incoming) && selection != null) selection.Select(incoming);
                    });
                    if (row.button2 != null) row.button2.interactable = root.Depot.CanSwap(train, d, out _);
                }
            }
        }

        private void Expand()
        {
            if (City != null) root.Wagons.TryExpandStation(City);
        }

        private void Update()
        {
            if (root == null || !root.IsReady || City == null) return;

            string sig = BuildSignature();
            if (sig != signature)
            {
                signature = sig;
                Rebuild();
            }

            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.5f;
                RefreshLive();
            }
        }

        /// <summary>Строка, которая меняется, когда меняется содержимое окна — тогда список пересобирается.</summary>
        private string BuildSignature()
        {
            var sb = new StringBuilder();
            sb.Append(Loc.Current).Append('|').Append(City.cityId).Append('|');
            sb.Append(root.Depot.GetDepotTrains().Count).Append(':').Append(root.State.depotPlacements).Append('|'); // депо
            TrainInstance train = TrainHere();
            sb.Append(train != null ? train.instanceId : "-").Append('|');
            if (train != null) sb.Append(string.Join(",", train.wagonIds)).Append('|');
            if (train != null) sb.Append(Mathf.FloorToInt(train.condition)).Append(':').Append(train.breakdown).Append(':').Append(root.Parts.Scrap).Append('|');
            foreach (WagonInstance w in root.Wagons.GetStationWagons(City.cityId)) sb.Append(w.instanceId).Append(',');
            sb.Append('|').Append(root.Wagons.GetStationCapacity(City.cityId));
            sb.Append('|').Append(root.Wagons.CurrentOfferPeriod); // бонус станции
            foreach (WagonOffer o in root.Wagons.GetOffers(City)) sb.Append(o.key).Append(',');
            sb.Append('|').Append(TrainsHere().Count);
            sb.Append('|').Append(root.Wallet.Coins); // доступность служебных вагонов зависит от денег
            foreach (QuestInstance q in root.Quests.GetQuestsIn(City.cityId)) sb.Append('|').Append(q.questId).Append(':').Append(q.progress);
            if (root.Quests.GetQuestsIn(City.cityId).Count > 0)
                sb.Append('|').Append(Mathf.FloorToInt(Time.unscaledTime / 60f)); // раз в минуту обновить таймер задания
            foreach (BoxDrop d in root.BoxDrops.GetDropsIn(City.cityId)) sb.Append("|drop").Append(d.dropId).Append(':').Append(d.progress);
            if (root.BoxDrops.GetDropsIn(City.cityId).Count > 0)
                sb.Append('|').Append(Mathf.FloorToInt(Time.unscaledTime / 60f)); // раз в минуту обновить срок бокса
            sb.Append('|').Append(root.Ads.GetStationBonus(City));
            sb.Append('|').Append(root.State.unlockedRegionIds.Count).Append('|').Append(root.State.ownedLineIds.Count);
            return sb.ToString();
        }

        private void Rebuild()
        {
            foreach (ListRow r in rows)
                if (r != null) Destroy(r.gameObject);
            rows.Clear();
            offersHeader = null;

            if (titleText != null) titleText.text = Loc.T("station.title", City.Name);

            TrainInstance train = TrainHere();

            // ---- Регион ----
            if (!root.Network.IsCityAccessible(City))
            {
                RegionData region = City.region;
                ContinentStep step = root.Database.GetContinentStep(region.regionId);
                string info = Loc.T("station.region_locked", region.Name);
                if (step != null && !string.IsNullOrEmpty(step.RewardText)) info += "\n" + Loc.T("station.region_gives", step.RewardText);
                RegionData blocker = root.Network.GetOrderBlocker(region);
                if (blocker != null) info += "\n<color=#ff8080>" + Loc.T("region.open_first", blocker.Name) + "</color>";
                else if (!root.Network.CanUnlockRegion(region, out string why) && why == Loc.T("region.story_locked"))
                    info += $"\n<color=#ff8080>{why}</color>";
                ListRow regionRow = AddRow(info, Loc.T("station.unlock", region.priceCoins),
                    () => root.Network.TryUnlockRegion(region));
                regionRow.region = region;
            }

            // ---- Метро (только крупные города) ----
            if (root.Metro.CanHaveMetro(City))
            {
                MetroState metro = root.Metro.Get(City);
                CityData metroCity = City;
                AddRow(metro != null
                        ? Loc.T("station.metro_row", root.Metro.TotalStations(metro), (long)metro.pendingCoins)
                        : Loc.T("station.metro_can_build"),
                    Loc.T("station.metro_button"), () => { if (metroWindow != null) metroWindow.Open(metroCity); });
            }

            // ---- Задания в этом городе ----
            foreach (QuestInstance q in root.Quests.GetQuestsIn(City.cityId))
            {
                int s = Mathf.CeilToInt(root.Quests.GetSecondsLeft(q));
                AddRow("<color=#ffd24a><b>" + Loc.T("station.quest") + "</b></color> " + root.Quests.Describe(q) + "\n  " +
                       Loc.T("quests.time_left", $"{s / 3600}:{s / 60 % 60:00}", root.Quests.DescribeReward(q)));
            }

            // ---- Бокс в этом городе: привези вагоны, чтобы забрать ----
            foreach (BoxDrop d in root.BoxDrops.GetDropsIn(City.cityId))
            {
                ListRow dropRow = AddRow("<color=#7fd0ff><b>" + Loc.T("station.box_drop") + "</b></color> " + root.BoxDrops.Describe(d));
                BoxConfig box = root.BoxDrops.GetBox(d);
                if (box != null) dropRow.SetIcon(box.icon);
            }

            // ---- Состав выбранного поезда ----
            if (train != null)
            {
                AddRow(Loc.T("station.consist", root.Wagons.GetTrainUsedSlots(train), root.Wagons.GetTrainCapacity(train)));
                List<WagonInstance> cargo = root.Wagons.GetTrainWagons(train);
                if (cargo.Count == 0) AddRow("  " + Loc.T("station.empty"));
                foreach (WagonInstance w in cargo)
                {
                    WagonInstance captured = w;
                    ListRow detachRow = AddRow($"  {DescribeWagon(w)}", Loc.T("station.detach"), () => root.Wagons.TryDetach(TrainHere(), captured));
                    detachRow.wagon = w;
                    detachRow.action = "detach";
                }
            }

            // ---- Состояние поезда ----
            if (train != null)
            {
                ListRow cond = AddRow(Loc.T("station.condition", train.condition, MaintenanceService.Describe(train.breakdown),
                                          root.Maintenance.GetBreakdownChance(train) * 100f),
                    Loc.T("common.service_price", root.Maintenance.GetMaintenancePrice(train)), () => root.Maintenance.TryMaintain(TrainHere()));
                cond.action = "maintain";
                if (train.breakdown != BreakdownState.None)
                {
                    string hint = train.breakdown == BreakdownState.Light
                        ? "  " + Loc.T("station.light_hint")
                        : "  " + Loc.T("station.broken_hint");
                    ListRow repair = AddRow(hint, Loc.T("station.repair", root.Maintenance.GetRepairCoins(train)),
                        () => root.Maintenance.TryRepair(TrainHere(), false));
                    repair.action = "repair";
                    repair.SetSecond(Loc.T("station.repair_scrap", root.Maintenance.GetRepairScrap(train)),
                        () => root.Maintenance.TryRepair(TrainHere(), true));
                }
            }

            // ---- Депо: снять поезд, поставить из депо сюда, заменить ----
            AddDepotRows(train);

            // ---- Служебные вагоны ----
            if (train != null)
            {
                TrainData model = root.Trains.GetModel(train);
                AddRow(Loc.T("station.service_header",
                    root.Fuel.CountWagons(train, WagonKind.Fuel), model != null ? model.maxFuelWagons : 0,
                    root.Fuel.CountWagons(train, WagonKind.Engine), model != null ? model.maxExtraEngines : 0));
                AddServiceRow(WagonKind.Fuel, train, model != null ? Loc.T("station.fuel_wagon_effect", model.fuelPerFuelWagon) : "");
                AddServiceRow(WagonKind.Engine, train, model != null ? Loc.T("station.engine_effect", model.wagonsPerExtraEngine) : "");
            }

            // ---- Склад станции ----
            AddRow(Loc.T("station.storage", root.Wagons.GetStationUsedSlots(City.cityId), root.Wagons.GetStationCapacity(City.cityId)));
            List<WagonInstance> stored = root.Wagons.GetStationWagons(City.cityId);
            if (stored.Count == 0) AddRow("  " + Loc.T("station.empty"));
            foreach (WagonInstance w in stored)
            {
                WagonInstance captured = w;
                ListRow storedRow = AddRow($"  {DescribeWagon(w)}", train != null ? Loc.T("station.attach") : null,
                    () => root.Wagons.TryAttach(TrainHere(), captured));
                storedRow.wagon = w;
                storedRow.action = "attach";
                storedRow.SetSecond(Loc.T("station.sell", root.Wagons.GetSellPrice(w)), () => root.Wagons.TrySell(captured));
            }

            // ---- Дороги ----
            // Покупка дорог, пути, цвет и ток — в окне дороги: оно открывается нажатием на линию на карте
            int ownedRoads = 0, roads = 0;
            foreach (RailwayLineData line in root.Database.GetLines(City))
            {
                roads++;
                if (root.Network.IsLineOwned(line)) ownedRoads++;
            }
            AddRow(Loc.T("station.roads", ownedRoads, roads));

            // ---- Покупка ----
            offersHeader = AddRow(Loc.T("station.offers"));
            CityData bonusCity = City;
            switch (root.Ads.GetStationBonus(City))
            {
                case BonusKind.Coins:
                case BonusKind.Dollar:
                    AddRow("  <color=#ffd24a>" + Loc.T("station.gift") + "</color>", Loc.T("common.collect"), () => ClaimBonus(bonusCity));
                    break;
                case BonusKind.AdOffer:
                    AddRow("  <color=#ffd24a>" + Loc.T("ad.offer", root.Database.adDollarReward) + "</color>", Loc.T("ad.watch"),
                        () => root.Ads.ClaimStationBonus(bonusCity));
                    break;
            }
            List<WagonOffer> offers = root.Wagons.GetOffers(City);
            if (offers.Count == 0) AddRow("  " + Loc.T("station.sold_out"));
            foreach (WagonOffer offer in offers)
            {
                WagonOffer captured = offer;
                string badge = offer.forDollars
                    ? "<color=#7ee07e>" + Loc.T("offer.dollar") + "</color>"
                    : offer.onLine
                        ? "<color=#8fd0ff>" + Loc.T("offer.on_line") + "</color>"
                        : "<color=#c0a080>" + Loc.T("offer.off_line") + "</color>";
                string price = offer.forDollars ? offer.priceDollars + " $" : offer.price.ToString();
                string income = offer.forDollars ? offer.incomeDollars + " $" : offer.income.ToString();
                string profit = offer.forDollars ? offer.Profit + " $" : offer.Profit.ToString();
                AddRow("  " + badge + " " + Loc.T("station.offer2", offer.destination.Name, offer.distanceKm, income, profit),
                    Loc.T("common.buy_price", price), () => root.Wagons.TryBuy(captured, TrainHere())).action = "offer";
            }

            RefreshLive();
        }

        /// <summary>То, что меняется часто: подписи, таймер, доступность кнопок.</summary>
        private void RefreshLive()
        {
            List<TrainInstance> here = TrainsHere();
            TrainInstance train = TrainHere();

            if (trainLabel != null)
            {
                trainLabel.text = train != null
                    ? $"<color={root.Branches.GetColorHex(train)}>■</color> " +
                      Loc.T("station.train_label", here.IndexOf(train) + 1, here.Count, root.Trains.GetDisplayName(train), train.instanceId)
                    : Loc.T("station.no_trains");
            }
            if (prevTrainButton != null) prevTrainButton.interactable = here.Count > 1;
            if (nextTrainButton != null) nextTrainButton.interactable = here.Count > 1;
            if (routeButton != null) routeButton.interactable = train != null;

            if (refuelButton != null)
            {
                float amount = 0f;
                long price = 0;
                if (train != null) root.Fuel.GetRefuelQuote(train, out amount, out price);
                refuelButton.interactable = train != null && amount > 0.01f && root.Wallet.CanAfford(Currency.Coins, 1);
                if (refuelLabel != null)
                    refuelLabel.text = train != null
                        ? Loc.T("station.refuel", train.fuel, root.Fuel.GetCapacity(train), price)
                        : Loc.T("station.refuel_none");
            }

            long expandPrice = root.Wagons.GetExpandPrice(City.cityId);
            if (expandLabel != null) expandLabel.text = Loc.T("station.expand", root.Database.stationExpandSlots, expandPrice);
            if (expandButton != null) expandButton.interactable = root.Wallet.CanAfford(Currency.Dollars, expandPrice);

            if (offersHeader != null)
            {
                int s = Mathf.CeilToInt(root.Wagons.SecondsToNextOffer(City));
                offersHeader.Set(Loc.T("station.offers") + "  " + Loc.T("station.offers_next", $"{s / 60}:{s % 60:00}"));
            }

            // Доступность кнопок «Купить» и «Прицепить»
            List<WagonOffer> offers = root.Wagons.GetOffers(City);
            int offerIndex = 0;
            foreach (ListRow row in rows)
            {
                if (row == null || row.button == null || !row.button.gameObject.activeSelf || row.buttonLabel == null) continue;

                if (row.action == "maintain")
                {
                    row.button.interactable = root.Maintenance.CanMaintain(train, out _);
                    continue;
                }
                if (row.action == "repair")
                {
                    row.button.interactable = root.Maintenance.CanRepair(train, false, out _);
                    if (row.button2 != null) row.button2.interactable = root.Maintenance.CanRepair(train, true, out _);
                    continue;
                }
                if (row.action == "offer" && offerIndex < offers.Count)
                    row.button.interactable = root.Wagons.CanBuy(offers[offerIndex++], train, out _);
                else if (row.action == "attach" && row.wagon != null)
                    row.button.interactable = root.Wagons.CanTrainTake(train, root.Wagons.GetWagonType(row.wagon), City.cityId, out _);
                else if (row.action == "detach" && row.wagon != null)
                    row.button.interactable = root.Wagons.GetStationUsedSlots(City.cityId) <
                                              root.Wagons.GetStationCapacity(City.cityId) &&
                                              root.Wagons.CanDetach(train, row.wagon, out _);
                else if (row.serviceType != null)
                    row.button.interactable = root.Wagons.CanBuyService(row.serviceType, train, out _);
                else if (row.region != null)
                    row.button.interactable = root.Network.CanUnlockRegion(row.region, out _);
            }
        }

        private void ClaimBonus(CityData city)
        {
            long before = root.Wallet.Coins, beforeD = root.Wallet.Dollars;
            root.Ads.ClaimStationBonus(city);
            if (prompt != null)
            {
                long dc = root.Wallet.Coins - before, dd = root.Wallet.Dollars - beforeD;
                prompt.Info(dd > 0 ? Loc.T("station.gift_dollars", dd) : Loc.T("station.gift_coins", dc));
            }
        }

        private ListRow AddRow(string text, string buttonText = null, UnityEngine.Events.UnityAction onClick = null)
        {
            ListRow row = Instantiate(rowTemplate, listContainer);
            row.gameObject.SetActive(true);
            row.Set(text, buttonText, onClick);
            rows.Add(row);
            return row;
        }

        private void AddServiceRow(WagonKind kind, TrainInstance train, string effect)
        {
            WagonData type = root.Database.FirstWagonOfKind(kind);
            if (type == null) return;

            ListRow row = AddRow($"  {type.Name}: {effect}", Loc.T("common.buy_price", type.fixedPriceCoins),
                () => root.Wagons.TryBuyService(type, TrainHere()));
            row.serviceType = type;
        }

        private string DescribeWagon(WagonInstance w)
        {
            WagonData type = root.Wagons.GetWagonType(w);
            if (type != null && type.kind != WagonKind.Cargo) return type.Name;
            return Loc.T("station.wagon", CityName(w.destinationCityId), w.incomeCoins);
        }

        private string CityName(string cityId)
        {
            CityData c = root.Database.GetCity(cityId);
            return c != null ? c.Name : cityId;
        }
    }
}
