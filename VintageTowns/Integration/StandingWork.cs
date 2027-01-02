using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Notices what players do to a town (docs/STANDING.md sections 2 and 3): goods put into and taken out of its storage, its blocks
/// broken, its people struck. The rules are in Core/Standing.
/// </summary>
public sealed class StandingWork
{
    private const string StruckBy = "vintagetownsStruckBy", StruckAt = "vintagetownsStruckAt";
    private const double Near = 8, GoneBlocks = 200;

    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;

    /// <summary>A player who has a piece of town storage to hand, and what each side held when last looked.</summary>
    private sealed class Visit
    {
        public IServerPlayer Player = null!;
        public TownData Town = null!;
        public BlockCoord At;
        public Dictionary<string, int> Box = new(), Person = new();
        public long Until;
    }

    private readonly Dictionary<(string, BlockCoord), Visit> visits = new();
    private readonly Dictionary<(string, string), long> struck = new();

    public StandingWork(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        this.api = api;
        this.mod = mod;
        api.Event.CanUseBlock += Using;
        api.Event.BreakBlock += Breaking;
        api.Event.DidPlaceBlock += Placed;
        api.Event.RegisterGameTickListener(_ => Settle(), 500);
        api.Event.RegisterGameTickListener(_ => Judge(), 5_000);
    }

    private double Hours => api.World.Calendar.TotalHours;
    private double Day => api.World.Calendar.TotalDays;
    private static Vec3d Middle(BlockCoord c) => new(c.X + 0.5, c.Y + 0.5, c.Z + 0.5);

    private TownData? Near200(int x, int z) => mod.Towns.Towns
        .Where(t => Math.Abs(t.Center.X - x) < GoneBlocks && Math.Abs(t.Center.Z - z) < GoneBlocks)
        .OrderBy(t => Math.Abs(t.Center.X - x) + Math.Abs(t.Center.Z - z)).FirstOrDefault();

    /// <summary>Runs something that may change what a town thinks of a player, and tells them if its word for them changed.</summary>
    private void Weigh(TownData town, string uid, Action change)
    {
        string was = Standing.Word(Standing.Of(town, uid));
        change();
        string now = Standing.Word(Standing.Of(town, uid));
        if (now != was && api.World.PlayerByUid(uid) is IServerPlayer player)
            player.SendMessage(GlobalConstants.GeneralChatGroup, $"{town.Name} now counts you as {now}.", EnumChatType.Notification);
    }

    private double NeedFor(TownData town, string code, Dictionary<string, int> held)
    {
        if (Market.Of(code) is not { } good) return 0.5;
        return Standing.Need(NoticeBoard.Held(held, good), good.Keep, good.Food, MarketWork.FoodShort(town));
    }

    /// <summary>A lot bought or sold at the stall.</summary>
    public void Traded(TownData town, IServerPlayer player, string path, int count, bool sold)
    {
        double need = sold ? NeedFor(town, path, MarketWork.Held(api.World, town)) : 0.5;
        Weigh(town, player.PlayerUID, () => Standing.Earn(town, player.PlayerUID, Deed.Trade, Standing.Worth(path, count), need, Day, mod.Config.StandingSpeed));
    }

    /// <summary>A request on the notice board filled.</summary>
    public void Filled(TownData town, IServerPlayer player, string path, int count, double need) =>
        Weigh(town, player.PlayerUID, () => Standing.Earn(town, player.PlayerUID, Deed.Quest, Standing.Worth(path, count), need, Day, mod.Config.StandingSpeed));

    // ---- Storage ----

    private bool Using(IServerPlayer player, BlockSelection sel)
    {
        var pos = sel.Position;
        var at = new BlockCoord(pos.X, pos.InternalY, pos.Z);
        if (mod.Towns.Towns.FirstOrDefault(t => t.Holdings.Contains(at)) is not { } town) return true;
        var key = (player.PlayerUID, at);
        if (!visits.TryGetValue(key, out var visit))
            visits[key] = visit = new Visit { Player = player, Town = town, At = at, Box = Boxed(at), Person = Carried(player, at) };
        visit.Until = api.World.ElapsedMilliseconds + 60_000;
        return true;
    }

    private static void Add(Dictionary<string, int> into, ItemStack? stack)
    {
        if (stack?.Collectible?.Code is not { } code) return;
        var key = code.ToShortString();
        into[key] = into.GetValueOrDefault(key) + stack.StackSize;
    }

    private Dictionary<string, int> Boxed(BlockCoord at)
    {
        var held = new Dictionary<string, int>();
        if (TownStorage.Inventory(api.World, at) is { } inv) foreach (var slot in inv) Add(held, slot.Itemstack);
        return held;
    }

    /// <summary>Everything the player has about them, and what they have just thrown down by the box.</summary>
    private Dictionary<string, int> Carried(IServerPlayer player, BlockCoord at)
    {
        var held = new Dictionary<string, int>();
        foreach (var name in new[] { GlobalConstants.hotBarInvClassName, GlobalConstants.backpackInvClassName, GlobalConstants.mousecursorInvClassName,
            GlobalConstants.craftingInvClassName, GlobalConstants.characterInvClassName })
            if (player.InventoryManager.GetOwnInventory(name) is { } inv) foreach (var slot in inv) Add(held, slot.Itemstack);
        foreach (var e in api.World.GetEntitiesAround(Middle(at), 6, 4, e => e is EntityItem item && item.ByPlayerUid == player.PlayerUID))
            Add(held, ((EntityItem)e).Itemstack);
        return held;
    }

    /// <summary>What passed between a player and the box since last looked: only what one side lost and the other gained counts.</summary>
    private void Settle()
    {
        foreach (var (key, visit) in visits.ToList())
        {
            var box = Boxed(visit.At);
            bool there = visit.Player.Entity != null && visit.Player.ConnectionState == EnumClientState.Playing;
            var person = there ? Carried(visit.Player, visit.At) : visit.Person;
            foreach (var code in box.Keys.Union(visit.Box.Keys).ToList())
            {
                int boxGain = box.GetValueOrDefault(code) - visit.Box.GetValueOrDefault(code);
                int personGain = person.GetValueOrDefault(code) - visit.Person.GetValueOrDefault(code);
                var town = visit.Town;
                string uid = visit.Player.PlayerUID;
                if (boxGain > 0 && personGain < 0)
                {
                    int given = Math.Min(boxGain, -personGain);
                    var held = MarketWork.Held(api.World, town);
                    var good = Market.Of(code);
                    if (good != null) held[code] = Math.Max(0, held.GetValueOrDefault(code) - given);
                    double need = NeedFor(town, code, held);
                    Weigh(town, uid, () => Standing.Give(town, uid, code, given, need, good?.Food == true && MarketWork.FoodShort(town), Hours, Day, mod.Config.StandingSpeed));
                }
                else if (boxGain < 0 && personGain > 0)
                {
                    int taken = Math.Min(-boxGain, personGain);
                    Weigh(town, uid, () => Standing.Take(town, uid, code, taken, Hours));
                }
            }
            visit.Box = box;
            visit.Person = person;
            if (!there || api.World.ElapsedMilliseconds > visit.Until || visit.Player.Entity!.Pos.DistanceTo(Middle(visit.At)) > Near)
                visits.Remove(key);
        }
    }

    // ---- Blocks ----

    /// <summary>The town a block belongs to: its stores and fittings, its buildings, and the crops and fences of its plots.</summary>
    private TownData? Owner(Block block, BlockCoord at)
    {
        if (Near200(at.X, at.Z) is not { } town || town.PlayerBlocks.Contains(at)) return null;
        if (town.Holdings.Contains(at) || block.Code.Domain == "vintagetowns" || town.Wells().Contains(at)
            || town.Firepit is { } f && f.Equals(at) || town.Quern is { } q && q.Equals(at) || town.Oven is { } o && o.Equals(at)) return town;
        if (block.Replaceable >= 6000 || block.BlockMaterial is EnumBlockMaterial.Plant or EnumBlockMaterial.Leaves or EnumBlockMaterial.Snow || block.IsLiquid())
        {
            if (block is not Vintagestory.GameContent.BlockCrop) return null;
        }
        if (town.Standing().Any(s => at.X >= s.Area.X && at.X < s.Area.X + s.Area.Width && at.Z >= s.Area.Z && at.Z < s.Area.Z + s.Area.Depth
            && at.Y > s.Level && at.Y < s.Level + 12)) return town;
        bool planted = block is Vintagestory.GameContent.BlockCrop, fence = block.Code.Path.Contains("fence");
        if ((planted || fence) && mod.Areas?.Planned(town).Any(r => at.X >= r.X - 1 && at.X <= r.MaxX + 1 && at.Z >= r.Z - 1 && at.Z <= r.MaxZ + 1) == true) return town;
        return null;
    }

    private void Breaking(IServerPlayer player, BlockSelection sel, ref float dropQuantityMultiplier, ref EnumHandling handling)
    {
        var pos = sel.Position;
        var at = new BlockCoord(pos.X, pos.InternalY, pos.Z);
        var block = api.World.BlockAccessor.GetBlock(pos);
        if (block.Id == 0) return;
        if (Near200(at.X, at.Z) is { } near && near.PlayerBlocks.Remove(at)) return;
        if (Owner(block, at) is not { } town) return;
        string uid = player.PlayerUID, code = block.FirstCodePart();
        // Breaking a store takes what is in it
        if (town.Holdings.Contains(at)) foreach (var (item, count) in Boxed(at)) Weigh(town, uid, () => Standing.Take(town, uid, item, count, Hours));
        town.Wrongs.Add(new Wrong { Player = uid, Block = true, Code = code, Count = 1, At = at, Hours = Hours });
    }

    private void Placed(IServerPlayer player, int oldBlockId, BlockSelection sel, ItemStack stack)
    {
        var pos = sel.Position;
        var at = new BlockCoord(pos.X, pos.InternalY, pos.Z);
        if (Near200(at.X, at.Z) is not { } town) return;
        var block = api.World.BlockAccessor.GetBlock(pos);
        string uid = player.PlayerUID;
        int amended = 0;
        Weigh(town, uid, () => amended = Standing.Amend(town, uid, true, block.FirstCodePart(), 1, at));
        // Their own, put down inside a town building, is theirs to take up again
        if (amended == 0 && town.Standing().Any(s => at.X >= s.Area.X && at.X < s.Area.X + s.Area.Width && at.Z >= s.Area.Z && at.Z < s.Area.Z + s.Area.Depth)
            && !town.PlayerBlocks.Contains(at)) town.PlayerBlocks.Add(at);
    }

    private void Judge()
    {
        foreach (var town in mod.Towns.Towns)
        {
            if (town.Wrongs.Count == 0) continue;
            var before = town.Wrongs.Where(w => !w.Judged).Select(w => w.Player).Distinct()
                .ToDictionary(uid => uid, uid => Standing.Word(Standing.Of(town, uid)));
            bool Gone(string uid) => api.World.PlayerByUid(uid) is not IServerPlayer { ConnectionState: EnumClientState.Playing } p
                || p.Entity.Pos.DistanceTo(new Vec3d(town.Center.X, town.Center.Y, town.Center.Z)) > GoneBlocks;
            var judged = Standing.Judge(town, Hours, Day, Gone);
            foreach (var group in judged.GroupBy(w => w.Player))
            {
                string name = api.PlayerData.GetPlayerDataByUid(group.Key)?.LastKnownPlayername ?? "someone";
                int broken = group.Where(w => w.Block).Sum(w => w.Count), taken = group.Where(w => !w.Block).Sum(w => w.Count);
                var said = new List<string>();
                if (taken > 0) said.Add($"took {taken} from the stores");
                if (broken > 0) said.Add($"broke {broken} of what was built");
                TownRegistry.Record(town, Day, $"{name} {string.Join(" and ", said)}.");
                api.Logger.Notification("[VintageTowns] {0}: {1} {2}; now {3:0}", town.Name, name, string.Join(" and ", said), Standing.Of(town, group.Key));
                string now = Standing.Word(Standing.Of(town, group.Key));
                if (before.TryGetValue(group.Key, out var was) && was != now && api.World.PlayerByUid(group.Key) is IServerPlayer player)
                    player.SendMessage(GlobalConstants.GeneralChatGroup, $"{town.Name} now counts you as {now}.", EnumChatType.Notification);
            }
        }
    }

    // ---- People ----

    private static IServerPlayer? Attacker(DamageSource source) => (source.CauseEntity ?? source.SourceEntity) is EntityPlayer { Player: IServerPlayer p } ? p : null;

    public void Struck(EntityTownsperson who, DamageSource source)
    {
        if (Attacker(source) is not { } player || mod.Towns.FindNpc(who.TownId, who.NpcId) is not { } found) return;
        who.WatchedAttributes.SetString(StruckBy, player.PlayerUID);
        who.WatchedAttributes.SetDouble(StruckAt, Hours);
        // Blows in one quarrel count once
        var key = (player.PlayerUID, who.NpcId);
        long now = api.World.ElapsedMilliseconds;
        if (struck.TryGetValue(key, out var last) && now - last < 30_000) return;
        struck[key] = now;
        Weigh(found.town, player.PlayerUID, () => Standing.Struck(found.town, player.PlayerUID, found.npc));
        api.Logger.Notification("[VintageTowns] {0}: {1} struck {2}", found.town.Name, player.PlayerName, found.npc.Name);
    }

    /// <summary>Someone has died: if a player struck them down within the day, the town holds them to account.</summary>
    public void Died(EntityTownsperson who)
    {
        var uid = who.WatchedAttributes.GetString(StruckBy, "");
        if (uid == "" || Hours - who.WatchedAttributes.GetDouble(StruckAt) > 24 || mod.Towns.FindNpc(who.TownId, who.NpcId) is not { } found) return;
        var (town, npc) = found;
        // No good turn lifts them past Wary for a season
        Weigh(town, uid, () => Standing.Killed(town, uid, npc, Day + 3 * api.World.Calendar.DaysPerMonth));
        TownRegistry.Record(town, Day, $"{npc.Name} was killed by {api.PlayerData.GetPlayerDataByUid(uid)?.LastKnownPlayername ?? "a traveller"}.");
        api.Logger.Notification("[VintageTowns] {0}: {1} was killed by a player", town.Name, npc.Name);
    }

    /// <summary>What a townsperson calls out when spoken to, by what they think of the player.</summary>
    public void Greet(EntityTownsperson who, IServerPlayer player)
    {
        if (mod.Towns.FindNpc(who.TownId, who.NpcId) is not { } found || found.npc.Child) return;
        string word = Standing.Word(Standing.Opinion(found.town, found.npc, player.PlayerUID));
        string said = word switch
        {
            "Honoured" => $"{player.PlayerName}! It does me good to see you.",
            "Trusted" => "Welcome back, friend.",
            "Liked" => "Good to see you.",
            "Known" => "Hello again.",
            "Stranger" => "Good day, traveller.",
            "Wary" => "What is it you want?",
            "Distrusted" => "You had better move along.",
            _ => "Get away from me.",
        };
        player.SendMessage(GlobalConstants.GeneralChatGroup, $"{found.npc.Name}: {said} ({word})", EnumChatType.Notification);
    }
}
