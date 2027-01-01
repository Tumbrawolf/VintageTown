using System;

namespace VintageTowns.Core.Sleep;

/// <summary>
/// A sleeping town's road work (decision 671): the cells still to be paved, levelled, cleared or bridged were listed as it fell
/// asleep, and the diggers do them out of the same day's work as their digging, with the stores' materials.
/// </summary>
public static class SleepRoads
{
    /// <summary>Returns the cells done. One whose material is lacking is passed over: others may still be done.</summary>
    public static int Run(Ledger ledger, SleepTown town, int budget)
    {
        int done = 0;
        foreach (var piece in town.Roads)
        {
            if (done >= budget) break;
            if (piece.Done || !Supply(ledger, piece)) continue;
            foreach (var (item, count) in piece.Yield) ledger.Add(item, count);
            piece.Done = true;
            done++;
        }
        return done;
    }

    private static bool Supply(Ledger ledger, SleepPiece piece)
    {
        switch (piece.Kind)
        {
            case "tidy":
                return true;
            case "road":
                int earth = Math.Max(1, piece.Earth);
                while (SleepSupply.Held(ledger, "game:packeddirt") < earth && SleepSupply.Craft(ledger, "packeddirt")) { }
                return SleepBuilding.Take(ledger, piece, "game:packeddirt", earth);
            case "road-stone":
                return SleepBuilding.Take(ledger, piece, "game:stonepath-*", 1);
            case "bridge":
                return SleepBuilding.Take(ledger, piece, "game:log-placed-*", 1);
            default:
                return false;
        }
    }
}
