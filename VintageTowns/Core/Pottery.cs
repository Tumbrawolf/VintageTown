namespace VintageTowns.Core;

/// <summary>What the town's potter keeps in stock (decision 515). Pure rules.</summary>
public static class Pottery
{
    /// <summary>Four jugs carry water for one source; twice that lets two people work.</summary>
    public const int Jugs = 8, Vessels = 6, ClayWanted = 96;
    private static readonly string[] Clays = { "blue", "red", "fire" };

    /// <summary>The recipes worth trying now, first choice first.</summary>
    public static System.Collections.Generic.IEnumerable<string> Wanted(int jugs, int vessels)
    {
        if (jugs < Jugs) foreach (var c in Clays) yield return "jug-" + c;
        if (vessels < Vessels) foreach (var c in Clays) yield return "vessel-" + c;
    }
}
