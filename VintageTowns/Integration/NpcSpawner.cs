using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>Creates townspeople: their data in the town, and the entity in the world.</summary>
public class NpcSpawner
{
    public const string NamesAsset = "vintagetowns:config/names.json";

    private readonly ICoreServerAPI api;
    private readonly TownRegistry towns;
    private readonly Dictionary<string, string[]> names = new();

    public NpcSpawner(ICoreServerAPI api, TownRegistry towns)
    {
        this.api = api;
        this.towns = towns;

        var asset = api.Assets.TryGet(new AssetLocation(NamesAsset));
        if (asset != null)
        {
            foreach (var prop in JObject.Parse(asset.ToText()).Properties())
            {
                if (prop.Value is JArray arr) names[prop.Name] = arr.Select(v => v.ToString()).ToArray();
            }
        }
    }

    /// <summary>Gives a family name to anyone in the town who has none yet (decision 640).</summary>
    public void NameFamilies(TownData town)
    {
        if (names.TryGetValue("family", out var pool)) Couples.NameFamilies(town, pool, api.World.Rand.Next);
    }

    public string RandomGender() => api.World.Rand.Next(2) == 0 ? "male" : "female";

    public string RandomName(TownData town, string gender)
    {
        if (!names.TryGetValue(gender, out var pool) || pool.Length == 0) return "Townsperson";
        var used = town.Npcs.Select(n => n.Name).ToHashSet();
        var free = pool.Where(n => !used.Contains(n)).ToArray();
        var from = free.Length > 0 ? free : pool;
        return from[api.World.Rand.Next(from.Length)];
    }

    /// <summary>Adds a new person to the town and spawns them at the given position.</summary>
    public (NpcData npc, Entity? entity) CreateAndSpawn(TownData town, Vec3d pos, string? gender = null,
        bool alwaysActive = false)
    {
        gender ??= RandomGender();
        var npc = towns.AddNpc(town, RandomName(town, gender), gender, api.World.Calendar.TotalHours);
        NameFamilies(town);
        return (npc, Spawn(town, npc, pos, alwaysActive));
    }

    /// <summary>
    /// Spawns the entity for existing NPC data. Returns null if the entity type is missing.
    /// <paramref name="alwaysActive"/> keeps its AI running with no player nearby (testing only;
    /// normally towns use catch-up simulation instead).
    /// </summary>
    public Entity? Spawn(TownData town, NpcData npc, Vec3d pos, bool alwaysActive = false)
    {
        var type = api.World.GetEntityType(new AssetLocation("vintagetowns", "townsperson-" + npc.Gender));
        if (type == null)
        {
            api.Logger.Error("[VintageTowns] Entity type vintagetowns:townsperson-{0} not found.", npc.Gender);
            return null;
        }

        var entity = api.World.ClassRegistry.CreateEntity(type);
        if (entity is EntityTownsperson tp)
        {
            tp.TownId = town.Id;
            tp.NpcId = npc.Id;
        }
        entity.Pos.SetPos(pos);
        if (alwaysActive) entity.AlwaysActive = true;

        api.World.SpawnEntity(entity);
        entity.GetBehavior<EntityBehaviorNameTag>()?.SetName(Couples.FullName(npc));
        npc.EntityId = entity.EntityId;
        return entity;
    }
}
