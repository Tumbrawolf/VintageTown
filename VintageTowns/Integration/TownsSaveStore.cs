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

    private bool unread;

    public WorldTownsData Load()
    {
        byte[]? bytes = api.WorldManager.SaveGame.GetData(SaveKey);
        WorldTownsData data;
        try
        {
            data = bytes == null || bytes.Length == 0 ? new WorldTownsData() : SerializerUtil.Deserialize<WorldTownsData>(bytes);
        }
        catch (System.Exception e)
        {
            // Saving over what could not be read would lose every town: leave it be until a build that can read it
            unread = true;
            api.Logger.Error("[VintageTowns] The saved towns could not be read and are left untouched. No town will be saved this session: {0}", e);
            return new WorldTownsData();
        }

        foreach (var line in Migrations.Upgrade(data))
        {
            api.Logger.Notification("[VintageTowns] " + line);
        }

        api.Logger.Notification("[VintageTowns] Loaded {0} town(s).", data.Towns.Count);
        return data;
    }

    public void Save(WorldTownsData data)
    {
        if (unread) return;
        data.SchemaVersion = Migrations.CurrentSchemaVersion;
        api.WorldManager.SaveGame.StoreData(SaveKey, SerializerUtil.Serialize(data));
    }
}
