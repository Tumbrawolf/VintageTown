using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// Short-lived claims on work targets (a tree, a crop row) so two townspeople don't go for the
/// same one. Kept in memory only: after a restart everyone simply picks again.
/// </summary>
public class Reservations
{
    private readonly Dictionary<string, (string owner, long untilMs)> claims = new();

    public bool IsTakenByOther(string key, string owner, long nowMs) =>
        claims.TryGetValue(key, out var c) && c.owner != owner && c.untilMs > nowMs;

    /// <summary>Claims (or renews the claim on) <paramref name="key"/>. False if someone else holds it.</summary>
    public bool TryReserve(string key, string owner, long nowMs, long durationMs)
    {
        if (IsTakenByOther(key, owner, nowMs)) return false;
        claims[key] = (owner, nowMs + durationMs);
        return true;
    }

    /// <summary>Takes the claim over whoever holds it, for a set time (to keep everyone off a target for a while).</summary>
    public void Force(string key, string owner, long nowMs, long durationMs) => claims[key] = (owner, nowMs + durationMs);

    public void Release(string key, string owner)
    {
        if (claims.TryGetValue(key, out var c) && c.owner == owner) claims.Remove(key);
    }

    public void ReleaseAll(string owner)
    {
        foreach (var key in claims.Where(kv => kv.Value.owner == owner).Select(kv => kv.Key).ToList())
        {
            claims.Remove(key);
        }
    }
}
