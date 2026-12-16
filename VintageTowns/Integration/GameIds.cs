using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace VintageTowns.Integration;

/// <summary>
/// Named groups of block/item code patterns, loaded from assets/vintagetowns/config/gameids.json.
/// Code asks "is this a natural log?" by group name, never by hard-coded block codes,
/// so a game update that renames blocks is fixed in JSON.
/// </summary>
public class GameIds
{
    public const string AssetPath = "vintagetowns:config/gameids.json";

    private readonly Dictionary<string, AssetLocation[]> groups = new();

    public IReadOnlyDictionary<string, AssetLocation[]> Groups => groups;

    public static GameIds Load(ICoreAPI api)
    {
        var ids = new GameIds();
        var asset = api.Assets.TryGet(new AssetLocation(AssetPath));
        if (asset == null)
        {
            api.Logger.Warning("[VintageTowns] Missing {0}; no game id groups loaded.", AssetPath);
            return ids;
        }

        var root = JObject.Parse(asset.ToText());
        foreach (var prop in root.Properties())
        {
            if (prop.Name.StartsWith("_") || prop.Value is not JArray arr) continue;
            ids.groups[prop.Name] = arr.Select(v => new AssetLocation(v.ToString())).ToArray();
        }
        return ids;
    }

    /// <summary>True if the code matches any pattern in the named group.</summary>
    public bool Matches(string group, AssetLocation? code)
    {
        if (code == null || !groups.TryGetValue(group, out var patterns)) return false;
        foreach (var pattern in patterns)
        {
            if (WildcardUtil.Match(pattern, code)) return true;
        }
        return false;
    }

    public bool IsBlockIn(string group, Block? block) => block != null && Matches(group, block.Code);
}
