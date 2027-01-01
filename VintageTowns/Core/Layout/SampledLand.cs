using System.Collections.Generic;

namespace VintageTowns.Core.Layout;

/// <summary>Land noted column by column as it is loaded, so that it can still be read once the game has let it go.</summary>
public class SampledLand : ILandSource
{
    private readonly Dictionary<(int x, int z), Column> cols = new();

    public void Note(int x, int z, Column column) => cols[(x, z)] = column;
    public Column Sample(int x, int z) => cols.TryGetValue((x, z), out var c) ? c : default;
}
