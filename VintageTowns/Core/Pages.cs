using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>One tab of a window: its name and what it says.</summary>
public record Page(string Name, string Text);

public static class Pages
{
    /// <summary>A tab is always there, so the tabs don't move about; an empty one says so.</summary>
    public static Page Of(string name, IEnumerable<string> lines, string empty)
    {
        var text = string.Join("\n", lines).TrimEnd();
        return new Page(name, text == "" ? empty : text);
    }

    /// <summary>All the tabs as one text, for where there is no window.</summary>
    public static string Flat(IEnumerable<Page> pages)
    {
        var all = pages.ToList();
        return all.Count == 1 ? all[0].Text : string.Join("\n", all.Select(p => $"{p.Name}:\n{p.Text}"));
    }
}
