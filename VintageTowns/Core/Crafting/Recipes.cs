using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Crafting;

/// <summary>Something a recipe uses up: one or more code patterns (a trailing * matches anything), and how many.</summary>
public record Ingredient(string[] Patterns, int Quantity)
{
    public static Ingredient Of(int quantity, params string[] patterns) => new(patterns, quantity);

    public bool Matches(string code) => Patterns.Any(p => Recipes.Match(p, code));
}

/// <summary>Material tiers (decision 385): basic goods can be made by anyone; metal needs a blacksmith or smelter.</summary>
public enum Tier { Basic, Metal }

/// <summary>
/// One thing a townsperson can make. The numbers come from the game's own recipes (knapping, then the tool grid), so the
/// mini-games are skipped but the real goods are spent. <see cref="Tool"/> is something held and worn, not used up.
/// </summary>
public record Recipe(string Id, string Name, string Output, int Quantity, Ingredient[] Inputs, string? Tool = null, Tier Tier = Tier.Basic, string? Type = null, int Servings = 0)
{
    public bool IsItem => Output.StartsWith("item:");

    /// <summary>The game code of the product, without the item: or block: prefix.</summary>
    public string Code => Output.Substring(Output.IndexOf(':') + 1);
}

/// <summary>The recipes the town knows. Checked against the game by the self-check (SelfCheck.AddRecipeChecks).</summary>
public static class Recipes
{
    // Soil that makes packed earth: poor soils with no fertility (the game's recipe)
    private static readonly string[] PackableSoil = { "game:soil-verylow-none", "game:soil-low-none", "game:soil-medium-none" };

    /// <summary>The woods the game makes planks, rough fences and gates of (decision 544).</summary>
    public static readonly string[] Woods = { "oak", "birch", "pine", "maple", "acacia", "walnut", "kapok", "larch", "redwood", "baldcypress", "aged" };

    public static readonly IReadOnlyList<Recipe> All = WithBronze(new List<Recipe>
    {
        // Stone tools: a flint knapped to a head, then bound to a stick
        new("spear", "Flint spear", "item:game:spear-generic-flint", 1, new[] { Ingredient.Of(1, "game:flint"), Ingredient.Of(1, "game:stick") }),
        // Roasted on a stick; the town has no fire pit yet (decision 512)
        new("cook-redmeat", "Cooked meat", "item:game:redmeat-cooked", 2, new[] { Ingredient.Of(2, "game:redmeat-raw"), Ingredient.Of(1, "game:stick") }),
        new("cook-poultry", "Cooked poultry", "item:game:poultry-cooked", 2, new[] { Ingredient.Of(2, "game:poultry-raw"), Ingredient.Of(1, "game:stick") }),
        new("cook-bushmeat", "Cooked bushmeat", "item:game:bushmeat-cooked", 2, new[] { Ingredient.Of(2, "game:bushmeat-raw"), Ingredient.Of(1, "game:stick") }),
        // As the game makes them: a crude bow is three sticks and three ropes' worth of cattails (decision 514)
        new("bow", "Crude bow", "item:game:bow-crude", 1, new[] { Ingredient.Of(18, "game:cattailtops"), Ingredient.Of(3, "game:stick") }),
        new("arrows", "Flint arrows", "item:game:arrow-crude", 4, new[] { Ingredient.Of(4, "game:flint"), Ingredient.Of(4, "game:stick") }),
        new("trap", "Basket trap", "block:game:baskettrap-reed", 1, new[] { Ingredient.Of(24, "game:cattailtops"), Ingredient.Of(1, "game:stick") }),
        // Shaped here, fired in a pit kiln (decision 521)
        new("pot-blue", "Raw clay pot", "block:game:claypot-blue-raw", 1, new[] { Ingredient.Of(7, "game:clay-blue") }),
        new("pot-red", "Raw clay pot", "block:game:claypot-red-raw", 1, new[] { Ingredient.Of(7, "game:clay-red") }),
        new("pot-fire", "Raw clay pot", "block:game:claypot-fire-raw", 1, new[] { Ingredient.Of(7, "game:clay-fire") }),
        new("jug-blue", "Raw clay jug", "block:game:jug-blue-raw", 1, new[] { Ingredient.Of(6, "game:clay-blue") }),
        new("vessel-blue", "Raw storage vessel", "block:game:storagevessel-blue-raw", 1, new[] { Ingredient.Of(20, "game:clay-blue") }),
        new("jug-red", "Raw clay jug", "block:game:jug-red-raw", 1, new[] { Ingredient.Of(6, "game:clay-red") }),
        new("vessel-red", "Raw storage vessel", "block:game:storagevessel-red-raw", 1, new[] { Ingredient.Of(20, "game:clay-red") }),
        new("jug-fire", "Raw clay jug", "block:game:jug-fire-raw", 1, new[] { Ingredient.Of(6, "game:clay-fire") }),
        new("vessel-fire", "Raw storage vessel", "block:game:storagevessel-fire-raw", 1, new[] { Ingredient.Of(20, "game:clay-fire") }),
        // Split with an axe: one log makes four
        // Smithing (decision 578): the potter shapes what metal is melted in and cast in, and a head cast is hafted
        new("crucible-blue", "Raw crucible", "block:game:crucible-blue-raw", 1, new[] { Ingredient.Of(20, "game:clay-blue") }),
        new("crucible-red", "Raw crucible", "block:game:crucible-red-raw", 1, new[] { Ingredient.Of(20, "game:clay-red") }),
        new("crucible-fire", "Raw crucible", "block:game:crucible-fire-raw", 1, new[] { Ingredient.Of(20, "game:clay-fire") }),
        new("mould-pickaxe-blue", "Raw pickaxe mould", "block:game:toolmold-blue-raw-pickaxe", 1, new[] { Ingredient.Of(12, "game:clay-blue") }),
        new("mould-pickaxe-red", "Raw pickaxe mould", "block:game:toolmold-red-raw-pickaxe", 1, new[] { Ingredient.Of(12, "game:clay-red") }),
        new("mould-pickaxe-fire", "Raw pickaxe mould", "block:game:toolmold-fire-raw-pickaxe", 1, new[] { Ingredient.Of(12, "game:clay-fire") }),
        new("mould-hammer-blue", "Raw hammer mould", "block:game:toolmold-blue-raw-hammer", 1, new[] { Ingredient.Of(12, "game:clay-blue") }),
        new("mould-hammer-red", "Raw hammer mould", "block:game:toolmold-red-raw-hammer", 1, new[] { Ingredient.Of(12, "game:clay-red") }),
        new("mould-hammer-fire", "Raw hammer mould", "block:game:toolmold-fire-raw-hammer", 1, new[] { Ingredient.Of(12, "game:clay-fire") }),
        new("mould-axe-blue", "Raw axe mould", "block:game:toolmold-blue-raw-axe", 1, new[] { Ingredient.Of(12, "game:clay-blue") }),
        new("mould-axe-red", "Raw axe mould", "block:game:toolmold-red-raw-axe", 1, new[] { Ingredient.Of(12, "game:clay-red") }),
        new("mould-axe-fire", "Raw axe mould", "block:game:toolmold-fire-raw-axe", 1, new[] { Ingredient.Of(12, "game:clay-fire") }),
        new("mould-shovel-blue", "Raw shovel mould", "block:game:toolmold-blue-raw-shovel", 1, new[] { Ingredient.Of(12, "game:clay-blue") }),
        new("mould-shovel-red", "Raw shovel mould", "block:game:toolmold-red-raw-shovel", 1, new[] { Ingredient.Of(12, "game:clay-red") }),
        new("mould-shovel-fire", "Raw shovel mould", "block:game:toolmold-fire-raw-shovel", 1, new[] { Ingredient.Of(12, "game:clay-fire") }),
        new("mould-hoe-blue", "Raw hoe mould", "block:game:toolmold-blue-raw-hoe", 1, new[] { Ingredient.Of(12, "game:clay-blue") }),
        new("mould-hoe-red", "Raw hoe mould", "block:game:toolmold-red-raw-hoe", 1, new[] { Ingredient.Of(12, "game:clay-red") }),
        new("mould-hoe-fire", "Raw hoe mould", "block:game:toolmold-fire-raw-hoe", 1, new[] { Ingredient.Of(12, "game:clay-fire") }),
        // Wooden tongs until there are metal ones, and the rope that binds them; querns, once there is a chisel (decision 611)
        // Skeps for the town's bees (decision 613)
        new("skep", "Reed skep", "block:game:skep-reed-empty-east", 1, new[] { Ingredient.Of(16, "game:cattailtops"), Ingredient.Of(2, "game:clay-*") }),
        new("skep-papyrus", "Papyrus skep", "block:game:skep-papyrus-empty-east", 1, new[] { Ingredient.Of(16, "game:papyrustops"), Ingredient.Of(2, "game:clay-*") }),
        // Bags for townspeople, as the game makes them (decision 413)
        new("handbasket", "Hand basket", "item:game:basket-normal-reed", 1, new[] { Ingredient.Of(10, "game:cattailtops") }),
        new("toolrack", "Tool rack", "block:game:toolrack-north", 1, new[] { Ingredient.Of(6, "game:stick") }),
        new("backpack", "Leather backpack", "item:game:backpack-normal", 1, new[] { Ingredient.Of(8, "game:leather-normal-plain") }),
        new("handbasket-papyrus", "Papyrus hand basket", "item:game:basket-normal-papyrus", 1, new[] { Ingredient.Of(10, "game:papyrustops") }),
        new("linensack", "Linen sack", "item:game:linensack", 1, new[] { Ingredient.Of(1, "game:flaxtwine"), Ingredient.Of(1, "game:linen-*") }),
        new("rope", "Rope", "item:game:rope", 1, new[] { Ingredient.Of(6, "game:cattailtops", "game:papyrustops") }),
        new("tongs", "Wooden tongs", "item:game:tongs", 1, new[] { Ingredient.Of(1, "game:rope"), Ingredient.Of(6, "game:stick") }),
        new("quern-granite", "Granite quern", "block:game:quern-granite", 1, new[] { Ingredient.Of(16, "game:stone-granite"), Ingredient.Of(2, "game:stick") }, Tool: "chisel", Tier: Tier.Metal),
        new("quern-andesite", "Andesite quern", "block:game:quern-andesite", 1, new[] { Ingredient.Of(16, "game:stone-andesite"), Ingredient.Of(2, "game:stick") }, Tool: "chisel", Tier: Tier.Metal),
        new("quern-basalt", "Basalt quern", "block:game:quern-basalt", 1, new[] { Ingredient.Of(16, "game:stone-basalt"), Ingredient.Of(2, "game:stick") }, Tool: "chisel", Tier: Tier.Metal),
        new("quern-peridotite", "Peridotite quern", "block:game:quern-peridotite", 1, new[] { Ingredient.Of(16, "game:stone-peridotite"), Ingredient.Of(2, "game:stick") }, Tool: "chisel", Tier: Tier.Metal),
        // What is worked at the anvil, put together (decision 597)
        new("copper-saw", "Copper saw", "item:game:saw-copper", 1, new[] { Ingredient.Of(1, "game:sawblade-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-spear", "Copper spear", "item:game:spear-generic-copper", 1, new[] { Ingredient.Of(1, "game:spearhead-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-arrow", "Copper arrow", "item:game:arrow-copper", 1, new[] { Ingredient.Of(1, "game:arrowhead-copper"), Ingredient.Of(1, "game:stick"), Ingredient.Of(1, "game:feather") }, Tier: Tier.Metal),
        new("copper-knife", "Copper knife", "item:game:knife-generic-copper", 1, new[] { Ingredient.Of(1, "game:knifeblade-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-scythe", "Copper scythe", "item:game:scythe-copper", 1, new[] { Ingredient.Of(1, "game:scythehead-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-cleaver", "Copper cleaver", "item:game:cleaver-copper", 1, new[] { Ingredient.Of(1, "game:cleaverhead-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        // Armour for those who go out: lamellae on a pelt, and helmets of worked metal
        new("lamellar-head", "Copper lamellar helmet", "item:game:armor-head-lamellar-copper", 1, new[] { Ingredient.Of(3, "game:metallamellae-copper"), Ingredient.Of(1, "game:hide-pelt-*") }),
        new("lamellar-body", "Copper lamellar body armour", "item:game:armor-body-lamellar-copper", 1, new[] { Ingredient.Of(11, "game:metallamellae-copper"), Ingredient.Of(4, "game:hide-pelt-small") }),
        new("lamellar-legs", "Copper lamellar leg armour", "item:game:armor-legs-lamellar-copper", 1, new[] { Ingredient.Of(5, "game:metallamellae-copper"), Ingredient.Of(4, "game:hide-pelt-small") }),
        new("chain-head", "Copper chain helmet", "item:game:armor-head-chain-copper", 1, new[] { Ingredient.Of(3, "game:metalchain-copper") }),
        new("plate-head", "Copper plate helmet", "item:game:armor-head-plate-copper", 1, new[] { Ingredient.Of(3, "game:metalplate-copper"), Ingredient.Of(1, "game:armor-head-chain-copper"), Ingredient.Of(2, "game:leather-normal-plain") }),
        new("scale-head", "Copper scale helmet", "item:game:armor-head-scale-copper", 1, new[] { Ingredient.Of(2, "game:metalscale-copper"), Ingredient.Of(1, "game:armor-head-chain-copper"), Ingredient.Of(2, "game:leather-normal-plain") }),
        // A raw hide worked with fat cures into a pelt where it lies
        new("pelt-small", "Oiled small hides", "item:game:hide-oiled-small", 4, new[] { Ingredient.Of(4, "game:hide-raw-small"), Ingredient.Of(1, "game:fat-rendered") }),
        new("pelt-medium", "Oiled hides", "item:game:hide-oiled-medium", 2, new[] { Ingredient.Of(2, "game:hide-raw-medium"), Ingredient.Of(1, "game:fat-rendered") }),
        new("pelt-large", "Oiled large hide", "item:game:hide-oiled-large", 1, new[] { Ingredient.Of(1, "game:hide-raw-large"), Ingredient.Of(1, "game:fat-rendered") }),
        new("copper-prospectingpick", "Copper prospecting pick", "item:game:prospectingpick-copper", 1, new[] { Ingredient.Of(1, "game:prospectingpickhead-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-blade-falx", "Copper falx", "item:game:blade-falx-copper", 1, new[] { Ingredient.Of(1, "game:bladehead-falx-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-pickaxe", "Copper pickaxe", "item:game:pickaxe-copper", 1, new[] { Ingredient.Of(1, "game:pickaxehead-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-hammer", "Copper hammer", "item:game:hammer-copper", 1, new[] { Ingredient.Of(1, "game:hammerhead-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-axe", "Copper axe", "item:game:axe-felling-copper", 1, new[] { Ingredient.Of(1, "game:axehead-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-shovel", "Copper shovel", "item:game:shovel-copper", 1, new[] { Ingredient.Of(1, "game:shovelhead-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),
        new("copper-hoe", "Copper hoe", "item:game:hoe-copper", 1, new[] { Ingredient.Of(1, "game:hoehead-copper"), Ingredient.Of(1, "game:stick") }, Tier: Tier.Metal),

        // Cloth and leather (decision 579): twine and linen as the game makes them; a hide is tanned with bark, a knife and time
        new("twine", "Flax twine", "item:game:flaxtwine", 1, new[] { Ingredient.Of(4, "game:flaxfibers") }),
        new("linen", "Linen", "block:game:linen-normal-down", 1, new[] { Ingredient.Of(4, "game:flaxtwine") }),
        // Leather is tanned in barrels (decision 603): the knife's part is scraping what the lime water has soaked
        new("scrape-small", "Scraped small hide", "item:game:hide-scraped-small", 1, new[] { Ingredient.Of(1, "game:hide-soaked-small") }, Tool: "knife"),
        new("scrape-medium", "Scraped hide", "item:game:hide-scraped-medium", 1, new[] { Ingredient.Of(1, "game:hide-soaked-medium") }, Tool: "knife"),
        new("scrape-large", "Scraped large hide", "item:game:hide-scraped-large", 1, new[] { Ingredient.Of(1, "game:hide-soaked-large") }, Tool: "knife"),
        new("scrape-huge", "Scraped huge hide", "item:game:hide-scraped-huge", 1, new[] { Ingredient.Of(1, "game:hide-soaked-huge") }, Tool: "knife"),
        new("barrel", "Barrel", "block:game:barrel", 1, new[] { Ingredient.Of(4, "game:stick"), Ingredient.Of(3, "game:plank-*") }, Tier: Tier.Metal),
        // What a coat takes; put on the person rather than made and stored
        new("coat-leather", "Leather coat", "item:game:leather-normal-plain", 1, new[] { Ingredient.Of(2, "game:leather-normal-plain"), Ingredient.Of(1, "game:flaxtwine") }),
        new("coat-linen", "Linen coat", "block:game:linen-normal-down", 1, new[] { Ingredient.Of(2, "game:linen-normal-down"), Ingredient.Of(1, "game:flaxtwine") }),

        new("firewood", "Firewood", "item:game:firewood", 4, new[] { Ingredient.Of(1, "game:log-placed-*-ud") }, Tool: "axe"),
        new("axe", "Flint axe", "item:game:axe-flint", 1, new[] { Ingredient.Of(1, "game:flint"), Ingredient.Of(1, "game:stick") }),
        new("knife", "Flint knife", "item:game:knife-generic-flint", 1, new[] { Ingredient.Of(1, "game:flint"), Ingredient.Of(1, "game:stick") }),
        new("shovel", "Flint shovel", "item:game:shovel-flint", 1, new[] { Ingredient.Of(1, "game:flint"), Ingredient.Of(1, "game:stick") }),
        new("hoe", "Flint hoe", "item:game:hoe-flint", 1, new[] { Ingredient.Of(1, "game:flint"), Ingredient.Of(1, "game:stick") }),

        // Earth: soil, packed, then rammed
        new("packeddirt", "Packed earth", "block:game:packeddirt", 6, new[] { Ingredient.Of(6, PackableSoil) }),
        new("rammed", "Rammed earth", "block:game:rammed-light-plain", 6, new[] { Ingredient.Of(6, "game:packeddirt") }),

        // Light: dry grass bound to a stick (decision 446)
        new("torch", "Torch", "block:game:torch-basic-extinct-up", 1, new[] { Ingredient.Of(2, "game:drygrass"), Ingredient.Of(1, "game:stick") }),

        // Paving for the square
        new("stonepath", "Stone path", "block:game:stonepath-free", 1,
            new[] { Ingredient.Of(4, "game:stone-*"), Ingredient.Of(1, "game:soil-*") }),

        // Grass: dry grass pressed into hay, then hay into roofing and beds
        new("hay", "Hay", "block:game:hay-normal-ud", 1, new[] { Ingredient.Of(8, "game:drygrass") }),
        new("roof", "Thatch roofing", "block:game:slantedroofing-thatch-east-free", 4, new[] { Ingredient.Of(2, "game:hay-normal-ud") }),
        new("ridge", "Thatch roof ridge", "block:game:slantedroofingridge-thatch-ns-free", 4, new[] { Ingredient.Of(3, "game:hay-normal-ud") }),
        new("tip", "Thatch roof tip", "block:game:slantedroofingtip-thatch-free", 4, new[] { Ingredient.Of(4, "game:hay-normal-ud") }),
        new("bed", "Hay bed", "block:game:bed-hay-head-north", 1, new[] { Ingredient.Of(3, "game:hay-normal-ud") }),

        // Ladders for climbing out of dig pits: seven sticks make three
        new("ladder", "Stick ladders", "block:game:ladder-stick-north", 3, new[] { Ingredient.Of(7, "game:stick") }),

        // Reed chests (decision 432): 24 tops of one kind of reed, no tools or metal
        new("basket", "Reed chest", "block:game:stationarybasket-east", 1, new[] { Ingredient.Of(24, "game:cattailtops") }, Type: "reed"),
        // For a town with no cattails or papyrus: the same chest, woven of sticks and dry grass (decision 528)
        new("basket-sticks", "Stick and grass chest", "block:game:stationarybasket-east", 1,
            new[] { Ingredient.Of(16, "game:stick"), Ingredient.Of(32, "game:drygrass", "game:thatch") }, Type: "reed"),
        new("basket-papyrus", "Papyrus chest", "block:game:stationarybasket-east", 1, new[] { Ingredient.Of(24, "game:papyrustops") }, Type: "papyrus"),

        // A wooden chest, the game's own recipe: the nails are metal, so the town needs to have been given some (decision 485)
        new("chest", "Wooden chest", "block:game:chest-east", 1,
            new[] { Ingredient.Of(8, "game:plank-*"), Ingredient.Of(1, "game:metalnailsandstrips-*") }, Tier: Tier.Metal, Type: "normal-generic"),

        // Light for the homes (decision 614): beeswax round a flax wick, and a copper lantern glazed with clear quartz
        new("candle", "Candle", "item:game:candle", 1, new[] { Ingredient.Of(3, "game:beeswax"), Ingredient.Of(1, "game:flaxfibers") }),
        new("lantern-copper", "Copper lantern", "block:game:lantern-large-up", 1,
            new[] { Ingredient.Of(4, "game:clearquartz"), Ingredient.Of(1, "game:candle"), Ingredient.Of(1, "game:metalplate-copper"),
                Ingredient.Of(8, "game:metalnailsandstrips-copper") }, Type: "copper"),

        // A crude door: two logs and three sticks, worked with an axe
        new("door", "Crude door", "block:game:door-crude", 1,
            new[] { Ingredient.Of(2, "game:log-placed-*-ud"), Ingredient.Of(3, "game:stick") }, Tool: "axe"),

        // Sawing: one placed log makes 12 planks (the game's own recipe). Every saw is metal, so this waits for the town to hold a saw
    }.Concat(new[] { "blue", "fire", "earthyorange" }.Select(c =>
        // A clay lamp filled with rendered fat (decision 595); red clay fires to earthyorange
        new Recipe("lit-lamp-" + c, "Clay lamp", "block:game:oillamp-" + c + "-up", 1, new[] { Ingredient.Of(1, "game:oillamp-genie-" + c + "-fired"), Ingredient.Of(1, "game:fat-rendered") })))
        .Concat(Tiles.Colours.SelectMany(c => new[]
        {
            new Recipe("tile-" + c, "Tile roofing", "block:game:slantedroofing-" + c + "clay-east-free", 2, new[] { Ingredient.Of(3, "game:shingle-burned-" + c) }),
            new Recipe("tileridge-" + c, "Tile roof ridge", "block:game:slantedroofingridge-" + c + "clay-ns-free", 2, new[] { Ingredient.Of(3, "game:shingle-burned-" + c) }),
        }))
        .Concat(new[] { "blue", "red", "fire" }.SelectMany(c => new[]
        {
            new Recipe("shingle-" + c, "Raw shingles", "item:game:shingle-raw-" + c, 12, new[] { Ingredient.Of(4, "game:clay-" + c) }),
            // The household wares and the new moulds (decision 595)
            new Recipe("bowl-" + c, "Raw clay bowl", "block:game:bowl-" + c + "-raw", 1, new[] { Ingredient.Of(2, "game:clay-" + c) }),
            new Recipe("crock-" + c, "Raw crock", "block:game:crock-" + c + "-raw", 1, new[] { Ingredient.Of(4, "game:clay-" + c) }),
            new Recipe("can-" + c, "Raw watering can", "block:game:wateringcan-" + c + "-raw", 1, new[] { Ingredient.Of(11, "game:clay-" + c) }),
            new Recipe("lamp-" + c, "Raw clay lamp", "block:game:oillamp-genie-" + c + "-raw", 1, new[] { Ingredient.Of(2, "game:clay-" + c) }),
            new Recipe("ingotmold-" + c, "Raw ingot mould", "block:game:ingotmold-" + c + "-raw", 1, new[] { Ingredient.Of(4, "game:clay-" + c) }),
            new Recipe("mould-prospectingpick-" + c, "Raw prospecting pick mould", "block:game:toolmold-" + c + "-raw-prospectingpick", 1, new[] { Ingredient.Of(12, "game:clay-" + c) }),
            new Recipe("mould-blade-falx-" + c, "Raw falx mould", "block:game:toolmold-" + c + "-raw-blade-falx", 1, new[] { Ingredient.Of(12, "game:clay-" + c) }),
            new Recipe("mould-lamellae-" + c, "Raw armour plate mould", "block:game:toolmold-" + c + "-raw-lamellae", 1, new[] { Ingredient.Of(9, "game:clay-" + c) }),
            new Recipe("mould-anvil-" + c, "Raw anvil mould", "block:game:toolmold-" + c + "-raw-anvil", 1, new[] { Ingredient.Of(25, "game:clay-" + c) }),
        })).Concat(Woods.Select(w =>
        new Recipe("planks-" + w, "Planks (" + w + ")", "item:game:plank-" + w, 12, new[] { Ingredient.Of(1, "game:log-placed-" + w + "-ud") }, Tool: "saw", Tier: Tier.Metal)))
        // Crates, the game's own recipe, for what is dug: sixteen planks of one wood and a saw (decision 594)
        .Concat(Woods.Where(w => w != "aged").Select(w =>
            new Recipe("crate-" + w, "Crate (" + w + ")", "block:game:crate", 1, new[] { Ingredient.Of(16, "game:plank-" + w) }, Tool: "saw", Tier: Tier.Metal, Type: "wood-" + w)))
        // Rough-hewn fences and gates need only logs, sticks and an axe (decision 463)
        .Concat(Woods.SelectMany(w => new[]
        {
            new Recipe("fence-" + w, "Rough fence (" + w + ")", "block:game:roughhewnfence-" + w + "-ew-free", 8,
                new[] { Ingredient.Of(2, "game:log-placed-" + w + "-ud"), Ingredient.Of(2, "game:stick") }, Tool: "axe"),
            new Recipe("gate-" + w, "Rough gate (" + w + ")", "block:game:roughhewnfencegate-" + w + "-n-closed-free", 2,
                new[] { Ingredient.Of(4, "game:log-placed-" + w + "-ud"), Ingredient.Of(4, "game:stick") }, Tool: "axe"),
        }))
        // Stone walls (decision 631)
        .Concat(Masonry.Rocks.Select(r => new Recipe("cobble-" + r, "Cobblestone", "block:game:cobblestone-" + r, Masonry.BlocksEach,
            new[] { Ingredient.Of(Masonry.StonesEach, "game:stone-" + r), Ingredient.Of(Masonry.ClayEach, "game:clay-*") })))
        // Brick walls (decision 632): raw bricks for the potter, then lime, mortar and brickwork
        .Concat(Brickwork.Kinds.SelectMany(k => new[]
        {
            new Recipe("brick-" + k.clay, "Raw bricks", "item:game:rawbrick-" + k.clay, 4, new[] { Ingredient.Of(16, "game:clay-" + k.clay) }),
            new Recipe("brickwork-" + k.brick, "Brickwork", "block:game:" + k.block, Brickwork.BlocksEach,
                new[] { Ingredient.Of(Brickwork.BricksEach, "game:burnedbrick-" + k.brick), Ingredient.Of(1, "game:mortar") }),
        }))
        .Concat(new[]
        {
            new Recipe("lime", "Lime", "item:game:lime", 4, new[] { Ingredient.Of(4, Brickwork.LimeStones.Select(s => "game:" + s).ToArray()) }),
            new Recipe("lime-shells", "Lime", "item:game:lime", 4, new[] { Ingredient.Of(2, "game:seashell-*") }),
            new Recipe("quicklime", "Quicklime", "item:game:quicklime", 2, new[] { Ingredient.Of(4, "game:lime"), Ingredient.Of(1, "game:firewood") }),
            // The barrel steps are skipped, the quantities kept: a measure of slaked lime and sand makes four mortar
            new Recipe("mortar", "Mortar", "item:game:mortar", 4, new[] { Ingredient.Of(1, "game:quicklime"), Ingredient.Of(1, "game:sand-*") }),
        })
        .ToList());

    /// <summary>Everything hafted in copper is hafted the same way in each bronze (decision 611).</summary>
    private static List<Recipe> WithBronze(List<Recipe> all)
    {
        var bronze = all.Where(r => r.Id.StartsWith("copper-") && r.Tier == Tier.Metal).SelectMany(r => Metals.Bronzes.Select(m => r with
        {
            Id = m + r.Id.Substring("copper".Length),
            Name = (m == "tinbronze" ? "Tin bronze" : m == "bismuthbronze" ? "Bismuth bronze" : "Black bronze") + r.Name.Substring("Copper".Length),
            Output = r.Output.Replace("-copper", "-" + m),
            Inputs = r.Inputs.Select(i => new Ingredient(i.Patterns.Select(p => p.Replace("-copper", "-" + m)).ToArray(), i.Quantity)).ToArray(),
        })).ToList();
        all.AddRange(bronze);
        return all;
    }

    /// <summary>
    /// Cobblestone from stones alone (decision 644). Not one of <see cref="All"/>: only a builder makes it, and only for a town
    /// with no clay near home.
    /// </summary>
    public static Recipe DryCobble(string rock) => new("drycobble-" + rock, "Cobblestone", "block:game:cobblestone-" + rock, Masonry.BlocksEach,
        new[] { Ingredient.Of(Masonry.StonesEach, "game:stone-" + rock) });

    public static Recipe? Find(string id) => All.FirstOrDefault(r => r.Id == id);

    /// <summary>
    /// The other things the same goods can be made of, as the game has it (decision 544): tule thatch for hay in roofing,
    /// cattails or papyrus for the dry grass of a torch, papyrus for cattails in a bow or a trap, and any knappable rock for
    /// the flint of a tool.
    /// </summary>
    public static IEnumerable<Recipe> OtherWays(Recipe r)
    {
        switch (r.Id)
        {
            case "roof": yield return r with { Inputs = new[] { Ingredient.Of(16, "game:thatch") } }; break;
            case "ridge": yield return r with { Inputs = new[] { Ingredient.Of(24, "game:thatch") } }; break;
            case "tip": yield return r with { Inputs = new[] { Ingredient.Of(32, "game:thatch") } }; break;
            case "torch":
                yield return r with { Inputs = new[] { Ingredient.Of(1, "game:cattailtops"), Ingredient.Of(1, "game:stick") } };
                yield return r with { Inputs = new[] { Ingredient.Of(1, "game:papyrustops"), Ingredient.Of(1, "game:stick") } };
                break;
            case "bow": yield return r with { Inputs = new[] { Ingredient.Of(18, "game:papyrustops"), Ingredient.Of(3, "game:stick") } }; break;
            case "trap":
                yield return r with { Output = "block:game:baskettrap-papyrus", Inputs = new[] { Ingredient.Of(24, "game:papyrustops"), Ingredient.Of(1, "game:stick") } };
                break;
        }
        foreach (var stone in VintageTowns.Core.Bootstrap.InStone(r)) yield return stone;
    }

    /// <summary>The way to make it that the goods in hand allow: the usual one if it can be, else another, else the usual one.</summary>
    public static Recipe Way(Recipe r, IReadOnlyDictionary<string, int> held) =>
        Missing(r, held).Count == 0 ? r : OtherWays(r).FirstOrDefault(o => Missing(o, held).Count == 0) ?? r;

    /// <summary>The recipe that makes a tool the planner asked for ("tool:axe"), if the town can make it.</summary>
    public static Recipe? ForTool(string need) => need.StartsWith("tool:") ? Find(need.Substring(5)) : null;

    /// <summary>Wildcard match: a * stands for any run of characters.</summary>
    public static bool Match(string pattern, string code)
    {
        if (!pattern.Contains('*')) return pattern == code;
        var parts = pattern.Split('*');
        int at = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (i == 0) { if (!code.StartsWith(part, StringComparison.Ordinal)) return false; at = part.Length; continue; }
            int found = code.IndexOf(part, at, StringComparison.Ordinal);
            if (found < 0) return false;
            at = found + part.Length;
            if (i == parts.Length - 1 && part.Length > 0 && !code.EndsWith(part, StringComparison.Ordinal)) return false;
        }
        return true;
    }

    /// <summary>
    /// How many of each input is still missing for one batch, given what the town (and the maker) holds, by code.
    /// Empty means everything is there. Each ingredient is counted from the first of its patterns that has any.
    /// </summary>
    public static List<(Ingredient need, int missing)> Missing(Recipe recipe, IReadOnlyDictionary<string, int> held)
    {
        var result = new List<(Ingredient, int)>();
        foreach (var ing in recipe.Inputs)
        {
            int have = held.Where(kv => ing.Matches(kv.Key)).Sum(kv => kv.Value);
            if (have < ing.Quantity) result.Add((ing, ing.Quantity - have));
        }
        return result;
    }

    /// <summary>The longest chain from raw goods, for an order: what to make first. Orders for goods made from other goods say so.</summary>
    public static IEnumerable<Recipe> MadeFrom(Recipe recipe) =>
        All.Where(r => r.Id != recipe.Id && recipe.Inputs.Any(i => i.Patterns.Any(p => Match(p, r.Code))));
}
