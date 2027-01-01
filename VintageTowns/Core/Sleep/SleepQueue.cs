using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Sleep;

/// <summary>Whose days are lived through next when many towns sleep (decision 704).</summary>
public static class SleepQueue
{
    public const int Weekly = 7;

    /// <summary>
    /// Those with days to live through, the furthest behind first, so none is left for ever. While the server is slowed, a town
    /// nobody has been to for over a week waits until a week of days has built up.
    /// </summary>
    public static List<T> Due<T>(IEnumerable<T> towns, Func<T, int> behind, Func<T, double> unvisitedDays, bool slowed) =>
        towns.Where(t => behind(t) >= (slowed && unvisitedDays(t) > Weekly ? Weekly : 1)).OrderByDescending(behind).ToList();
}
