using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration;
using VintageTowns.Integration.Ai;
using VintageTowns.Integration.Entities;

namespace VintageTowns;

/// <summary>
/// Entry point. Wires the game (Integration) to town logic (Core).
/// </summary>
public class VintageTownsModSystem : ModSystem
{
    /// <summary>How often (in-game hours) a loaded town rescans for beds and storage.</summary>
    private const double RescanEveryHours = 1;

    /// <summary>In-game hours with no player near before a town settles the time as "away". Longer than a night's sleep.</summary>
    private const double AwayAfterHours = 24;

    private ICoreServerAPI? sapi;
    private TownsSaveStore? store;

    public TownRegistry Towns { get; } = new();
    public TownsConfig Config { get; private set; } = new();

    /// <summary>Our own walker, used by townspeople when <see cref="TownsConfig.OwnPathfinder"/> is on.</summary>
    public Integration.Walking.TownWalkers? Walkers { get; private set; }
    public Integration.WoundWork? Wounds { get; private set; }
    public Integration.LeaveWork? Leaving { get; private set; }
    public SelfCheck SelfCheck { get; } = new();
    public GameIds GameIds { get; private set; } = new();
    public TownScanner? Scanner { get; private set; }
    public TownBooks? Books { get; private set; }
    public TownFoodStock? FoodStock { get; private set; }
    public TownPlanner? Planner { get; private set; }
    public Reservations Reservations { get; } = new();
    public StallWatch Stalls { get; } = new();
    public TreeFinder? Trees { get; private set; }
    public MarkerService? Markers { get; private set; }
    public FieldPlanner? Fields { get; private set; }
    public AreaHighlighter? Highlighter { get; private set; }
    public NpcBeacons? Beacons { get; private set; }
    public LayoutOverlay? Overlay { get; private set; }
    public GatherFinder? Gathering { get; private set; }
    public DigFinder? Digging { get; private set; }
    public ClutterFinder? Clutter { get; private set; }
    public RoadWork? Roads { get; private set; }
    public IdleCover? Cover { get; private set; }
    public Piles? Piles { get; private set; }
    public Stakes? Stakes { get; private set; }
    public AreaWork? Areas { get; private set; }
    public Integration.StandingWork? Standing { get; private set; }
    public Integration.TalkWork? Talks { get; private set; }
    internal AutoBuild? Builds { get; private set; }
    public SiteWork? SiteWork { get; private set; }
    public ICoreServerAPI? ServerApi => sapi;
    public VintageTowns.Integration.Crafting.CraftOrders CraftOrders { get; } = new();

    /// <summary>Crops farmers don't plant: they need more than a farm plot (pumpkin vines, rice paddies).</summary>
    public static readonly string[] CropsFarmersSkip = { "pumpkin", "rice" };

    /// <summary>Logs AI task decisions. On during dev tests; toggle with /vt debug ai.</summary>
    public bool DebugAi { get; set; } = true;   // on by default so logs are there without toggling (toggle with the debug command)
    public NpcSpawner? Spawner { get; private set; }
    public Integration.FoundingSearch? Founding { get; private set; }

    // Entity and AI task classes must be known on both sides.
    public override void Start(ICoreAPI api)
    {
        TownWindow.Register(api);
        api.RegisterEntity(EntityTownsperson.ClassName, typeof(EntityTownsperson));
        api.RegisterBlockClass(Integration.Blocks.BlockWorkMarker.ClassName, typeof(Integration.Blocks.BlockWorkMarker));
        api.RegisterBlockClass(Integration.Blocks.BlockStall.ClassName, typeof(Integration.Blocks.BlockStall));
        api.RegisterBlockClass(Integration.Blocks.BlockNoticeBoard.ClassName, typeof(Integration.Blocks.BlockNoticeBoard));
        api.RegisterBlockClass(Integration.Blocks.BlockTownShelf.ClassName, typeof(Integration.Blocks.BlockTownShelf));
        api.RegisterItemClass(Integration.Items.ItemSurveyStick.ClassName, typeof(Integration.Items.ItemSurveyStick));
        api.RegisterItemClass(Integration.Items.ItemDeed.ClassName, typeof(Integration.Items.ItemDeed));
        AiTaskRegistry.Register<AiTaskTownEat>(AiTaskTownEat.Code);
        AiTaskRegistry.Register<AiTaskTownFoodRun>(AiTaskTownFoodRun.Code);
        AiTaskRegistry.Register<AiTaskTownSleep>(AiTaskTownSleep.Code);
        AiTaskRegistry.Register<AiTaskTownWoodcutter>(AiTaskTownWoodcutter.Code);
        AiTaskRegistry.Register<AiTaskTownDigger>(AiTaskTownDigger.Code);
        AiTaskRegistry.Register<AiTaskTownFarmer>(AiTaskTownFarmer.Code);
        AiTaskRegistry.Register<AiTaskTownGatherer>(AiTaskTownGatherer.Code);
        AiTaskRegistry.Register<AiTaskTownHunter>(AiTaskTownHunter.Code);
        AiTaskRegistry.Register<AiTaskTownGuard>(AiTaskTownGuard.Code);
        AiTaskRegistry.Register<AiTaskTownBeekeeper>(AiTaskTownBeekeeper.Code);
        AiTaskRegistry.Register<AiTaskTownRescue>(AiTaskTownRescue.Code);
        AiTaskRegistry.Register<AiTaskTownRecover>(AiTaskTownRecover.Code);
        AiTaskRegistry.Register<AiTaskTownFlee>(AiTaskTownFlee.Code);
        AiTaskRegistry.Register<AiTaskTownPotter>(AiTaskTownPotter.Code);
        AiTaskRegistry.Register<AiTaskTownMiner>(AiTaskTownMiner.Code);
        AiTaskRegistry.Register<AiTaskTownSmith>(AiTaskTownSmith.Code);
        AiTaskRegistry.Register<AiTaskTownTailor>(AiTaskTownTailor.Code);
        AiTaskRegistry.Register<AiTaskTownCook>(AiTaskTownCook.Code);
        AiTaskRegistry.Register<AiTaskTownBuilder>(AiTaskTownBuilder.Code);
        AiTaskRegistry.Register<AiTaskTownExplorer>(AiTaskTownExplorer.Code);
        AiTaskRegistry.Register<AiTaskTownTorches>(AiTaskTownTorches.Code);
        AiTaskRegistry.Register<AiTaskTownStroll>(AiTaskTownStroll.Code);
        AiTaskRegistry.Register<AiTaskTownPlay>(AiTaskTownPlay.Code);
    }

    public override void StartClientSide(Vintagestory.API.Client.ICoreClientAPI api) => TownWindow.StartClient(api);

    public override void StartServerSide(ICoreServerAPI api)
    {
        sapi = api;
        store = new TownsSaveStore(api);
        try
        {
            Config = api.LoadModConfig<TownsConfig>("vintagetowns.json") ?? new TownsConfig();
        }
        catch (System.Exception e)
        {
            api.Logger.Error("[VintageTowns] vintagetowns.json is invalid, using defaults: {0}", e.Message);
            Config = new TownsConfig();
        }
        VintageTowns.Core.WorkAreas.MarkerReach = System.Math.Clamp(Config.MarkerReach, 32, 1000);
        if (Config.WalkSpeedFactor == 1.25) Config.WalkSpeedFactor = 2.0;   // the old default, raised in decision 442
        api.StoreModConfig(Config, "vintagetowns.json");

        api.Event.SaveGameLoaded += () => Towns.Load(store.Load());
        api.Event.GameWorldSave += () => store.Save(Towns.Data);

        // Blocks, items and entity types are only all registered once the game is about to run.
        api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
        {
            var spawn = api.World.DefaultSpawnPosition.AsBlockPos;
            VintageTowns.Core.Data.BlockCoord.MapOffsetX = spawn.X;
            VintageTowns.Core.Data.BlockCoord.MapOffsetZ = spawn.Z;
            GameIds = GameIds.Load(api);
            Scanner = new TownScanner(api, GameIds);
            Books = new TownBooks(api, Config);
            FoodStock = new TownFoodStock(api.World, Books, Config);
            Books.AddChecks(SelfCheck);
            Planner = new TownPlanner(api, this);
            Spawner = new NpcSpawner(api, Towns);
            Trees = new TreeFinder(api, GameIds, Reservations);
            Markers = new MarkerService(api, Towns, town => Trees.Invalidate(town));
            var areas = Areas = new AreaWork(api, town => Trees.Invalidate(town));
            api.Event.RegisterGameTickListener(_ => { if (Config.PlanWorkAreas) foreach (var town in Towns.Towns) { areas.Run(town); areas.PlanQuarry(town); areas.PlanSpoilYard(town); Integration.BeeWork.Plan(api.World, town, areas.Planned(town)); } }, 20_000);
            Fields = new FieldPlanner(api, Reservations, CropsFarmersSkip);
            if (Config.FreeFillDirt)
            {
                Fields.FreeFill = api.World.GetBlock(new AssetLocation(Config.FreeFillBlock));
                if (Fields.FreeFill == null) api.Logger.Warning("[VintageTowns] FreeFillBlock {0} not found; free filling is off", Config.FreeFillBlock);
            }
            Walkers = new Integration.Walking.TownWalkers(api, GameIds) { };
            Walkers.Fell = (who, from, foot) => Integration.LedgeWork.Fell(api, this, who, from, foot);
            var rescue = new Integration.RescueWork(api, this);
            Walkers.NoWay = rescue.Suspect;
            Highlighter = new AreaHighlighter(api, Towns);
            Beacons = new NpcBeacons(api);
            Overlay = new LayoutOverlay(api);
            Gathering = new GatherFinder(api, GameIds, Reservations);
            Digging = new DigFinder(api.World, Reservations);
            Clutter = new ClutterFinder(api, GameIds, Reservations);
            Roads = new RoadWork(api, GameIds, Reservations);
            Cover = new IdleCover(this);
            Piles = new Piles(api);
            Books.EarthWanted = SiteNeedsEarth;
            Books.DigWork = town => Piles.WantsRaw(town, "game:soil") || Roads.HasWork(town) || SiteNeedsEarth(town);
            Stakes = new Stakes(api);
            SiteWork = new SiteWork(api, Reservations);
            SiteWork.Trees = Trees;
            if (Trees != null)
            {
                if (Roads != null) Roads.Trees = Trees;
                // What stands where a building goes comes first, then what stands on the roads
                Trees.InTheWay = t => SiteWork.TreesInTheWay(t) is { Count: > 0 } site ? site : Roads?.TreesInTheWay(t) ?? new();
            }
            api.Event.RegisterGameTickListener(_ => Highlighter.Tick(), 1000);
            api.Event.RegisterGameTickListener(_ => Beacons.Tick(), 500);

            SelfCheck.AddGameIdChecks(api, GameIds);
            SelfCheck.AddRecipeChecks(api, "build:recipes", "Building recipes (earth, hay, thatch, door, bed)",
                "game:packeddirt", "game:rammed-light-plain", "game:hay-normal-ud", "game:drygrass",
                "game:slantedroofing-thatch-east-free", "game:slantedroofingridge-thatch-ns-free",
                "game:door-crude", "game:bed-hay-head-north");
            SelfCheck.Add("crafting", "Crafting recipes: every product and ingredient exists", () =>
            {
                var problems = new System.Collections.Generic.List<string>();
                foreach (var r in VintageTowns.Core.Crafting.Recipes.All.Concat(VintageTowns.Core.Crafting.Recipes.All.SelectMany(VintageTowns.Core.Bootstrap.InStone)))
                {
                    var loc = new AssetLocation(r.Code);
                    if (r.IsItem ? api.World.GetItem(loc) == null : api.World.GetBlock(loc) == null) problems.Add($"{r.Id}: no {r.Code}");
                    foreach (var ing in r.Inputs)
                        if (!ing.Patterns.Any(p => api.World.SearchBlocks(new AssetLocation(p)).Length > 0 || api.World.SearchItems(new AssetLocation(p)).Length > 0))
                            problems.Add($"{r.Id}: nothing matches {string.Join("|", ing.Patterns)}");
                }
                return problems.Count == 0 ? null : string.Join("; ", problems);
            });
            SelfCheck.Add("townsperson", "Townsperson entity types", () =>
                api.World.GetEntityType(new AssetLocation("vintagetowns:townsperson-male")) != null
                && api.World.GetEntityType(new AssetLocation("vintagetowns:townsperson-female")) != null
                && api.World.GetEntityType(new AssetLocation("vintagetowns:townschild-male")) != null
                && api.World.GetEntityType(new AssetLocation("vintagetowns:townschild-female")) != null
                    ? null : "vintagetowns:townsperson-* not loaded");
            SelfCheck.Add("townsperson", "Villager outfit config", () =>
                api.Assets.Exists(new AssetLocation("game:config/villageraccessories-male.json"))
                    ? null : "game:config/villageraccessories-male.json missing");
            SelfCheck.Add("woodcutter", "Axe tree logic (ItemAxe.FindTree)", () =>
                typeof(ItemAxe).GetMethod("FindTree") != null
                && System.Linq.Enumerable.Any(api.World.Items, i => i is ItemAxe)
                    ? null : "ItemAxe.FindTree or axe items missing");
            SelfCheck.Add("woodcutter", "Sapling and tree seed codes", () =>
                api.World.GetBlock(new AssetLocation("game:sapling-oak-free")) != null
                && api.World.GetItem(new AssetLocation("game:treeseed-oak")) != null
                    ? null : "game:sapling-oak-free or game:treeseed-oak missing");
            SelfCheck.Add("farmer", "Farmland, crops, seeds and hoes", () =>
                api.World.GetBlock(new AssetLocation("game:farmland-dry-medium")) is Vintagestory.GameContent.BlockFarmland
                && api.World.GetBlock(new AssetLocation("game:crop-spelt-1")) is Vintagestory.GameContent.BlockCrop { CropProps: not null }
                && api.World.GetItem(new AssetLocation("game:seeds-spelt")) != null
                && System.Linq.Enumerable.Any(api.World.Items, i => i.Tool == EnumTool.Hoe)
                    ? null : "farmland/crop/seed/hoe codes changed");
            SelfCheck.Add("farmer", "Watering cans and fertiliser", () =>
                System.Linq.Enumerable.Any(api.World.Blocks, b => b is Vintagestory.GameContent.BlockWateringCan)
                && api.World.GetItem(new AssetLocation("game:compost"))?.Attributes?["fertilizerProps"].Exists == true
                    ? null : "watering can block or compost fertilizerProps changed");
            SelfCheck.Add("gatherer", "Berry bushes can be harvested (IHarvestable)", () =>
                typeof(Vintagestory.GameContent.IHarvestable).IsAssignableFrom(typeof(Vintagestory.GameContent.BEBehaviorFruitingBush))
                    ? null : "berry bush harvest interface changed");
            SelfCheck.Add("markers", "Digging marker block", () =>
                api.World.GetBlock(new AssetLocation("vintagetowns:workmarker-digging")) is Integration.Blocks.BlockWorkMarker
                    ? null : "vintagetowns:workmarker-digging missing or wrong class");
            SelfCheck.Add("markers", "Gathering marker block", () =>
                api.World.GetBlock(new AssetLocation("vintagetowns:workmarker-gathering")) is Integration.Blocks.BlockWorkMarker
                    ? null : "vintagetowns:workmarker-gathering missing or wrong class");
            SelfCheck.Add("markers", "Farm marker block", () =>
                api.World.GetBlock(new AssetLocation("vintagetowns:workmarker-farm")) is Integration.Blocks.BlockWorkMarker
                    ? null : "vintagetowns:workmarker-farm missing or wrong class");
            SelfCheck.Add("markers", "Forestry marker block", () =>
                api.World.GetBlock(new AssetLocation("vintagetowns:workmarker-forestry")) is Integration.Blocks.BlockWorkMarker
                    ? null : "vintagetowns:workmarker-forestry missing or wrong class");
            SelfCheck.Run(api.Logger);

            DevTest.StartIfRequested(api, this);
        });

        Core.Sleep.SleepDecline.StayShare = System.Math.Clamp(Config.StayerShare, 0, 1);
        api.Event.RegisterGameTickListener(_ => RescanLoadedTowns(), 10_000);
        api.Event.RegisterGameTickListener(_ => LabelPeople(), 2_000);
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) Discards.Run(api, town); }, 3_000);
        // Coats stay on after a reload
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) { Wardrobe.Dress(api.World, town); Integration.ArmourWork.Refresh(api.World, town); } }, 20_000);
        api.Event.RegisterGameTickListener(MoveUnwatched, 33);
        api.Event.RegisterGameTickListener(_ => WakeTowns(), 2_000);
        // Which towns each player has been to, and how they stood then
        api.Event.RegisterGameTickListener(_ =>
        {
            int day = (int)api.World.Calendar.TotalDays;
            foreach (var player in api.World.AllOnlinePlayers)
            {
                if (player.Entity?.Pos is not { } at) continue;
                foreach (var town in Towns.Towns)
                    if (System.Math.Abs(town.Center.X - at.X) <= Core.Sightings.Near && System.Math.Abs(town.Center.Z - at.Z) <= Core.Sightings.Near)
                        Core.Sightings.Note(town, player.PlayerUID, day);
            }
        }, 10_000);
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Towns.Towns.ToList()) Integration.LibraryWork.Run(api, town); }, 10_000);
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Towns.Towns.Where(t => t.Outcasts != null).ToList()) Integration.OutcastWork.Gather(api, this, town); }, 5_000);
        // A fallen town only wears, fills its graveyard and waits for settlers, whenever its land happens to be in
        api.Event.RegisterGameTickListener(_ =>
        {
            foreach (var town in Towns.Towns.Where(t => t.Sleep == null && t.Fallen != 0).ToList())
            {
                Integration.RuinWork.Run(api, this, town);
                if (Areas != null) Integration.GraveWork.Run(api, town, () => Areas.Planned(town));
            }
        }, 5_000);
        // Towns run on their own: their land stays loaded with nobody near (decision 422)
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) { StorageStacks.Refresh(api.World, town); Integration.SpoilWork.Refresh(api.World, town); CellarWork.Refresh(api.World, town); CellarWork.Close(api, town); CellarWork.Furnish(api, town); Integration.YardWork.MoveIn(api.World, town); Integration.CraftHouse.MoveIn(api.World, town); Integration.HouseStores.Furnish(api, town); ShedWork.Furnish(api, town); SiteWork?.CheckRepairs(town); SignWork.Run(api, town, SiteWork); if (Areas != null) Integration.GraveWork.Run(api, town, () => Areas.Planned(town)); Integration.BedChests.Furnish(api, town); Piles?.Follow(town); if (Digging != null) PitWork.Run(api.World, town, Digging, Fields); } }, 5_000);
        Wounds = new Integration.WoundWork(api, this);
        Leaving = new Integration.LeaveWork(api, this);
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) Wounds.Tick(town); }, 1_000);
        api.Event.RegisterGameTickListener(_ => Wounds.Follow(), 100);
        var keeper = new TownKeeper(api);
        Founding = new Integration.FoundingSearch(api, this, keeper);
        _ = new Integration.WorldTowns(api, this);
        var sleeping = new Integration.SleepWork(api, this);
        api.Event.RegisterGameTickListener(_ => sleeping.Run(), 5_000);
        api.Event.RegisterGameTickListener(_ => { Core.Neighbours.Share(Towns.Towns); foreach (var town in Awake) Integration.BuiltUp.Run(api, this, town); }, 5_000);
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) Gathering?.SetReach(town, System.Math.Clamp(Config.SupplyReach, 80, 384)); NoteWhereabouts(); if (Config.KeepTownsLoaded) keeper.Run(Towns.Towns.Where(t => t.Sleep is null && t.Fallen == 0 || t.Sleep is { Waking: true } or { Staking: true })); }, 5_000);
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) Gathering?.Survey(town, Config.FoundingSurvey); }, 500);

        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) WatchSite(town); }, 30_000);

        var builds = Builds = new AutoBuild(api, this);
        api.Event.RegisterGameTickListener(_ => { if (Config.AutoBuild) foreach (var town in Awake) builds.Run(town); }, 60_000);

        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) { Integration.NewcomerWork.Run(api, this, town); Integration.ChestMaker.Founding(api, town); Integration.FoundingHouse.Run(api, this, town); Integration.BagWork.Run(api, town); Integration.RackWork.Run(api, town); Integration.WellWork.Run(api, this, town); Integration.FamilyWork.Run(api, this, town); Integration.QuernWork.Place(api.World, town); Integration.KitchenHouse.MoveIn(api.World, town); Integration.FireShelter.Run(api.World, town); Integration.ToolUpgrade.Run(api.World, town); Integration.PenWork.Run(api, this, town); Integration.MarketWork.Place(api.World, town); Integration.NoticeWork.Place(api.World, town); Integration.MemberWork.Run(api, town); Integration.OutcastWork.Run(api, this, town); } }, 30_000);
        Integration.MarketWork.StartServer(api);
        Integration.NoticeWork.StartServer(api);
        Standing = new Integration.StandingWork(api, this);
        Talks = new Integration.TalkWork(api, this);
        Integration.LibraryWork.StartServer(api);
        api.Event.OnEntityLoaded += Integration.PenWork.Keep;
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) Integration.TileWork.Run(api, this, town); }, 60_000);
        api.Event.RegisterGameTickListener(_ => { foreach (var town in Awake) Integration.MasonryWork.Run(api, this, town); }, 60_000);

        Commands.Register(api, this);
    }

    /// <summary>
    /// The game only moves creatures that are near a player: farther off they still decide to walk but their bodies stay put, and
    /// they were taken for stuck. Towns run with nobody near (decision 422), so those people are moved here instead.
    /// </summary>
    /// <summary>The towns living for real just now: the sleeping ones are only sums (decision 663).</summary>
    private System.Collections.Generic.IEnumerable<Core.Data.TownData> Awake => Towns.Towns.Where(t => t.Sleep == null && t.Fallen == 0);

    private void MoveUnwatched(float dt)
    {
        if (sapi == null || !Config.KeepTownsLoaded) return;
        const float Step = 1f / 30f;
        int steps = System.Math.Clamp((int)System.Math.Round(dt / Step), 1, 4);
        foreach (var entity in sapi.World.LoadedEntities.Values.ToArray())
        {
            if (entity is not EntityTownsperson { Alive: true, IsTracked: 0 } person || Asleep(person.TownId)) continue;
            if (person.SidedProperties.Behaviors.OfType<Vintagestory.API.Common.Entities.IPhysicsTickable>().FirstOrDefault() is not { } body) continue;
            for (int i = 0; i < steps; i++) body.OnPhysicsTick(Step);
            body.AfterPhysicsTick(steps * Step);
        }
    }

    public bool Asleep(string townId) => Towns.Towns.FirstOrDefault(t => t.Id == townId)?.Sleep != null;

    /// <summary>Someone trying the same thing over and over (decision 591), for the log and the town's history.</summary>
    public void Repeated(Core.Data.TownData town, string what) => Stalled(town, what);

    /// <summary>A complaint from someone at work; a long-kept one goes in the town's history (decision 547).</summary>
    public void Complaint(Core.Data.TownData town, string who, string job, string reason)
    {
        if (sapi == null || !Stalls.Report(town.Id, who, job, reason, sapi.World.Calendar.TotalHours)) return;
        Stalled(town, $"{who} ({job}) has been held for hours: {StallWatch.Plain(reason)}");
    }

    private void Stalled(Core.Data.TownData town, string what)
    {
        if (sapi == null) return;
        TownRegistry.Record(town, sapi.World.Calendar.TotalDays, $"Stalled: {what}.");
        sapi.Logger.Notification("[VintageTowns] {0} stalled: {1}", town.Name, what);
    }

    private void WatchSite(Core.Data.TownData town)
    {
        if (sapi == null || SiteWork == null) return;
        if (town.Site is not { } site || !SiteWork.HasWork(town)) { Stalls.Moved(town.Id); return; }
        var floor = SiteWork.Remaining(town).cells;
        var (walls, doors, _, _) = SiteWork.Shell(town);
        var (roof, beds) = SiteWork.Top(town);
        string at = $"{site.Building} {site.Area.X} {site.Area.Z} {floor.Count} {walls.Count} {doors.Count} {roof.Count} {beds.Count}";
        if (Stalls.Progress(town.Id, site.Building, at, sapi.World.Calendar.TotalHours))
            Stalled(town, $"the {site.Building} has not moved for a day (floor {floor.Count}, walls {walls.Count}, doors {doors.Count}, roof {roof.Count}, beds {beds.Count} still to do)");
    }

    /// <summary>Roof pieces and beds still to put up, once the floor, walls and doors are done; none before then.</summary>
    public (int roof, int beds) SiteTop(Core.Data.TownData town)
    {
        if (sapi == null || town.Site == null || SiteWork == null || SiteWork.Remaining(town).cells.Count > 0) return default;
        var (walls, doors, _, _) = SiteWork.Shell(town);
        if (walls.Count > 0 || doors.Count > 0) return default;
        var (roof, beds) = SiteWork.Top(town);
        return (roof.Count, beds.Count);
    }

    /// <summary>Makings of roof and beds, counted in dry grass, in the town's stores and in <paramref name="bag"/>.</summary>
    private int GrassHeld(Core.Data.TownData town, System.Collections.Generic.IEnumerable<Vintagestory.API.Common.ItemSlot>? bag = null)
    {
        static int Of(Vintagestory.API.Common.ItemSlot slot) => slot.Itemstack?.Collectible?.Code is { Domain: "game" } c
            ? slot.StackSize * (c.Path is "drygrass" or "thatch" ? 1 : c.Path.StartsWith("hay-") ? 8 : c.Path.StartsWith("slantedroofing") ? 4 : c.Path.StartsWith("bed-hay-") ? 24 : 0) : 0;
        int held = bag?.Sum(Of) ?? 0;
        foreach (var at in town.Holdings)
            if (Integration.TownStorage.Inventory(sapi!.World, at) is { } inv)
                held += inv.Sum(Of);
        return held;
    }

    /// <summary>Whether a standing shell waits for more thatch or dry grass than the town has, for its roof or beds.</summary>
    public bool SiteNeedsGrass(Core.Data.TownData town)
    {
        var (roof, beds) = SiteTop(town);
        int wanted = roof * 4 + beds * 24;   // in dry grass or thatch: 4 a roof piece, 24 a hay bed
        return wanted > 0 && GrassHeld(town) < wanted;
    }

    /// <summary>Whether this is a builder who finishes a roof though food is short of the building rule (decision 551).</summary>
    public bool Roofer(Core.Data.TownData town, Core.Data.NpcData npc) =>
        SiteWork?.IsBuilder(town, npc) == true && Core.Planning.Helping.KeepThatching(town.FoodDaysNow, SiteTop(town) != default);

    private readonly System.Collections.Generic.Dictionary<string, long> cutting = new();

    /// <summary>Whether a builder has nothing to make the next roof pieces or bed of, and is to go and cut it.</summary>
    public bool BuilderCuts(Core.Data.TownData town, Core.Data.NpcData npc)
    {
        var (roof, beds) = SiteTop(town);
        if (roof + beds == 0) { cutting.Remove(npc.Id); return false; }
        var bag = (sapi!.World.GetEntityById(npc.EntityId) as Integration.Entities.EntityTownsperson)?.Carry;
        int batch = roof > 0 ? 16 : 24, held = GrassHeld(town, bag);
        long now = sapi.World.ElapsedMilliseconds;
        // After ten minutes of it, what there is gets used
        bool was = cutting.TryGetValue(npc.Id, out long since) && (now - since < 10 * 60_000 || held < batch);
        bool cut = Core.Planning.Helping.CutForRoof(was, held, roof * 4 + beds * 24, batch);
        if (!cut) cutting.Remove(npc.Id);
        else if (!was) cutting[npc.Id] = now;
        return cut;
    }

    /// <summary>Whether a floor, or walls there are no planks for, wait for more earth than the town has stored.</summary>
    private bool SiteNeedsEarth(Core.Data.TownData town)
    {
        if (sapi == null || town.Site == null || SiteWork == null) return false;
        var floor = SiteWork.Remaining(town).cells;
        int cells = floor.Sum(c => c.Earth);
        bool walls = floor.Count == 0;
        if (walls) cells = SiteWork.Shell(town).walls.Count;
        if (cells == 0) return false;
        int held = 0;
        foreach (var at in town.Holdings)
            if (Integration.TownStorage.Inventory(sapi.World, at) is { } inv)
                foreach (var slot in inv)
                    if (slot.Itemstack?.Collectible?.Code is { Domain: "game" } c && (c.Path.StartsWith("soil-") || c.Path == "packeddirt" || walls && (c.Path.StartsWith("rammed-") || c.Path.StartsWith("plank-")))) held += slot.StackSize;
        return held < cells;
    }

    /// <summary>Who is out of town and where, so the land under them stays loaded.</summary>
    private void NoteWhereabouts()
    {
        if (sapi == null) return;
        foreach (var entity in sapi.World.LoadedEntities.Values)
        {
            if (entity is not EntityTownsperson person || Towns.FindNpc(person.TownId, person.NpcId) is not { } m) continue;
            bool out_ = System.Math.Max(System.Math.Abs(person.Pos.X - m.town.Center.X), System.Math.Abs(person.Pos.Z - m.town.Center.Z)) > 64;
            m.npc.OutX = out_ ? (int)person.Pos.X : 0;
            m.npc.OutZ = out_ ? (int)person.Pos.Z : 0;
        }
    }

    /// <summary>Each townsperson's name tag carries their job (decision 440), so it can be read by looking at them.</summary>
    private void LabelPeople()
    {
        if (sapi == null) return;
        foreach (var entity in sapi.World.LoadedEntities.Values)
        {
            if (entity is not EntityTownsperson person || Towns.FindNpc(person.TownId, person.NpcId) is not { } m) continue;
            var tag = person.GetBehavior<EntityBehaviorNameTag>();
            string called = Core.Couples.FullName(m.npc);
            string label = m.npc.Child ? $"{called} (child)" : m.npc.Job == Jobs.None ? called : $"{called} ({m.npc.Job})";
            if (m.town.LeaderId == m.npc.Id) label += ", leader";
            if (Core.Wounds.State(m.npc, sapi.World.Calendar.TotalHours, sapi.World.Calendar.TotalDays) is { } hurt) label += ": " + hurt;
            if (tag != null && tag.DisplayName != label) tag.SetName(label);
        }
    }

    /// <summary>Called by a townsperson that just died, so the town knows.</summary>
    public void OnTownspersonDied(EntityTownsperson who)
    {
        Reservations.ReleaseAll(who.NpcId);
        Integration.OutcastWork.Died(this, who);
        if (sapi != null && Towns.FindNpc(who.TownId, who.NpcId) is { } m)
        {
            if (TownRegistry.RemoveDead(m.town, m.npc, sapi.World.Calendar.TotalDays))
            {
                m.town.LastLossDay = sapi.World.Calendar.TotalDays;
                if (Config.PlannerAssignsJobs) Morale.Grieve(m.town, m.npc.Name, sapi.World.Calendar.TotalDays);
            }
        }
    }

    /// <summary>
    /// Notes which towns have a player near. A town that's been alone for a day or more first eats what
    /// it needed from its stores, so nobody makes up for lost meals one item at a time.
    /// </summary>
    private void WakeTowns()
    {
        if (sapi == null || Scanner == null) return;
        double now = sapi.World.Calendar.TotalHours;
        foreach (var town in Towns.Towns)
        {
            if (town.Sleep != null || !Scanner.IsLoaded(town) || !(Config.KeepTownsLoaded || PlayerNear(town))) continue;   // a town held loaded is awake
            double away = now - town.LastAwakeTotalHours;
            if (town.LastAwakeTotalHours > 0 && away > AwayAfterHours
                && !TownFood.CatchUp(sapi.World, town, away / 24, Config)) continue;     // try again once its storage has loaded
            town.LastAwakeTotalHours = now;
        }
    }

    /// <summary>
    /// True while a town's time away hasn't been settled yet. Its people mustn't eat until it has:
    /// hunger is capped at two days, so a meal first would eat up to two days' food on top of the catch-up.
    /// </summary>
    public bool AwaitingCatchUp(TownData town) =>
        sapi != null && town.LastAwakeTotalHours > 0 && sapi.World.Calendar.TotalHours - town.LastAwakeTotalHours > AwayAfterHours;

    private bool PlayerNear(TownData town)
    {
        double range = GlobalConstants.DefaultSimulationRange;
        return sapi!.World.AllOnlinePlayers.Any(p => p.Entity?.Pos is { } pos
            && (pos.X - town.Center.X) * (pos.X - town.Center.X) + (pos.Z - town.Center.Z) * (pos.Z - town.Center.Z) <= range * range);
    }

    private void RescanLoadedTowns()
    {
        if (sapi == null || Scanner == null) return;
        double now = sapi.World.Calendar.TotalHours;
        foreach (var town in Towns.Towns)
        {
            if (now - town.LastScanTotalHours < RescanEveryHours) continue;
            if (!Scanner.Scan(town)) continue;
            Markers?.Validate(town);
            Books?.Update(town);
            Planner?.Run(town);
        }
    }
}
