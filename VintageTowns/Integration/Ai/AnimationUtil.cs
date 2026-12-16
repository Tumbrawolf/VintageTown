using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// Villagers run animations through a personality layer that renames them: in 1.22.7 the
/// config code "sleep" (animation "lie") runs as "balanced-lie", and StopAnimation("sleep")
/// leaves it running. So we remember which animations a start actually produced and stop those.
/// </summary>
public static class AnimationUtil
{
    /// <summary>Starts <paramref name="code"/> and returns the names it actually runs under.</summary>
    public static List<string> Start(Entity entity, string code)
    {
        var manager = entity.AnimManager;
        var before = new HashSet<string>(manager.ActiveAnimationsByAnimCode.Keys);
        manager.StartAnimation(code);
        var started = manager.ActiveAnimationsByAnimCode.Keys.Where(k => !before.Contains(k)).ToList();
        if (!started.Contains(code)) started.Add(code);
        return started;
    }

    /// <summary>Stops animations returned by <see cref="Start"/>, removing them directly if the manager won't.</summary>
    public static void Stop(Entity entity, IEnumerable<string> names)
    {
        var manager = entity.AnimManager;
        if (manager == null) return;
        foreach (var name in names.ToList())
        {
            manager.StopAnimation(name);
            if (manager.ActiveAnimationsByAnimCode.Remove(name)) manager.AnimationsDirty = true;
        }
    }
}
