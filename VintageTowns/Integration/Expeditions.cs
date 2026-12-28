using System.Collections.Generic;

namespace VintageTowns.Integration;

/// <summary>Where townspeople who are away exploring are and are heading, so that land stays loaded under them.</summary>
public static class Expeditions
{
    private static readonly Dictionary<string, (string town, int x, int z, int toX, int toZ)> out_ = new();

    public static void At(string npcId, string townId, int x, int z, int toX, int toZ) => out_[npcId] = (townId, x, z, toX, toZ);
    public static void Home(string npcId) => out_.Remove(npcId);

    public static IEnumerable<(int x, int z)> Places(string townId, ICollection<string> living)
    {
        foreach (var (npc, e) in out_)
        {
            if (e.town != townId || !living.Contains(npc)) continue;
            yield return (e.x, e.z);
            yield return (e.toX, e.toZ);
        }
    }
}
