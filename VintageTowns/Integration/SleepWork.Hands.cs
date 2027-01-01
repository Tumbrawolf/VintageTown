using System.Linq;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Sleep;

namespace VintageTowns.Integration;

public sealed partial class SleepWork
{
    /// <summary>How many of the town's grown hands are at each job.</summary>
    private static void CountHands(TownData town, SleepState state)
    {
        int At(params string[] jobs) => town.Npcs.Count(n => !n.Child && jobs.Contains(n.Job));
        state.Farmers = At(Jobs.Farmer);
        state.Woodcutters = At(Jobs.Woodcutter);
        // With nobody to build or dig, somebody spare stands in, as they do when the town is awake
        int standIn = town.Npcs.Any(n => !n.Child) ? 1 : 0;
        state.Builders = System.Math.Max(At(Jobs.Builder), standIn);
        state.Diggers = System.Math.Max(At(Jobs.Digger), standIn);
        state.Miners = At(Jobs.Miner);
        state.Gatherers = At(Jobs.Gatherer);
        state.Hunters = At(Jobs.Hunter);
        state.Helpers = At(Jobs.Builder, Jobs.Digger);
        state.Potters = At(Jobs.Potter);
        state.Smiths = At(Jobs.Smith);
        state.Tailors = At(Jobs.Tailor);
        state.Scouts = At(Jobs.Scout);
        state.Prospectors = At(Jobs.Prospector);
    }
}
