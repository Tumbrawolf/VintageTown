using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>Shows on a townsperson the coat the tailor made them (decision 579), with the game's own winter outer garments.</summary>
public static class Wardrobe
{
    public static void Dress(IWorldAccessor world, TownData town)
    {
        foreach (var npc in town.Npcs.Where(n => n.Coat != ""))
        {
            if (((IServerWorldAccessor)world).LoadedEntities.TryGetValue(npc.EntityId, out var e) && e is EntityTownsperson who) Wear(who, npc.Coat);
        }
    }

    public static void Wear(EntityTownsperson who, string coat)
    {
        try
        {
            var slots = who.OutfitSlots;
            var codes = who.OutfitCodes;
            if (slots == null || codes == null) return;
            int at = Array.IndexOf(slots, "upperbodyover");
            if (at < 0 || at >= codes.Length) return;
            string gender = who.Code.Path.EndsWith("-female") ? "female" : "male";
            string code = $"upperbodyover-{gender}-shortsleeve-winter{(coat == "leather" ? 1 : 2)}";
            if (codes[at] == code) return;
            var changed = (string[])codes.Clone();
            changed[at] = code;
            who.OutfitCodes = changed;
            who.MarkShapeModified();
        }
        catch (Exception ex) { who.Api.Logger.Warning("[VintageTowns] Could not show a coat on {0}: {1}", who.GetName(), ex.Message); }
    }
}
