using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Sleep;

namespace VintageTowns.Integration;

/// <summary>
/// A sleeping town's cellars and its potter, smith, tailor and beekeeper (decisions 668 and 669): what they have to work with is
/// noted as it falls asleep, and the cellars, barrels, skeps and coats are made to match on waking.
/// </summary>
public sealed partial class SleepWork
{
    private static readonly string[] ToolKinds = { "pickaxe", "hammer", "axe", "shovel", "hoe", "knife", "shears" };

    private void CaptureCellars(TownData town, SleepState state)
    {
        if (state.Diggers == 0) return;
        var ba = api.World.BlockAccessor;
        void List(IEnumerable<(CellarWork.Stage stage, BlockPos pos)> steps)
        {
            foreach (var (stage, pos) in steps)
            {
                var piece = new SleepPiece
                {
                    Kind = stage switch { CellarWork.Stage.Dig => "dig", CellarWork.Stage.Ladder => "ladder", CellarWork.Stage.Trapdoor => "hatch",
                        CellarWork.Stage.Container => "container", _ => "cellar-door" },
                    X = pos.X, Y = pos.Y, Z = pos.Z,
                };
                if (stage == CellarWork.Stage.Dig)
                {
                    piece.Block = ba.GetBlock(pos).Code.ToString();
                    if (mod.Digging is { } digging)
                        foreach (var drop in digging.DropsOf(pos)) Count(piece.Yield, drop.Collectible.Code.ToString(), drop.StackSize);
                }
                state.Cellar.Add(piece);
            }
        }
        if (town.Cellar is { } own) List(CellarWork.Remaining(ba, town, own, Cellar.Size, Cellar.Containers, town.CellarOpen, prepare: true));
        // Cellars under houses and the great one wait while there is building to do, as awake
        if (town.Cellar == null || town.Site != null && mod.SiteWork?.HasWork(town) == true) return;
        foreach (var home in town.HomeCellars) List(CellarWork.Remaining(ba, town, home, Cellar.HomeSize, Cellar.HomeContainers, open: false, prepare: false));
        if (town.GreatCellar && CellarWork.Great(town) is { } plan) List(CellarWork.GreatRemaining(ba, plan));
    }

    private void CaptureTrades(TownData town, SleepState state, Dictionary<string, ItemStack> seen)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        state.Potters = town.Npcs.Count(n => n.Job == Jobs.Potter);
        state.Smiths = town.Npcs.Count(n => n.Job == Jobs.Smith);
        state.Tailors = town.Npcs.Count(n => n.Job == Jobs.Tailor);

        if (state.Potters > 0)
        {
            state.Tiles = TileWork.Wanted(town);
            state.Bricks = MasonryWork.Wanted(town);
            foreach (var kiln in town.Kilns)
            {
                if (KilnWork.Of(ba, kiln) == KilnWork.State.Lost) continue;
                state.Kilns++;
                if (ba.GetBlockEntity(new BlockPos(kiln.X, kiln.Y, kiln.Z)) is not IBlockEntityContainer held) continue;
                for (int i = 0; i < 4 && i < held.Inventory.Count; i++)
                    if (held.Inventory[i]?.Itemstack is { } s)
                    {
                        string code = s.Collectible.Code.ToString();
                        Count(state.InKiln, Burnt(code) ?? code, s.StackSize);
                    }
            }
            foreach (var code in Core.Crafting.Recipes.All.Select(r => r.Code).Concat(state.Start.Keys).Where(c => c.Contains("raw")).Distinct())
                if (Burnt(code) is { } burnt) state.Fired[code] = burnt;
        }

        if (state.Smiths > 0)
        {
            state.Forge = SmithWork.Forge(world, town) != null;
            state.AnvilDown = town.Anvil != null;
            state.Mould = SmithWork.MouldKind(world, town) ?? "";
            var have = state.Start.Where(e => e.Key.StartsWith("game:")).ToDictionary(e => e.Key.Substring(5), e => e.Value);
            state.Lantern = SmithWork.LanternWanted(world, town, p => have.GetValueOrDefault(p));
            foreach (var kind in ToolKinds) state.Users[kind] = SmithWork.Users(world, town, kind);
            foreach (var (code, stack) in seen)
                if (SmithWork.IsChunk(stack)) state.Chunks[code] = Math.Max(1, (stack.ItemAttributes?["metalUnits"].AsInt(10) ?? 10) / 5);
        }

        state.Coatless = Tailoring.Coatless(town).Select(n => n.Id).ToList();
        state.Quern = town.Quern != null;
        state.Water = WaterWork.Source(world, town) != null;
        TanningWork.Sync(world, town);
        var barrels = TanningWork.Read(world, town);
        foreach (var (use, read) in barrels)
        {
            var at = town.Barrels[use].At;
            if (ba.GetBlockEntity(new BlockPos(at.X, at.Y, at.Z)) is not BlockEntityBarrel barrel) continue;
            double left = barrel.Sealed && barrel.CurrentRecipe is { } recipe ? barrel.SealedSinceTotalHours + recipe.SealHours - world.Calendar.TotalHours : 0;
            state.Barrels.Add(new SleepBarrel
            {
                Use = use, Liquid = read.Liquid, Litres = read.Litres, Solid = read.Solid, Count = barrel.Inventory[0].StackSize, Sealed = barrel.Sealed,
                DaysLeft = (int)Math.Ceiling(Math.Max(0, left) / world.Calendar.HoursPerDay), X = at.X, Y = at.Y, Z = at.Z,
            });
        }

        if (town.Apiary is { } apiary && BeeWork.Keeper(town) != null && BeeWork.Look(ba, apiary) is { } places)
        {
            state.Beekeeper = true;
            foreach (var pos in places.full)
            {
                var hive = new SleepHive { X = pos.X, Y = pos.Y, Z = pos.Z, DaysLeft = SleepTrades.HiveDays };
                if (ba.GetBlockEntity(pos) is BlockEntityBeehive be)
                {
                    var tree = new TreeAttribute();
                    be.ToTreeAttributes(tree);
                    double at = tree.GetDouble("harvestableAtTotalHours");
                    if (be.Harvestable) hive.DaysLeft = 0;
                    else if (at > world.Calendar.TotalHours) hive.DaysLeft = (int)Math.Ceiling((at - world.Calendar.TotalHours) / world.Calendar.HoursPerDay);
                }
                var comb = ba.GetBlock(pos).Drops?.FirstOrDefault(d => d.ResolvedItemstack?.Collectible.Code.Path == "honeycomb");
                if (comb != null) hive.Comb = Math.Max(1, (int)Math.Round(comb.Quantity.avg));
                state.Hives.Add(hive);
            }
        }
    }

    /// <summary>What a raw clay piece is once fired; null when the game makes nothing of it.</summary>
    private string? Burnt(string code) => Stack(code, 1) is { } stack
        && stack.Collectible.CombustibleProps?.SmeltedStack?.ResolvedItemstack?.Collectible.Code is { } into ? into.ToString() : null;

    /// <summary>Digs what was dug of the cellars and sets in what was set; what will not go in is put back in store.</summary>
    private void Cellars(TownData town, SleepState sleep)
    {
        var ba = api.World.BlockAccessor;
        int done = 0, not = 0;
        foreach (var piece in sleep.Cellar.Where(p => p.Done))
        {
            var pos = new BlockPos(piece.X, piece.Y, piece.Z);
            if (piece.Kind == "dig")
            {
                // Only what stood there is cleared: what came of it is in the chests already
                if (ba.GetBlock(pos).Code.ToString() == piece.Block
                    && CellarWork.Work(api, CellarWork.Stage.Dig, pos, Array.Empty<ItemSlot>(), new List<ItemStack>(), p => mod.Digging?.DropsOf(p) ?? Array.Empty<ItemStack>())) done++;
                continue;
            }
            if (Stack(piece.Used, 1) is not { } stack) continue;
            var slot = new DummySlot(stack);
            var stage = piece.Kind switch { "ladder" => CellarWork.Stage.Ladder, "hatch" => CellarWork.Stage.Trapdoor, "container" => CellarWork.Stage.Container, _ => CellarWork.Stage.Door };
            if (ba.GetBlock(pos).Id == 0 && CellarWork.Work(api, stage, pos, new ItemSlot[] { slot }, new List<ItemStack>(), _ => Array.Empty<ItemStack>())) done++;
            else { not++; Stow(town, slot); }
        }
        if (done + not > 0) api.Logger.Notification("[VintageTowns] {0}: {1} step(s) of the cellars done, {2} would not go in", town.Name, done, not);
    }

    private void Crafts(TownData town, SleepState sleep)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        double now = world.Calendar.TotalHours;
        foreach (var (id, kind) in sleep.Coats)
            if (town.Npcs.FirstOrDefault(n => n.Id == id) is { } npc) npc.Coat = kind;

        int barrels = 0;
        foreach (var was in sleep.Barrels.Where(b => b.Changed))
        {
            if (ba.GetBlockEntity(new BlockPos(was.X, was.Y, was.Z)) is not BlockEntityBarrel barrel) continue;
            barrel.Inventory[0].Itemstack = was.Solid == "" ? null : Stack("game:" + was.Solid, was.Count);
            ItemStack? liquid = null;
            string portion = was.Liquid switch
            {
                "water" => "waterportion", "limewater" => "limewaterportion", "borax" => "dilutedboraxportion",
                "weaktannin" => "weaktanninportion", "strongtannin" => "strongtanninportion", _ => "",
            };
            if (portion != "" && was.Litres > 0 && Stack("game:" + portion, 1) is { } pour)
            {
                pour.StackSize = was.Litres * (int)(BlockLiquidContainerBase.GetContainableProps(pour)?.ItemsPerLitre ?? 100);
                liquid = pour;
            }
            barrel.Inventory[1].Itemstack = liquid;
            barrel.Inventory[0].MarkDirty();
            barrel.Inventory[1].MarkDirty();
            var tree = new TreeAttribute();
            barrel.ToTreeAttributes(tree);
            tree.SetBool("sealed", was.Sealed);
            // Sealed asleep, it has already soaked for part of its time
            if (was.Sealed) tree.SetDouble("sealedSinceTotalHours", now);
            barrel.FromTreeAttributes(tree, world);
            if (was.Sealed && barrel.CurrentRecipe is { } recipe)
                barrel.SealedSinceTotalHours = now - Math.Max(0, recipe.SealHours - was.DaysLeft * world.Calendar.HoursPerDay);
            barrel.MarkDirty(true);
            barrels++;
        }

        int hives = 0;
        foreach (var was in sleep.Hives.Where(h => h.Taken))
        {
            if (ba.GetBlockEntity(new BlockPos(was.X, was.Y, was.Z)) is not BlockEntityBeehive be) continue;
            var tree = new TreeAttribute();
            be.ToTreeAttributes(tree);
            tree.SetBool("harvestable", false);
            tree.SetDouble("harvestableAtTotalHours", now + Math.Max(1, was.DaysLeft) * world.Calendar.HoursPerDay);
            be.FromTreeAttributes(tree, world);
            be.MarkDirty(true);
            hives++;
        }
        if (sleep.Coats.Count + barrels + hives > 0)
            api.Logger.Notification("[VintageTowns] {0}: {1} coat(s) put on, {2} barrel(s) and {3} skep(s) made to match", town.Name, sleep.Coats.Count, barrels, hives);
    }
}
