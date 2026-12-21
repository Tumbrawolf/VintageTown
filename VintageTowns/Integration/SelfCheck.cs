using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VintageTowns.Integration;

/// <summary>
/// Checks every assumption the mod makes about the game (see docs/COMPATIBILITY.md, rule 4).
/// A failed check turns off only the feature it belongs to; the rest of the mod keeps running.
/// </summary>
public class SelfCheck
{
    public record Result(string Feature, string Name, bool Ok, string Detail);

    private record Check(string Feature, string Name, Func<string?> Run);

    private readonly List<Check> checks = new();
    private readonly HashSet<string> failedFeatures = new();

    public IReadOnlyList<Result> LastResults { get; private set; } = Array.Empty<Result>();

    /// <summary>
    /// Registers a check. <paramref name="run"/> returns null when fine, or a problem description.
    /// </summary>
    public void Add(string feature, string name, Func<string?> run) => checks.Add(new Check(feature, name, run));

    public bool IsAvailable(string feature) => !failedFeatures.Contains(feature);

    /// <summary>Adds one check per game id group: every pattern must match at least one block or item.</summary>
    public void AddGameIdChecks(ICoreAPI api, GameIds ids)
    {
        foreach (var (group, patterns) in ids.Groups)
        {
            Add("gameids:" + group, $"Game ids '{group}'", () =>
            {
                var missing = patterns
                    .Where(p => api.World.SearchBlocks(p).Length == 0 && api.World.SearchItems(p).Length == 0)
                    .Select(p => p.ToString())
                    .ToList();
                return missing.Count == 0 ? null : "No block or item matches: " + string.Join(", ", missing);
            });
        }
    }

    /// <summary>
    /// Adds a check that each of these things can be crafted: a grid recipe whose output is the block or item.
    /// Item codes are matched exactly (the first output of a recipe), so a wrong name shows by name.
    /// </summary>
    public void AddRecipeChecks(ICoreAPI api, string feature, string name, params string[] outputCodes)
    {
        Add(feature, name, () =>
        {
            var made = new HashSet<string>();
            foreach (var r in api.World.GridRecipes)
            {
                var code = r.Output?.Code?.ToString();
                if (code != null) made.Add(code);
            }
            var missing = outputCodes.Where(c => !made.Contains(c)).ToList();
            return missing.Count == 0 ? null : "No grid recipe makes: " + string.Join(", ", missing);
        });
    }

    public IReadOnlyList<Result> Run(ILogger logger)
    {
        failedFeatures.Clear();
        var results = new List<Result>();

        foreach (var check in checks)
        {
            string? problem;
            try
            {
                problem = check.Run();
            }
            catch (Exception e)
            {
                problem = "Check threw " + e.GetType().Name + ": " + e.Message;
            }

            bool ok = problem == null;
            results.Add(new Result(check.Feature, check.Name, ok, problem ?? "OK"));
            if (!ok)
            {
                failedFeatures.Add(check.Feature);
                logger.Warning("[VintageTowns] Self-check failed: {0} ({1}). Feature '{2}' disabled.",
                    check.Name, problem, check.Feature);
            }
        }

        int failed = results.Count(r => !r.Ok);
        if (failed == 0) logger.Notification("[VintageTowns] Self-check passed ({0} checks).", results.Count);
        else logger.Warning("[VintageTowns] Self-check: {0} of {1} checks failed.", failed, results.Count);

        LastResults = results;
        return results;
    }
}
