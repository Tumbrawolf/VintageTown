using System;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>People are badly hurt first, and die only if not helped in time (decision 609). Pure rules.</summary>
public static class Wounds
{
    /// <summary>Game hours someone lies before it is too late, what each further hit from a creature takes off that, and days abed once tended.</summary>
    public const double DownHours = 2, HitHours = 0.25, RecoveryDays = 3;

    public static bool IsDown(NpcData npc) => npc.DownUntilHour > 0;
    public static bool Recovering(NpcData npc, double today) => npc.RecoverUntilDay > today;
    /// <summary>Down or recovering: no work, no watch, no carrying anyone else.</summary>
    public static bool Laid(NpcData npc, double today) => IsDown(npc) || Recovering(npc, today);

    public static void Fall(NpcData npc, double nowHours)
    {
        npc.DownUntilHour = nowHours + DownHours;
        npc.RecoverUntilDay = 0;
    }

    public static void Hit(NpcData npc) => npc.DownUntilHour -= HitHours;

    public static bool Lost(NpcData npc, double nowHours) => IsDown(npc) && nowHours >= npc.DownUntilHour;

    public static void Tend(NpcData npc, double today)
    {
        npc.DownUntilHour = 0;
        npc.RecoverUntilDay = today + RecoveryDays;
    }

    /// <summary>What to say of them beside their name, or null when they are well.</summary>
    public static string? State(NpcData npc, double nowHours, double today)
    {
        if (IsDown(npc))
        {
            int minutes = Math.Max(0, (int)Math.Ceiling((npc.DownUntilHour - nowHours) * 60));
            return $"badly hurt, {minutes / 60}h {minutes % 60:00}m left";
        }
        return Recovering(npc, today) ? "recovering" : null;
    }
}
