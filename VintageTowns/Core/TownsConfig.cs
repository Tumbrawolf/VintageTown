namespace VintageTowns.Core;

/// <summary>
/// Server settings, stored as ModConfig/vintagetowns.json in the game's data folder. A missing
/// setting gets its default here, so new settings appear without breaking old files.
/// </summary>
public class TownsConfig
{
    /// <summary>
    /// Towns fill under fields and building foundations with low-quality soil that doesn't come
    /// from storage. Not strictly realistic, but keeps towns from stalling on dirt hauling.
    /// </summary>
    public bool FreeFillDirt { get; set; } = true;

    /// <summary>The block used for free filling.</summary>
    public string FreeFillBlock { get; set; } = "game:soil-verylow-none";

    /// <summary>Builders put up their own scaffolding (it costs nothing and is removed afterwards).</summary>
    public bool FreeScaffolding { get; set; } = true;
}
