using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
using VintageTowns.Core.Planning;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Talking with townspeople (docs/TALK.md): what they say is picked from lines that are true just now, followed by what is really
/// the case, and they may want something for themselves. The rules are in Core/Talk and Core/Wants.
/// </summary>
public sealed class TalkWork
{
    private const double Reach = 8;
    /// <summary>How long someone stands and listens after the last thing asked.</summary>
    private const int ListensMs = 20_000;

    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;
    private readonly List<TalkLine> lines = new();
    /// <summary>Lines each player has heard, and the news each has been told; kept until the server stops.</summary>
    private readonly Dictionary<string, List<string>> heard = new(), told = new();

    public TalkWork(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        this.api = api;
        this.mod = mod;
        // Every mod's own lines are read together
        foreach (var asset in api.Assets.GetMany("config/talk"))
            if (asset.ToObject<List<TalkLine>>() is { } more) lines.AddRange(more);
        api.Logger.Notification("[VintageTowns] {0} lines of talk", lines.Count);
        api.Network.GetChannel(TownWindow.Channel).SetMessageHandler<AskPacket>((player, p) => Asked(player, p));
    }

    private int Today => (int)api.World.Calendar.TotalDays;

    public void Open(EntityTownsperson who, IServerPlayer player)
    {
        if (mod.Towns.FindNpc(who.TownId, who.NpcId) is not { } found) return;
        Answer(player, who, found.town, found.npc, Talk.Greet);
    }

    private void Asked(IServerPlayer player, AskPacket p)
    {
        if (api.World.GetEntityById(p.EntityId) is not EntityTownsperson who || !who.Alive) return;
        if (p.Topic == "bye") { who.TalkingUntilMs = 0; return; }
        if (player.Entity.Pos.DistanceTo(who.Pos.XYZ) > Reach || mod.Towns.FindNpc(who.TownId, who.NpcId) is not { } found) return;
        var (town, npc) = found;
        if (p.Topic == "books")
        {
            if (town.LeaderId == npc.Id) LibraryWork.Offer(api, player, town);
            return;
        }
        Answer(player, who, town, npc, p.Topic);
    }

    private TalkFacts Facts(EntityTownsperson who, TownData town, NpcData npc, string uid)
    {
        var calendar = api.World.Calendar;
        var pos = who.Pos.AsBlockPos;
        double food = mod.Books?.View(town) is { } view ? view.Stores.FoodDays(town.Npcs.Count, mod.Config.SatietyPerDay) : 10;
        double rain = api.World.BlockAccessor.GetClimateAt(pos, EnumGetClimateMode.NowValues)?.Rainfall ?? 0;
        return new TalkFacts(npc.Job, npc.Steadiness > 0 ? Moods.Word(npc.Mood) : "steady", Standing.Opinion(town, npc, uid), food,
            calendar.GetSeason(pos).ToString().ToLowerInvariant(), rain > 0.1, calendar.HourOfDay >= 18 || calendar.HourOfDay < 6,
            npc.DaysShort >= 1, Mourns(town, npc), town.Site != null && mod.SiteWork?.HasWork(town) == true, npc.Child);
    }

    /// <summary>Whether one of their own name was buried within the season.</summary>
    private bool Mourns(TownData town, NpcData npc) =>
        npc.Family != "" && town.Graves.Any(g => g.Name.EndsWith(" " + npc.Family) && Today - g.Day < 54);

    private bool HasMetal(TownData town, EntityTownsperson who, string tool)
    {
        bool Is(ItemStack? s) => TownCrafting.IsTool(s, tool) && ToolGrade.Metal(s!.Collectible.Code.Path);
        if (Is(who.RightHandItemSlot?.Itemstack) || who.Carry?.Any(s => Is(s.Itemstack)) == true) return true;
        return town.Holdings.Any(at => TownStorage.Inventory(api.World, at)?.Any(s => Is(s.Itemstack)) == true);
    }

    private string WantOf(EntityTownsperson who, TownData town, NpcData npc) =>
        npc.Child ? "" : Wants.Current(npc, Mourns(town, npc), tool => HasMetal(town, who, tool), Today);

    private static List<string> Of(Dictionary<string, List<string>> by, string uid)
    {
        if (!by.TryGetValue(uid, out var list)) by[uid] = list = new List<string>();
        return list;
    }

    private void Answer(IServerPlayer player, EntityTownsperson who, TownData town, NpcData npc, string topic)
    {
        var uid = player.PlayerUID;
        var facts = Facts(who, town, npc, uid);
        var offered = new List<(string key, string label)>();
        string said = topic == "give" ? Give(player, who, town, npc)
            : topic == "join" ? Ask(player, town, npc)
            : topic == "lots" ? Sizes(uid, town, offered)
            : topic.StartsWith("lot:") ? Places(uid, town, topic, offered)
            : topic.StartsWith("take:") ? Take(player, town, topic)
            : Speak(uid, player.PlayerName, who, town, npc, topic, facts);
        // What the vote came to is told by whoever is next spoken to
        if (topic == Talk.Greet && Membership.Of(town, uid) is { Answer.Length: > 0 } told)
        {
            said += " " + told.Answer;
            told.Answer = "";
        }

        // The opinion may just have changed
        double opinion = Standing.Opinion(town, npc, uid);
        var packet = new TalkPacket
        {
            EntityId = who.EntityId,
            Title = npc.Job == "" ? npc.Name : $"{npc.Name}, {npc.Job}",
            You = $"To {npc.Name} you are: {Standing.Word(opinion)}.",
            Said = said.Trim(),
        };
        void Button(string key, string label) { packet.Keys.Add(key); packet.Labels.Add(label); }
        if (offered.Count > 0)
        {
            foreach (var (key, label) in offered) Button(key, label);
            Button(Talk.Greet, "Never mind.");
        }
        else
        {
            foreach (var (key, label) in new[] { (Talk.How, "How are you?"), (Talk.Work, "What is the town working on?"), (Talk.Help, "Anything I can do?"),
                         (Talk.News, "What is the news?"), (Talk.Place, "Tell me about this place.") })
                if (Talk.Open(key, opinion) && (!npc.Child || key == Talk.How)) Button(key, label);
            // A want is shown once it has been told of
            if (!npc.Child && npc.Want != "" && Talk.Open(Talk.News, opinion) && topic is Talk.Help or "give")
                Button("give", $"Give {Wants.Amount(npc.Want)} of what {npc.Name} asked for");
            if (town.LeaderId == npc.Id) Button("books", "Could I have a copy of a book?");
            if (!npc.Child)
            {
                var member = Membership.Of(town, uid);
                if (member?.Joined == true) Button("lots", "I would like a lot of land.");
                else if (member is not { VoteDay: > 0 } && Talk.Open(Talk.News, opinion)) Button("join", "Could I join the town?");
            }
        }

        Listen(who);
        api.Network.GetChannel(TownWindow.Channel).SendPacket(packet, player);
    }

    /// <summary>Asking to be one of them: taken to the others that evening, or turned down at once with the reason.</summary>
    private string Ask(IServerPlayer player, TownData town, NpcData npc)
    {
        if (npc.Child) return "You want a grown one for that.";
        double day = api.World.Calendar.TotalDays;
        int elsewhere = mod.Towns.Towns.Count(t => t.Id != town.Id && Membership.Belongs(t, player.PlayerUID));
        if (Membership.MayNotAsk(town, player.PlayerUID, day, mod.Config.MembersPerTown, elsewhere, mod.Config.TownsPerPlayer) is { } why) return why;
        Membership.Ask(town, player.PlayerUID, player.PlayerName, day);
        TownRegistry.Record(town, day, $"{player.PlayerName} asked to join.");
        return "I will put it to the others. We talk it over this evening. Come back after.";
    }

    private static string Size(LotSize size)
    {
        var (w, d) = Membership.SizeOf(size);
        return $"{size} ({w} by {d})";
    }

    private static string Sizes(string uid, TownData town, List<(string, string)> offered)
    {
        if (Membership.Of(town, uid) is not { Joined: true } member) return "Lots are for our own.";
        var free = new[] { LotSize.Small, LotSize.Medium, LotSize.Large }.Where(s => !Membership.Holds(member, s)).ToList();
        foreach (var size in free)
            foreach (bool hut in new[] { true, false })
                offered.Add(($"lot:{(int)size}:{(hut ? 1 : 0)}", $"{Size(size)}, {(hut ? "with a hut" : "bare")}: {Membership.Price(size, hut)} gears"));
        return free.Count == 0 ? "You have one of each already."
            : "You may have one of each size. Gears, or goods worth as much held in your hand.";
    }

    private string Places(string uid, TownData town, string topic, List<(string, string)> offered)
    {
        var parts = topic.Split(':');
        if (parts.Length != 3 || !int.TryParse(parts[1], out int n) || n is < 0 or > 2) return "";
        var size = (LotSize)n;
        bool hut = parts[2] == "1";
        if (Membership.Of(town, uid) is not { Joined: true } member || Membership.Holds(member, size)) return Sizes(uid, town, offered);
        var places = MemberWork.Offers(api, mod, town, size, hut);
        if (places.Count == 0) return "There is no ground for that just now.";
        var said = new List<string>();
        string[] which = { "first", "second", "third" };
        for (int i = 0; i < places.Count; i++)
        {
            said.Add($"The {which[i]} is {MemberWork.Where(api, town, places[i])}.");
            offered.Add(($"take:{n}:{parts[2]}:{places[i].X}:{places[i].Z}", $"Take the {which[i]}: {Membership.Price(size, hut)} gears"));
        }
        return string.Join(" ", said);
    }

    private string Take(IServerPlayer player, TownData town, string topic)
    {
        var parts = topic.Split(':');
        if (parts.Length != 5 || !int.TryParse(parts[1], out int n) || n is < 0 or > 2
            || !int.TryParse(parts[3], out int x) || !int.TryParse(parts[4], out int z)) return "";
        return MemberWork.Buy(api, mod, player, town, (LotSize)n, parts[2] == "1", x, z);
    }

    /// <summary>What is answered: a line that is true just now, and after it what is really the case.</summary>
    private string Speak(string uid, string playerName, EntityTownsperson who, TownData town, NpcData npc, string topic, TalkFacts facts)
    {
        if (!Talk.Open(topic, facts.Opinion)) return $"{npc.Name} will not speak to you of that.";
        var line = Talk.Pick(lines, topic, facts, Of(heard, uid), api.World.Rand.NextDouble());
        var said = line == null ? "" : Lang.Get("vintagetowns:talk-" + line.Id).Replace("[player]", playerName);
        if (topic == Talk.Work) said += " " + Working(town);
        else if (topic == Talk.Help) said += " " + Helping(who, town, npc, facts);
        else if (topic == Talk.News) said += " " + News(uid, town, npc.Name);
        else if (topic == Talk.Place) said += " " + About(town);
        return said.Trim();
    }

    /// <summary>
    /// Test aid: says everything a few of the town's people would say to someone they like, into the log, since a test run has
    /// no player. False while none of them is there to say it.
    /// </summary>
    public bool Rehearse(TownData town)
    {
        var people = api.World.LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == town.Id)
            .Select(e => (who: e, found: mod.Towns.FindNpc(e.TownId, e.NpcId))).Where(p => p.found != null)
            .OrderBy(p => p.found!.Value.npc.Child).ThenBy(p => p.found!.Value.npc.Id).ToList();
        if (people.Count == 0) return false;
        foreach (var (who, found) in people.Take(3).Concat(people.Where(p => p.found!.Value.npc.Child).Take(1)).Distinct())
        {
            var npc = found!.Value.npc;
            var facts = Facts(who, town, npc, "rehearsal") with { Opinion = 60 };
            foreach (var topic in new[] { Talk.Greet, Talk.How, Talk.Work, Talk.Help, Talk.News, Talk.Place })
                if (!npc.Child || topic is Talk.Greet or Talk.How)
                    api.Logger.Notification("[VintageTowns soak] talk {0} ({1}) {2}: {3}", npc.Name, npc.Job, topic, Speak("rehearsal", "Traveller", who, town, npc, topic, facts));
        }
        return true;
    }

    /// <summary>They stop what they were doing, unless it is food, sleep or someone down, and stand while they are spoken to.</summary>
    private void Listen(EntityTownsperson who)
    {
        who.TalkingUntilMs = api.World.ElapsedMilliseconds + ListensMs;
        if (who.GetBehavior<Vintagestory.GameContent.EntityBehaviorTaskAI>()?.TaskManager is not { } manager) return;
        foreach (var task in manager.ActiveTasksBySlot.OfType<Ai.AiTaskTownBase>().ToList())
            if (task.Interruptible) manager.StopTask(task.GetType());
    }

    private string Working(TownData town)
    {
        var parts = new List<string>();
        if (town.Site != null && mod.SiteWork?.HasWork(town) == true) parts.Add($"We are putting up the {town.Site.Building}.");
        if (mod.Books?.View(town) is { } view && Adviser.Needs(view).FirstOrDefault() is { } need) parts.Add(Pressing(need, view));
        return parts.Count == 0 ? "Keeping fed and keeping the roofs on." : string.Join(" ", parts);
    }

    /// <summary>What presses most, as a townsperson would put it rather than the planner.</summary>
    private static string Pressing(Need need, TownView view)
    {
        if (need.Code == "food")
        {
            double days = view.Stores.FoodDays(view.People.Count, view.SatietyPerDay);
            return $"Food presses most. There is about {days:0} days of it, and we would want {view.Season.FoodDaysWanted():0}.";
        }
        if (need.Code.StartsWith("tool:"))
        {
            var tool = need.Code.Substring("tool:".Length);
            return $"Tools. We could do with another {tool}.";
        }
        return need.Code switch
        {
            "shelter" => "Beds. Not everyone has a roof to sleep under.",
            "seeds" => "Seed. There is a field and nothing to put in it.",
            "storage" => "Room. There is nowhere left to put things.",
            "growth" => "Not much, for once. We might take another in.",
            _ => "",
        };
    }

    private string Helping(EntityTownsperson who, TownData town, NpcData npc, TalkFacts facts)
    {
        var parts = new List<string>();
        if (NoticeWork.Requests(api, town).FirstOrDefault() is { } request)
            parts.Add($"The town wants {request.Amount} {request.Name}. The board in the square pays for it.");
        if (Talk.Open(Talk.News, facts.Opinion) && WantOf(who, town, npc) is { Length: > 0 } want)
            parts.Add($"For myself, I would not turn down {Wants.Words(want)}.");
        return parts.Count == 0 ? "Nothing today. Ask again another time." : string.Join(" ", parts);
    }

    private string News(string uid, TownData town, string speaker)
    {
        var known = Of(told, uid);
        // Not the town's own notes on what is stuck, nor the speaker's doings told back in their own mouth
        var entries = town.History.Where(h => !h.Text.StartsWith("Stalled:") && !h.Text.Contains(speaker)).TakeLast(20).Reverse().ToList();
        if (entries.Count == 0) return "Nothing has happened that you would care about.";
        string Key(HistoryEntry h) => $"{town.Id}|{h.TotalDays:0.00}|{h.Text}";
        var fresh = entries.Where(h => !known.Contains(Key(h))).Take(2).ToList();
        if (fresh.Count == 0) return "You have had all of it from me.";
        known.AddRange(fresh.Select(Key));
        return string.Join(" ", fresh.Select(h => $"Day {h.TotalDays:0}: {Regex.Replace(h.Text, @" \([a-z]+\)", "")}"));
    }

    private string About(TownData town)
    {
        var parts = new List<string>
        {
            $"{town.Name} has stood {Math.Max(0, Today - (int)town.FoundedTotalDays)} days.",
            $"{town.Npcs.Count} of us live here.",
        };
        if (Leaders.Of(town) is { } leader) parts.Add($"{leader.Name} leads.");
        if (town.Graves.Count > 0) parts.Add($"{town.Graves.Count} lie buried.");
        return string.Join(" ", parts);
    }

    /// <summary>The player hands over what this person asked for: food and flowers from the pockets, a tool from the hand.</summary>
    private string Give(IServerPlayer player, EntityTownsperson who, TownData town, NpcData npc)
    {
        var world = api.World;
        var want = npc.Want;
        if (npc.Child || want == "" || !Talk.Open(Talk.News, Standing.Opinion(town, npc, player.PlayerUID))) return "I was not asking for anything.";
        bool tool = want.StartsWith(Wants.ToolPrefix);
        string kind = tool ? want.Substring(Wants.ToolPrefix.Length) : "";
        bool Fits(ItemSlot s) => s.Itemstack?.Collectible?.Code is { Domain: "game" } code && Wants.Accepts(want, code.Path)
            && (!tool || TownCrafting.IsTool(s.Itemstack, kind));
        var active = player.InventoryManager.ActiveHotbarSlot;
        var from = tool ? (active != null && Fits(active) ? new List<ItemSlot> { active } : new List<ItemSlot>())
            : MarketWork.Pockets(player).Where(Fits).ToList();
        int amount = Wants.Amount(want);
        if (from.Sum(s => s.StackSize) < amount)
            return tool ? $"Hold it in your hand, and I will know it: {Wants.Words(want)}." : $"That is not enough. I said {Wants.Words(want)}, and {amount} of it.";

        var brought = Market.Of(from[0].Itemstack!.Collectible.Code.Path);
        if (tool)
        {
            // Into the town's storage, where the one whose work it is will find it
            var goods = new DummySlot(from[0].TakeOut(1));
            from[0].MarkDirty();
            var centre = new Vec3d(town.Center.X, town.Center.Y, town.Center.Z);
            if (TownStorage.FindNearestWithRoomFor(world, town, centre, goods) is { } chest) TownStorage.DepositSlot(world, chest, goods);
            if (!goods.Empty)
            {
                MarketWork.Hand(world, player, goods.Itemstack!);
                return "There is nowhere to hang it just now. Keep hold of it.";
            }
        }
        else
        {
            int left = amount;
            foreach (var slot in from)
            {
                if (left <= 0) break;
                left -= slot.TakeOut(Math.Min(left, slot.StackSize)).StackSize;
                slot.MarkDirty();
            }
        }

        Wants.Met(npc, Today);
        npc.Memories.Add(new MoodMemory { Day = world.Calendar.TotalDays, Effect = 6, What = $"{player.PlayerName} did them a kindness" });
        mod.Standing?.Favour(town, player, npc);
        int gears = tool ? Math.Max(2, brought?.Gears ?? 2) : 1;
        string paid = NoticeWork.Pay(api, player, town, brought, gears);
        api.Logger.Notification("[VintageTowns] {0}: {1} gave {2} {3} and was paid {4}", town.Name, player.PlayerName, npc.Name, Wants.Words(want), paid);
        return $"You remembered. Thank you. Take this for it: {paid}.";
    }
}
