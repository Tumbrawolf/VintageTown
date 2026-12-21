using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core.Data;
using VintageTowns.Core.Walking;

namespace VintageTowns.Integration.Walking;

/// <summary>Admin tools for the pathfinder (docs/PATHFINDER.md section 5): a walk test, an obstacle course and a path view.</summary>
public static class WalkTests
{
    private const int PathSlot = 7100;

    /// <summary>Sends a person to the block the player is looking at (standing on top of it), and reports the plan.</summary>
    public static TextCommandResult WalkTo(ICoreServerAPI api, VintageTownsModSystem mod, TextCommandCallingArgs args, TownData town, string person)
    {
        var walkers = mod.Walkers;
        if (walkers == null) return TextCommandResult.Error("The walker isn't ready yet.");
        var npc = town.Npcs.FirstOrDefault(n => string.Equals(n.Name, person, System.StringComparison.OrdinalIgnoreCase));
        if (npc == null) return TextCommandResult.Error($"Nobody named '{person}' in {town.Name}. People: {string.Join(", ", town.Npcs.Select(n => n.Name))}.");
        if (api.World.GetEntityById(npc.EntityId) is not EntityAgent entity) return TextCommandResult.Error($"{npc.Name} isn't loaded; go nearer.");
        var player = args.Caller.Player as IServerPlayer;
        var look = player?.CurrentBlockSelection;
        if (look == null) return TextCommandResult.Error("Look at the block you want them to walk to (they stand on top of it).");
        var goal = new BlockCoord(look.Position.X, look.Position.Y + 1, look.Position.Z);

        var from = walkers.StartOf(entity);
        if (from == null) return TextCommandResult.Error($"{npc.Name} isn't standing anywhere a route can start from.");
        var plan = walkers.Plan(from.Value, goal);
        ShowPath(api, player, plan);
        var sb = new StringBuilder();
        sb.AppendLine($"{npc.Name}: {from} to {goal}");
        if (!plan.Found) { sb.AppendLine("No route: " + plan.Why); return TextCommandResult.Success(sb.ToString()); }
        sb.AppendLine($"Route found: {plan.Steps.Count - 1} steps, cost {plan.Cost:0.#}, {plan.Expanded} places looked at.");
        sb.AppendLine("Moves: " + TownWalkers.Summary(plan));
        long t0 = api.World.ElapsedMilliseconds;
        // The task AI may pull them away; hold them for this test by cancelling their own walk first
        bool ok = walkers.Start(entity, goal, 0, 0.02f,
            () => Tell(player, $"{npc.Name} arrived at {goal} in {(api.World.ElapsedMilliseconds - t0) / 1000.0:0.#} s."),
            () => Tell(player, $"{npc.Name} did NOT arrive at {goal} (stuck; see the server log)."),
            out string why, exclusive: true);
        sb.AppendLine(ok ? "Walking now. A line will say when they arrive or give up." : "Could not start: " + why);
        return TextCommandResult.Success(sb.ToString());
    }

    /// <summary>Sends everyone in the town to the block the player is looking at, all at once: a crowd test for queues and sidestepping.</summary>
    public static TextCommandResult WalkAll(ICoreServerAPI api, VintageTownsModSystem mod, TextCommandCallingArgs args, TownData town)
    {
        var walkers = mod.Walkers;
        if (walkers == null) return TextCommandResult.Error("The walker isn't ready yet.");
        var player = args.Caller.Player as IServerPlayer;
        var look = player?.CurrentBlockSelection;
        if (look == null) return TextCommandResult.Error("Look at the block you want everyone to walk to (they stand on or around it).");
        var goal = new BlockCoord(look.Position.X, look.Position.Y + 1, look.Position.Z);
        long t0 = api.World.ElapsedMilliseconds;
        var lines = new List<string>(); int started = 0;
        foreach (var npc in town.Npcs)
        {
            if (api.World.GetEntityById(npc.EntityId) is not EntityAgent entity) { lines.Add($"{npc.Name}: not loaded"); continue; }
            string name = npc.Name;
            bool ok = walkers.Start(entity, goal, 1, 0.02f,
                () => Tell(player, $"{name} arrived in {(api.World.ElapsedMilliseconds - t0) / 1000.0:0.#} s."),
                () => Tell(player, $"{name} did NOT arrive (see the server log)."),
                out string why, exclusive: true);
            if (ok) started++; else lines.Add($"{name}: {why}");
        }
        lines.Insert(0, $"{started} of {town.Npcs.Count} walking to {goal}. A line says when each arrives.");
        return TextCommandResult.Success(string.Join("\n", lines));
    }

    private static void Tell(IServerPlayer? player, string text) =>
        player?.SendMessage(GlobalConstants.GeneralChatGroup, text, EnumChatType.Notification);

    /// <summary>Marks the planned path with coloured boxes: blue ground, orange climbs, green doors, red drops.</summary>
    public static void ShowPath(ICoreServerAPI api, IServerPlayer? player, WalkPath? plan)
    {
        if (player == null) return;
        var blocks = new List<BlockPos>(); var colours = new List<int>();
        if (plan is { Found: true })
        {
            foreach (var s in plan.Steps)
            {
                blocks.Add(new BlockPos(s.Pos.X, s.Pos.Y - 1, s.Pos.Z));
                colours.Add(s.Move switch
                {
                    Move.Climb => ColorUtil.ToRgba(120, 255, 150, 0),
                    Move.Door => ColorUtil.ToRgba(120, 0, 200, 60),
                    Move.Drop => ColorUtil.ToRgba(120, 255, 40, 40),
                    Move.Wade => ColorUtil.ToRgba(120, 0, 200, 200),
                    _ => ColorUtil.ToRgba(100, 60, 100, 255),
                });
            }
        }
        api.World.HighlightBlocks(player, PathSlot, blocks, colours, Vintagestory.API.Client.EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cubes);
    }

    public static TextCommandResult ClearPath(ICoreServerAPI api, TextCommandCallingArgs args)
    {
        ShowPath(api, args.Caller.Player as IServerPlayer, null);
        return TextCommandResult.Success("Path marks cleared.");
    }

    /// <summary>Builds the obstacle course starting at the player's feet and running east (+x).</summary>
    public static TextCommandResult BuildCourse(ICoreServerAPI api, VintageTownsModSystem mod, TextCommandCallingArgs args)
    {
        var p = args.Caller.Entity?.Pos?.AsBlockPos;
        if (p == null) return TextCommandResult.Error("Stand where you want the course to start.");
        var solid = api.World.GetBlock(new AssetLocation(mod.Config.FreeFillBlock)) ?? api.World.GetBlock(new AssetLocation("game:soil-verylow-none"));
        var ladder = api.World.GetBlock(new AssetLocation("game:ladder-stick-east")) ?? api.World.GetBlock(new AssetLocation("game:ladder-stick-north"));
        if (solid == null) return TextCommandResult.Error("Couldn't find a block to build with.");
        var acc = api.World.BlockAccessor;
        int x0 = p.X, y0 = p.Y, z0 = p.Z;
        void Fill(int xa, int ya, int za, int xb, int yb, int zb, Block? b)
        {
            for (int x = xa; x <= xb; x++) for (int y = ya; y <= yb; y++) for (int z = za; z <= zb; z++)
                acc.SetBlock(b?.Id ?? 0, new BlockPos(x0 + x, y0 + y, z0 + z));
        }
        // clear the air and lay a floor
        Fill(0, -1, -2, 32, -1, 6, solid);
        Fill(0, 0, -2, 32, 8, 6, null);

        Fill(3, 0, 0, 5, 0, 2, solid);                               // a one-block ledge: stepped up
        Fill(8, 0, 0, 10, 3, 2, solid);                              // tower A, with a ladder on its west face
        if (ladder != null) for (int y = 0; y <= 3; y++) acc.SetBlock(ladder.Id, new BlockPos(x0 + 7, y0 + y, z0 + 1));
        Fill(11, 3, 1, 17, 3, 1, solid);                             // a one-wide beam at the top of the tower
        Fill(18, 0, 0, 20, 3, 2, solid);                             // tower B
        Fill(21, 0, 0, 22, 1, 2, solid);                             // a two-block-high landing: planned drops down
        // a hut with an empty doorway for you to put a door in
        Fill(24, -1, 0, 28, -1, 4, solid);
        Fill(24, 0, 0, 28, 2, 4, solid);
        Fill(25, 0, 1, 27, 1, 3, null);
        Fill(24, 0, 2, 24, 1, 2, null);                              // the doorway, on the west wall

        mod.Walkers?.Cancel(null);
        return TextCommandResult.Success(
            $"Course built from {x0}, {y0}, {z0} running east. Features, east of where you stood: " +
            "a one-block ledge (x+3); a tower with a ladder on its west face (x+8..10; ladder at x+7); a one-wide beam across the top " +
            "(x+11..17); a second tower (x+18..20) and a landing (x+21..22) to drop down; a small hut (x+24..28) with an empty " +
            "doorway at x+24, z+2: put a door there. Stand at the start and use 'Walk to looked-at' on the top of each.");
    }

    public static TextCommandResult ToggleOwn(VintageTownsModSystem mod)
    {
        mod.Config.OwnPathfinder = !mod.Config.OwnPathfinder;
        if (!mod.Config.OwnPathfinder) mod.Walkers?.CancelAll();
        return TextCommandResult.Success("Townspeople now use " + (mod.Config.OwnPathfinder ? "OUR pathfinder" : "the game's pathfinder") + " (this session only; the config file is unchanged).");
    }

    public static TextCommandResult ToggleDebug(VintageTownsModSystem mod)
    {
        if (mod.Walkers == null) return TextCommandResult.Error("The walker isn't ready yet.");
        mod.Walkers.Debug = !mod.Walkers.Debug;
        return TextCommandResult.Success("Walk logging " + (mod.Walkers.Debug ? "on" : "off") + ".");
    }
}
