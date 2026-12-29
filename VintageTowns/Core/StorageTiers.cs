namespace VintageTowns.Core;

/// <summary>
/// The town's containers from worst to best (decision 485): reed and papyrus chests, then storage vessels of any colour, then wooden
/// chests of any kind. The town only ever swaps one for a better one.
/// </summary>
public static class StorageTiers
{
    public const int Reed = 1, Vessel = 2, Wood = 3;

    /// <summary>The tier of a game block by its code path; 0 for anything that is not on the ladder (trunks, unfired vessels).</summary>
    public static int Of(string? path) =>
        path == null ? 0
        : path.StartsWith("stationarybasket-") ? Reed
        : path.StartsWith("storagevessel-") && !path.EndsWith("-raw") ? Vessel
        : path.StartsWith("chest-") || path.StartsWith("labeledchest") ? Wood
        : 0;
}
