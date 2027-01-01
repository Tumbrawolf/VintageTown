namespace VintageTowns.Core;

/// <summary>Better bags than a hand basket (decision 634): which the town can spare the goods for. Pure rules.</summary>
public static class Bags
{
    public const int SackSlots = 5, BackpackSlots = 6, BackpackLeather = 8, SackFlax = 20;
    /// <summary>Flax kept back for twine and bandages.</summary>
    public const int FlaxSpare = 12;

    /// <summary>
    /// The bag to order for whoever has the fewest extra slots, or null. Coats come first. Flax is counted in fibres: 4 to a
    /// twine, 16 to a linen.
    /// </summary>
    public static string? Upgrade(int fewestSlots, int leather, int flax, bool coatless)
    {
        if (coatless) return null;
        if (fewestSlots < BackpackSlots && leather >= BackpackLeather + Tailoring.LeatherWanted) return "backpack";
        if (fewestSlots < SackSlots && flax >= SackFlax + FlaxSpare) return "linensack";
        return null;
    }
}
