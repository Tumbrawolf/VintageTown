using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// A gatherer's or woodcutter's stay at a working camp (decision 495): the trip is a scout's trip to one place, then work round it,
/// a hay lean-to to sleep by, a reed chest if the town has one to spare, and home with what can be carried.
/// </summary>
public partial class AiTaskTownExplorer
{
    private const int WorkReach = 28;
    private string campKind = "";
    private BlockCoord campAt;
    private BlockPos? work;
    private float workTime;
    private System.Collections.Generic.List<string>? workAnim;

    private static bool IsHayBlock(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("hay-normal-");

    private CampData Camp(TownData town)
    {
        var camp = town.Camps.FirstOrDefault(c => c.Kind == campKind && c.At.Equals(campAt));
        if (camp == null) town.Camps.Add(camp = new CampData { Kind = campKind, At = campAt });
        return camp;
    }

    /// <summary>The site this person could set out for now, or null.</summary>
    private TownFind? CampFor(TownData town, NpcData npc)
    {
        if (Jobs.Explores(npc.Job) || Camps.SiteFor(JobToday(npc)) is not { } kind) return null;
        // Short of seed, a gatherer goes to wild crops the scouts have seen instead (decision 526)
        if (kind == Exploration.ForageSite && HunterWork.Stored(world, town, s => s?.Collectible?.Code?.Path.StartsWith("seeds-") == true) < Bootstrap.SeedTripUnder
            && Camps.Pick(town.Finds, town.Camps, town.Center, Bootstrap.SeedSite, world.Calendar.TotalDays) != null)
            kind = Bootstrap.SeedSite;
        // Short of what the tanning takes, a trip goes to where the scouts saw it, the nearest of them (decision 604)
        else if (town.Npcs.Any(n => n.Job == Jobs.Tailor) && Tanning.Errands(JobToday(npc), TanningWork.Stock(world, town, Person!.Carry!))
            .Select(k => Camps.Pick(town.Finds, town.Camps, town.Center, k, world.Calendar.TotalDays)).Where(f => f != null)
            .OrderBy(f => Math.Abs(f!.Pos.X - town.Center.X) + Math.Abs(f.Pos.Z - town.Center.Z)).FirstOrDefault() is { } lacking)
            kind = lacking.Kind;
        // Short of what the mortar takes, likewise (decision 632)
        else if (MasonryWork.Errands(town, JobToday(npc)).Select(k => Camps.Pick(town.Finds, town.Camps, town.Center, k, world.Calendar.TotalDays))
            .Where(f => f != null).OrderBy(f => Math.Abs(f!.Pos.X - town.Center.X) + Math.Abs(f.Pos.Z - town.Center.Z)).FirstOrDefault() is { } mortar)
            kind = mortar.Kind;
        // A miner goes only for metal wanted and seen too far off to mine from home (decision 611)
        else if (kind == Camps.OreSite)
        {
            if (FarOre(town) is not { } far || town.FoodDaysNow < FoodDaysToPack) return null;
            kind = far;
        }
        if (world.Calendar.GetSeason(entity.Pos.AsBlockPos) == EnumSeason.Winter || world.Calendar.HourOfDay >= 12) return null;
        if (npc.BackOnDayPlusOne == (int)world.Calendar.TotalDays + 1) return null;
        if (town.Npcs.Any(n => n.Id != npc.Id && n.Away && n.Trip?.CampKind == kind)) return null;   // one to a camp
        if (Exploration.IsTimber(kind) && Person!.RightHandItemSlot?.Itemstack?.Collectible.Tool != EnumTool.Axe) return null;
        if (Exploration.IsTimber(kind) && town.FoodDaysNow < FoodDaysToPack) return null;   // nothing to eat out there but what is packed
        if (kind == Exploration.ClaySite)
        {
            // Only for a potter who is short or for stalled walls, with a shovel to dig it. A lone digger stays while there is road
            // work, unless the walls wait on it; with more, the others put clay first (decision 519)
            bool spare = Pottery.PutsClayFirst(town, npc);
            bool walls = ClayDig.WallsAsking(world, town);
            if (Person!.RightHandItemSlot?.Itemstack?.Collectible.Tool != EnumTool.Shovel) return null;
            if (town.FoodDaysNow < FoodDaysToPack || !spare && !walls && Mod?.Roads?.HasWork(town) == true) return null;
            if (!ClayDig.Wanted(world, town, HunterWork.Stored(world, town, s => s?.Collectible?.Code?.Path.StartsWith("clay-") == true))) return null;
            if (Mod?.Areas is { } areas && ClayDig.AnyForTown(world, areas, town)) return null;   // there is clay near home (decision 596)
        }
        if (Camps.Pick(town.Finds, town.Camps, town.Center, kind, world.Calendar.TotalDays) is not { } site) return null;
        // Claimed while packing too, so a second person does not fetch hay for the same camp
        if (Mod is not { } claims || !claims.Reservations.TryReserve($"camp:{town.Id}:{kind}", npc.Id, world.ElapsedMilliseconds, 3 * 60_000)) return null;
        var camp = town.Camps.FirstOrDefault(c => c.Kind == site.Kind && c.At.Equals(site.Pos));
        if (camp != null && Standing(camp)) return site;
        int hay = Person!.Carry!.Where(s => IsHayBlock(s.Itemstack)).Sum(s => s.StackSize)
            + town.Storage.Sum(at => TownStorage.Inventory(world, at)?.Where(s => IsHayBlock(s.Itemstack)).Sum(s => s.StackSize) ?? 0);
        if (hay >= Camps.ShelterHay) return site;
        if (Mod is { } mod && !mod.CraftOrders.For(town).Any(o => o.RecipeId == "hay")) mod.CraftOrders.Add(town, "hay", Camps.ShelterHay);
        return null;
    }

    /// <summary>The kind of loose ore to camp for: the nearest sign of a wanted metal beyond mining reach; null when there is none.</summary>
    private string? FarOre(TownData town)
    {
        var sought = SmithWork.Short(world, town);
        double Away(TownFind f) => Math.Sqrt(Math.Pow(f.Pos.X - town.Center.X, 2) + Math.Pow(f.Pos.Z - town.Center.Z, 2));
        bool Near(string metal) => town.Finds.Any(f => !f.Kind.EndsWith(Prospecting.Reading) && Metals.Of(f.Kind) == metal && Away(f) <= Mining.Nearby);
        return town.Finds.Where(f => Exploration.TraceMetal(f.Kind) != null && Metals.Of(f.Kind) is { } metal && sought.Contains(metal) && !Near(metal)
                && Away(f) <= Camps.Furthest && !town.Camps.Any(c => c.Kind == f.Kind && c.At.Equals(f.Pos) && c.QuietUntil > world.Calendar.TotalDays))
            .OrderBy(f => sought.IndexOf(Metals.Of(f.Kind)!)).ThenBy(Away).FirstOrDefault()?.Kind;
    }

    /// <summary>Hay for the shelter and a spare chest. Null when packed and ready; otherwise what ShouldExecute answers.</summary>
    private bool? PackCamp(TownData town, TownFind site)
    {
        var camp = town.Camps.FirstOrDefault(c => c.Kind == site.Kind && c.At.Equals(site.Pos));
        var bag = Person!.Carry!;
        var pos = entity.Pos.XYZ;
        int hay = bag.Where(s => IsHayBlock(s.Itemstack)).Sum(s => s.StackSize);
        if ((camp == null || !Standing(camp)) && hay < Camps.ShelterHay)
        {
            if (packTries < 8 && TownStorage.FindNearest(world, town, pos, IsHayBlock) is { } stack)
            {
                target = stack.storage;
                errand = Errand.Pack;
                packingFor = 1;
                return Why($"fetching hay for a camp from {target}", true);
            }
            restUntil = world.ElapsedMilliseconds + 60_000;
            packTries = 0;
            return Why("could not fetch hay for a camp shelter");
        }
        if ((camp == null || !camp.HasChest) && !bag.Any(s => ChestMaker.IsBasket(s.Itemstack)) && bag.Any(s => s.Empty) && packTries < 8
            && TownStorage.FindNearest(world, town, pos, s => ChestMaker.IsBasket(s)) is { } chest)
        {
            target = chest.storage;
            errand = Errand.Pack;
            packingFor = 2;
            return Why($"fetching a chest for a camp from {target}", true);
        }
        return null;
    }

    /// <summary>What the walk to storage is for: 0 food, 1 the shelter's hay, 2 a chest.</summary>
    private int packingFor;
    private bool buildTried;

    /// <summary>Takes the camp's hay or chest from storage; false when this packing trip was for food.</summary>
    private bool TakeCampGoods()
    {
        int wanted = packingFor;
        packingFor = 0;
        if (wanted == 0 || Person?.Carry is not { } bag) return false;
        if (wanted == 1)
        {
            int hay = bag.Where(s => IsHayBlock(s.Itemstack)).Sum(s => s.StackSize);
            if (TownStorage.Take(world, target, bag, s => IsHayBlock(s), Camps.ShelterHay - hay) == 0) packTries = 8;
            Person.SaveCarry();
            return true;
        }
        if (TownStorage.Take(world, target, bag, s => ChestMaker.IsBasket(s), 1) == 0) packTries = 8;
        Person.SaveCarry();
        return true;
    }

    /// <summary>A trip that never got to its site rests it, so nobody sets off at it again the next morning.</summary>
    private void RestIfNeverReached(TownData town)
    {
        var camp = Camp(town);
        var at = camp.At;
        if (trail.Any(t => Math.Abs(t.X - at.X) <= WorkReach && Math.Abs(t.Z - at.Z) <= WorkReach)) return;
        camp.QuietUntil = world.Calendar.TotalDays + Camps.QuietDays;
        world.Logger.Notification("[VintageTowns] {0} could not get to the camp site at {1}; leaving it for {2} days", entity.GetName(), at, Camps.QuietDays);
    }

    private bool CampOver(NpcData npc)
    {
        if (Jobs.Explores(npc.Job)) return true;   // given other work: come home
        if (world.Calendar.GetSeason(entity.Pos.AsBlockPos) == EnumSeason.Winter) return true;
        var health = entity.WatchedAttributes.GetTreeAttribute("health");
        if (health != null && health.GetFloat("currenthealth") < 0.6f * health.GetFloat("maxhealth", 1)) return true;
        if (Packed() <= 0 && Needs.Hunger(npc, world.Calendar.TotalHours) >= 0.85) return true;   // nothing packed, nothing found
        return world.Calendar.TotalDays - npc.AwaySince >= Camps.StayDays;
    }

    /// <summary>Before heading home, fills what room is left from the camp chest. True while there is a walk to it.</summary>
    private bool LoadFirst(TownData town)
    {
        var camp = Camp(town);
        if (!camp.HasChest || !Person!.Carry!.Any(s => s.Empty) || TownStorage.Inventory(world, camp.Chest) is not { } inv || inv.Empty) return false;
        target = camp.Chest;
        errand = Errand.Load;
        return true;
    }

    private bool HeadHome(TownData town, NpcData npc, string why)
    {
        if (LoadFirst(town)) return Why($"{why}: loading up at {target}", true);
        TurnBack();
        if (!NextTarget(town, npc)) return false;
        errand = Errand.Walk;
        return Why($"{why}: heading home by {target}", true);
    }

    /// <summary>What to do next at the camp.</summary>
    private bool CampTarget(TownData town, NpcData npc)
    {
        var camp = Camp(town);
        if (world.BlockAccessor.GetChunkAtBlockPos(new BlockPos(campAt.X, campAt.Y, campAt.Z)) == null)
        {
            restUntil = world.ElapsedMilliseconds + 5_000;
            return false;
        }
        Where(npc);
        npc.AheadX = campAt.X;
        npc.AheadZ = campAt.Z;
        Keep(npc);
        var bag = Person!.Carry!;

        if (!camp.Sited && ShelterSpot() is { } spot) { camp.Spot = spot; camp.Sited = true; }
        bool hay = bag.Where(s => IsHayBlock(s.Itemstack)).Sum(s => s.StackSize) >= Camps.ShelterHay;
        bool basket = !camp.HasChest && bag.Any(s => ChestMaker.IsBasket(s.Itemstack));
        if (camp.Sited && !buildTried && (hay && !Standing(camp) || basket))
        {
            target = camp.Spot;
            errand = Errand.Build;
            return Why($"making camp at {target}", true);
        }
        if (!bag.Any(s => s.Empty))
        {
            if (camp.HasChest && TownStorage.Inventory(world, camp.Chest) is { } inv && inv.Any(s => s.Empty))
            {
                target = camp.Chest;
                errand = Errand.Stow;
                return Why($"putting goods by in the camp chest at {target}", true);
            }
            return HeadHome(town, npc, "the camp is full");
        }
        if (NextWork() is { } next)
        {
            work = next.at;
            workTime = 0;
            target = next.stand;
            errand = Errand.Work;
            return Why($"working the camp at {work.X}, {work.Y}, {work.Z}", true);
        }
        camp.QuietUntil = world.Calendar.TotalDays + Camps.QuietDays;
        return HeadHome(town, npc, "nothing left round the camp");
    }

    private (BlockPos at, BlockCoord stand)? NextWork()
    {
        var ba = world.BlockAccessor;
        var at = new BlockPos(campAt.X, campAt.Y, campAt.Z);
        var found = new List<BlockPos>();
        if (Exploration.IsTimber(campKind))
        {
            string wood = campKind == Exploration.Oak ? "oak" : campKind == Exploration.Acacia ? "acacia" : "";
            if (Mod?.Trees is { } trees) found = trees.BasesNear(at, WorkReach).Where(b => !trees.Shunned(b) && (wood == "" || ba.GetBlock(b).Variant["wood"] == wood)).ToList();
        }
        else if (campKind is Exploration.LimeStone or Exploration.Shells or Exploration.Borax)
            ba.WalkBlocks(new BlockPos(at.X - WorkReach, Math.Max(1, at.Y - 8), at.Z - WorkReach), new BlockPos(at.X + WorkReach, at.Y + 12, at.Z + WorkReach), (block, x, y, z) =>
            {
                if (block.Id != 0 && block.Code?.Path is { } path && Exploration.ScoutNotes(path) == campKind) found.Add(new BlockPos(x, y, z));
            });
        else if (campKind == Exploration.ClaySite)
            // Shallow only, with the sky over it, so no pit is dug that would trap the digger
            ba.WalkBlocks(new BlockPos(at.X - WorkReach, Math.Max(1, at.Y - 1), at.Z - WorkReach), new BlockPos(at.X + WorkReach, at.Y + 8, at.Z + WorkReach), (block, x, y, z) =>
            {
                if (block.Code?.Path.StartsWith("rawclay-") == true && ba.GetBlock(new BlockPos(x, y + 1, z)) is var over && (over.Id == 0 || over.Replaceable >= 6000))
                    found.Add(new BlockPos(x, y, z));
            });
        else if (campKind == Exploration.Sand)
        {
            // A little is all mortar takes: the top layer only, so no hole is more than a step
            if (Person!.Carry!.Where(s => s.Itemstack?.Collectible?.Code?.Path.StartsWith("sand-") == true).Sum(s => s.StackSize) < 16)
                ba.WalkBlocks(new BlockPos(at.X - WorkReach, Math.Max(1, at.Y - 1), at.Z - WorkReach), new BlockPos(at.X + WorkReach, at.Y + 8, at.Z + WorkReach), (block, x, y, z) =>
                {
                    if (block.Code?.Path.StartsWith("sand-") == true && ba.GetBlock(new BlockPos(x, y + 1, z)) is var over && (over.Id == 0 || over.Replaceable >= 6000))
                        found.Add(new BlockPos(x, y, z));
                });
        }
        else if (Exploration.TraceMetal(campKind) is { } mineral)
            ba.WalkBlocks(new BlockPos(at.X - WorkReach, Math.Max(1, at.Y - 8), at.Z - WorkReach), new BlockPos(at.X + WorkReach, at.Y + 12, at.Z + WorkReach), (block, x, y, z) =>
            {
                if (block.Code?.Path.StartsWith("looseores-" + mineral + "-") == true) found.Add(new BlockPos(x, y, z));
            });
        else if (campKind == Bootstrap.SeedSite)
            ba.WalkBlocks(new BlockPos(at.X - WorkReach, Math.Max(1, at.Y - 8), at.Z - WorkReach), new BlockPos(at.X + WorkReach, at.Y + 12, at.Z + WorkReach), (block, x, y, z) =>
            {
                if (block is Vintagestory.GameContent.BlockCrop && ba.GetBlock(new BlockPos(x, y - 1, z)) is not Vintagestory.GameContent.BlockFarmland) found.Add(new BlockPos(x, y, z));
            });
        else
            ba.WalkBlocks(new BlockPos(at.X - WorkReach, Math.Max(1, at.Y - 8), at.Z - WorkReach), new BlockPos(at.X + WorkReach, at.Y + 12, at.Z + WorkReach), (block, x, y, z) =>
            {
                if (block.Id == 0 || block.Code?.Path is not { } path) return;
                if (path.StartsWith("fruitingbush") || path.StartsWith("loose") && !path.StartsWith("looseores")
                    || path.StartsWith("mushroom-") && TownFood.Satiety(world, new ItemStack(block), entity) > 0)
                    found.Add(new BlockPos(x, y, z));
            });
        // Of a clay deposit the town takes its share and leaves the rest, at home or away
        if (campKind == Exploration.ClaySite && Membership()?.town is { } home)
        {
            var spent = ClayDig.Spent(home);
            found = found.Where(p => ClayDig.ForTown(world, home, p, spent)).ToList();
        }
        var me = entity.Pos.AsBlockPos;
        foreach (var p in found.OrderBy(p => p.DistanceSqTo(me.X, me.Y, me.Z)))
        {
            if (passed.Contains(p) || ba.GetBlock(p).Code.Path.StartsWith("fruitingbush") && !GatherFinder.BushIsRipe(ba, p)) continue;
            if ((campKind == Exploration.ClaySite || campKind == Exploration.Sand ? StandBy(p) : StandBeside(p, 2)) is { } stand) return (p, stand);
            passed.Add(p);
        }
        return null;
    }

    private BlockCoord? StandBeside(BlockPos p, int reach)
    {
        if (Mod?.Walkers is not { } walkers) return null;
        for (int r = 0; r <= reach; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                    for (int dy = 0; dy >= -3; dy--)
                        if (walkers.Standable(p.X + dx, p.Y + dy, p.Z + dz)) return new BlockCoord(p.X + dx, p.Y + dy, p.Z + dz);
        return null;
    }

    /// <summary>Somewhere beside a block in the ground to dig it from: never on top of it.</summary>
    private BlockCoord? StandBy(BlockPos p)
    {
        if (Mod?.Walkers is not { } walkers) return null;
        foreach (var f in BlockFacing.HORIZONTALS)
            for (int dy = 1; dy >= 0; dy--)
                if (walkers.Standable(p.X + f.Normali.X, p.Y + dy, p.Z + f.Normali.Z)) return new BlockCoord(p.X + f.Normali.X, p.Y + dy, p.Z + f.Normali.Z);
        return null;
    }

    private bool Free(BlockPos p) => world.BlockAccessor.GetBlock(p) is var b && (b.Id == 0 || b.Replaceable >= 6000) && world.BlockAccessor.GetBlock(p, BlockLayersAccess.Fluid).Id == 0;

    /// <summary>Level, open ground near the site for the lean-to and its chest.</summary>
    private BlockCoord? ShelterSpot()
    {
        if (Mod?.Walkers is not { } walkers) return null;
        var ba = world.BlockAccessor;
        for (int r = 0; r <= 8; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                    for (int y = campAt.Y + 4; y >= campAt.Y - 6; y--)
                    {
                        int x = campAt.X + dx, z = campAt.Z + dz;
                        if (!walkers.Standable(x, y, z)) continue;
                        bool fits = true;
                        foreach (int side in new[] { -1, 1 })
                            fits &= ba.GetBlock(new BlockPos(x + side, y - 1, z)).SideSolid[BlockFacing.UP.Index] && Free(new BlockPos(x + side, y, z)) && Free(new BlockPos(x + side, y + 1, z));
                        if (fits && Free(new BlockPos(x, y + 2, z))) return new BlockCoord(x, y, z);
                    }
        return null;
    }

    /// <summary>The lean-to: a wall of two hay to the east of the sleeper, one hay over them.</summary>
    private static IEnumerable<BlockPos> Lean(BlockCoord s) =>
        new[] { new BlockPos(s.X + 1, s.Y, s.Z), new BlockPos(s.X + 1, s.Y + 1, s.Z), new BlockPos(s.X, s.Y + 2, s.Z) };

    private bool Standing(CampData camp)
    {
        if (!camp.Sited) return false;
        var ba = world.BlockAccessor;
        // Unloaded land says nothing: it is taken to be as it was left
        return Lean(camp.Spot).All(p => ba.GetChunkAtBlockPos(p) == null || ba.GetBlock(p).Code?.Path.StartsWith("hay-") == true);
    }

    private void Build(TownData town)
    {
        var camp = Camp(town);
        buildTried = true;
        if (Person?.Carry is not { } bag || !camp.Sited) return;
        var ba = world.BlockAccessor;
        foreach (var p in Lean(camp.Spot))
        {
            if (!Free(p) || bag.FirstOrDefault(s => IsHayBlock(s.Itemstack)) is not { } slot) continue;
            ba.SetBlock(slot.Itemstack!.Block.BlockId, p);
            slot.TakeOut(1);
            slot.MarkDirty();
        }
        if (!camp.HasChest && bag.FirstOrDefault(s => ChestMaker.IsBasket(s.Itemstack)) is { } chest)
        {
            var at = new BlockPos(camp.Spot.X - 1, camp.Spot.Y, camp.Spot.Z);
            if (Free(at))
            {
                ba.SetBlock(chest.Itemstack!.Block.BlockId, at, chest.Itemstack);
                if (TownStorage.Inventory(world, new BlockCoord(at.X, at.Y, at.Z)) != null)
                {
                    camp.HasChest = true;
                    camp.Chest = new BlockCoord(at.X, at.Y, at.Z);
                    chest.TakeOut(1);
                    chest.MarkDirty();
                }
                else ba.SetBlock(0, at);
            }
        }
        Person.SaveCarry();
    }

    private void Stow()
    {
        if (Person?.Carry is not { } bag) return;
        TownStorage.Deposit(world, target, bag);
        Person.SaveCarry();
    }

    private void Load()
    {
        if (Person?.Carry is not { } bag || TownStorage.Inventory(world, target) is not { } inv) return;
        foreach (var slot in inv.Where(s => !s.Empty).ToList())
        {
            string code = slot.Itemstack!.Collectible.Code.ToString();
            TownStorage.Take(world, target, bag, s => s.Collectible.Code.ToString() == code, slot.StackSize);
        }
        Person.SaveCarry();
    }

    /// <summary>Time spent working at the spot; true when done.</summary>
    private bool Worked(float dt)
    {
        if (workAnim == null)
        {
            pathTraverser.Stop();
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            workAnim = AnimationUtil.Start(entity, "hit");
        }
        workTime += dt * pace;
        if (workTime < (Exploration.IsTimber(campKind) ? 10 : 2)) return false;
        StopWork();
        return true;
    }

    private void StopWork()
    {
        if (workAnim == null) return;
        AnimationUtil.Stop(entity, workAnim);
        workAnim = null;
    }

    private void CampFailed(TownData town, NpcData npc)
    {
        StopWork();
        if (errand == Errand.Work && work != null) passed.Add(work);
        else if (errand == Errand.Build) { var camp = Camp(town); camp.Sited = false; camp.QuietUntil = world.Calendar.TotalDays + 1; TurnBack(); }
        else TurnBack();
    }

    private void Harvest()
    {
        if (work is not { } p || Person?.Carry is not { } bag) return;
        passed.Add(p);
        var ba = world.BlockAccessor;
        var block = ba.GetBlock(p);
        if (block.Id == 0) return;
        try
        {
            if (Exploration.IsTimber(campKind)) Fell(p, bag);
            else
            {
                ItemStack[] drops = Array.Empty<ItemStack>();
                if (block.Code.Path.StartsWith("fruitingbush"))
                {
                    if (GatherFinder.BushIsRipe(ba, p)) drops = GatherFinder.PickBerries(world, ba, p);
                }
                else
                {
                    drops = block.Code.Path.StartsWith("mushroom-") ? new[] { new ItemStack(block) } : block.GetDrops(world, p, null) ?? Array.Empty<ItemStack>();
                    if (block.Code.Path.StartsWith("rawclay-") && Membership()?.town is { } own) ClayDig.Share(world, own, p, drops);
                    ba.SetBlock(0, p);
                }
                Tally.Gained(world, "camp", bag, () => { foreach (var stack in drops) TownStorage.GiveOrDrop(world, bag, stack, entity.Pos.XYZ); });
            }
        }
        catch (Exception e) { world.Logger.Warning("[VintageTowns] Camp work failed at {0}: {1}", p, e.Message); }
        Person.SaveCarry();
    }

    /// <summary>Fells the tree the way the woodcutter does, takes what drops and replants where it stood.</summary>
    private void Fell(BlockPos trunk, IInventory bag)
    {
        if (Mod?.Trees is not { } trees) return;
        var tree = trees.GetTree(Membership()?.town, trunk, true, out _, trimToThisTree: true);
        if (tree == null) { trees.Shun(trunk); return; }
        var ba = world.BlockAccessor;
        string? wood = ba.GetBlock(trunk).Variant["wood"];
        long since = world.ElapsedMilliseconds;
        float leaves = 1f;
        foreach (var p in tree.OrderByDescending(p => p.Y))
        {
            var b = ba.GetBlock(p);
            if (b.Id == 0) continue;
            bool isLeaves = b.BlockMaterial == EnumBlockMaterial.Leaves;
            ba.BreakBlock(p, null, isLeaves ? leaves : 1f);
            if (isLeaves && leaves > 0.03f) leaves *= 0.85f;
        }
        int height = tree.Max(p => p.Y) - trunk.Y;
        var around = new Vec3d(trunk.X + 0.5, trunk.Y + height / 2.0, trunk.Z + 0.5);
        foreach (EntityItem item in world.GetEntitiesAround(around, 40, height / 2f + 6, e => e is EntityItem i && i.Alive && i.itemSpawnedMilliseconds >= since))
        {
            var source = new DummySlot(item.Itemstack);
            while (!source.Empty)
            {
                var into = bag.GetBestSuitedSlot(source, null, null)?.slot;
                if (into == null || source.TryPutInto(world, into, source.StackSize) <= 0) break;
            }
            if (source.Empty) item.Die(EnumDespawnReason.PickedUp);
            else item.Itemstack = source.Itemstack;
        }
        if (wood != null && ba.GetBlock(trunk.DownCopy()).Fertility > 0 && Free(trunk) && world.GetBlock(new AssetLocation("game", $"sapling-{wood}-free")) is { BlockId: > 0 } sapling)
        {
            ba.SetBlock(sapling.BlockId, trunk);
            if (sapling.EntityClass != null && ba.GetBlockEntity(trunk) == null) ba.SpawnBlockEntity(sapling.EntityClass, trunk);
            if (bag.FirstOrDefault(s => s.Itemstack?.Collectible.Code.Path == $"treeseed-{wood}") is { } seed) { seed.TakeOut(1); seed.MarkDirty(); }
        }
        if (Person?.RightHandItemSlot is { Itemstack: not null } axe)
        {
            axe.Itemstack.Collectible.DamageItem(world, entity, axe, Math.Max(1, height), true);
            axe.MarkDirty();
        }
        world.Logger.Notification("[VintageTowns] {0} felled a tree at camp: {1}, {2}, {3}", entity.GetName(), trunk.X, trunk.Y, trunk.Z);
    }
}
