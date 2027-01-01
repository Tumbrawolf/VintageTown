using System;
using System.Collections.Generic;

namespace VintageTowns.Core.Sleep;

/// <summary>
/// A sleeping town's cellar digging (decision 668): what was left of its cellars was listed as it fell asleep, and the diggers work
/// down the list, each block dug, ladder hung, hatch laid, container set and door hung in turn.
/// </summary>
public static class SleepCellar
{
    /// <summary>Returns the pieces done, which come out of the diggers' day.</summary>
    public static int Run(Ledger ledger, SleepTown town, int budget)
    {
        int done = 0;
        foreach (var piece in town.Cellar)
        {
            if (done >= budget) break;
            if (piece.Done) continue;
            if (!Supply(ledger, piece)) break;   // the next step waits for this one
            foreach (var (item, count) in piece.Yield) ledger.Add(item, count);
            piece.Done = true;
            done++;
        }
        return done;
    }

    private static bool Supply(Ledger ledger, SleepPiece piece)
    {
        string? code;
        switch (piece.Kind)
        {
            case "dig":
                return true;
            case "ladder":
                code = SleepSupply.TakeOne(ledger, c => c.StartsWith("game:ladder-"));
                break;
            case "hatch":
                if (SleepSupply.Held(ledger, "game:hay-normal-ud") == 0 && SleepSupply.Held(ledger, "game:trapdoor-solid-*") == 0) SleepSupply.Craft(ledger, "hay");
                code = SleepSupply.TakeOne(ledger, c => c.StartsWith("game:hay-normal") || c.StartsWith("game:trapdoor-solid-"));
                break;
            case "container":
                code = SleepSupply.TakeOne(ledger, IsContainer);
                break;
            case "cellar-door":
                if (SleepSupply.Held(ledger, "game:door-crude") == 0) SleepSupply.Craft(ledger, "door");
                code = SleepSupply.TakeOne(ledger, c => c == "game:door-crude");
                break;
            default:
                return false;
        }
        if (code == null) return false;
        piece.Used = code;
        piece.Amount = 1;
        return true;
    }

    private static bool IsContainer(string code) => code.StartsWith("game:chest-") || code.StartsWith("game:stationarybasket-")
        || code.StartsWith("game:storagevessel-") && !code.EndsWith("-raw");
}
