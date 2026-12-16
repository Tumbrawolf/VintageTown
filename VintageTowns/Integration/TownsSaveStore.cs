using System;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using VintageTowns.Core.Data;
using VintageTowns.Core.Persistence;

namespace VintageTowns.Integration;

/// <summary>Saves and loads town data in the world's save file.</summary>
public class TownsSaveStore
{
    private const string SaveKey = "vintagetowns:towns";

    private readonly ICoreServerAPI api;

    public TownsSaveStore(ICoreServerAPI api) => this.api = api;

    public WorldTownsData Load()
    {
        byte[]? bytes = api.WorldManager.SaveGame.GetData(SaveKey);
        var data = bytes == null || bytes.Length == 0
            ? new WorldTownsData()
            : SerializerUtil.Deserialize<WorldTownsData>(bytes);

        foreach (var line in Migrations.Upgrade(data))
        {
            api.Logger.Notification("[VintageTowns] " + line);
        }

        api.Logger.Notification("[VintageTowns] Loaded {0} town(s).", data.Towns.Count);
        return data;
    }

    public void Save(WorldTownsData data)
    {
        data.SchemaVersion = Migrations.CurrentSchemaVersion;
        api.WorldManager.SaveGame.StoreData(SaveKey, SerializerUtil.Serialize(data));
    }
}
