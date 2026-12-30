using System;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Walking;

/// <summary>What a block cell is, as far as walking goes. The game adapter turns real blocks into these.</summary>
[Flags]
public enum Cell
{
    Air = 0,
    Solid = 1,       // full block you can stand on
    Step = 2,        // stairs or slab: solid, and a person walks up it without a jump
    Ladder = 4,      // climbable (ladders and our scaffolding)
    Water = 8,       // water that can be waded; deep or not is decided by what is below it
    Hazard = 16,     // lava, fire, anything that hurts
    Door = 32,       // a closed door or gate that can be opened (passable for people who open doors)
    Road = 64,       // set on the solid block of a road, so people prefer to walk on it
    Unloaded = 128,  // not loaded: never plan through it
    Blocked = 256,   // passable in theory but not for walking: fences, walls of a pit, a person in the way
    Low = 512,       // set with Solid on a block a little under full height (tilled soil, 15/16): standing on it, the next full block up is more than one block higher
}

/// <summary>A small view of the blocks, so route-finding can be tested without the game.</summary>
public interface IWalkWorld
{
    Cell At(int x, int y, int z);
}

public enum Move { Start, Walk, StepUp, Drop, Climb, Door, Wade }

public readonly record struct WalkStep(BlockCoord Pos, Move Move);

public class WalkPath
{
    public bool Found;
    public string Why = "";
    public double Cost;
    public int Expanded;
    public System.Collections.Generic.List<WalkStep> Steps = new();
}

/// <summary>What a walker is able to do. Defaults suit a townsperson.</summary>
public class WalkProfile
{
    public int MaxStepUp = 1;
    public int MaxDrop = 1;   // no planned drops: they hurt (seen in play)
    public bool CanClimb = true;
    public bool OpensDoors = true;
    public bool CanWade = true;
    /// <summary>Set for somebody already out of their depth, so they can walk along the bottom to get out.</summary>
    public bool OutOfDepth;
    public WalkProfile Copy() => (WalkProfile)MemberwiseClone();
    /// <summary>Cost of a step on a road, against 1 for open ground: roads are strongly preferred (decision 318).</summary>
    public double RoadFactor = 0.4;
    public int MaxNodes = 20000;
}
