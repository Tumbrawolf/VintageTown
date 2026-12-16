using System;
using System.Collections.Generic;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Persistence;

/// <summary>
/// Upgrades saved data step by step to the current schema version.
/// To change the saved format: bump CurrentSchemaVersion and add a step for the old version.
/// </summary>
public static class Migrations
{
    public const int CurrentSchemaVersion = 1;

    // Key: the version a step upgrades FROM. Each step must leave data at key + 1.
    private static readonly Dictionary<int, Action<WorldTownsData>> Steps = new()
    {
        // Example for the future:
        // [1] = data => { /* fill new fields from old ones */ },
    };

    /// <summary>Returns a list of what was done, for logging.</summary>
    public static List<string> Upgrade(WorldTownsData data)
    {
        var log = new List<string>();

        if (data.SchemaVersion == 0)
        {
            // 0 = data written before versioning existed, or brand new data.
            data.SchemaVersion = 1;
        }

        if (data.SchemaVersion > CurrentSchemaVersion)
        {
            throw new InvalidOperationException(
                $"Saved town data is schema {data.SchemaVersion}, newer than this mod understands " +
                $"({CurrentSchemaVersion}). Update Vintage Towns before loading this world.");
        }

        while (data.SchemaVersion < CurrentSchemaVersion)
        {
            int from = data.SchemaVersion;
            if (!Steps.TryGetValue(from, out var step))
            {
                throw new InvalidOperationException($"No migration from schema {from}.");
            }
            step(data);
            data.SchemaVersion = from + 1;
            log.Add($"Migrated town data from schema {from} to {from + 1}");
        }

        return log;
    }
}
