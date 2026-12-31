using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Ai;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Going down instead of dying, lying until someone comes, and being tended (decision 609). Townspeople come by their own rescue
/// task; a player can carry someone with an empty hand, or bandage them where they lie.
/// </summary>
public class WoundWork
{
    /// <summary>Set on the entity so the client knows not to open anything on a right click.</summary>
    public const string DownAttribute = "vtDown";
    private const string Lying = "sleep";

    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;
    private readonly Dictionary<long, (AiTaskManager tasks, ActionBoolReturn<IAiTask> veto, List<string> anims)> held = new();
    private readonly Dictionary<long, string> carriedBy = new();   // entity to the uid of the player carrying them

    public WoundWork(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        this.api = api;
        this.mod = mod;
    }

    private double Hours => api.World.Calendar.TotalHours;
    private double Today => api.World.Calendar.TotalDays;

    public bool CarriedByPlayer(EntityTownsperson who) => carriedBy.ContainsKey(who.EntityId);

    /// <summary>Instead of dying: down, with time for someone to come. False when they are not anyone's townsperson.</summary>
    public bool Fall(EntityTownsperson who, DamageSource? by)
    {
        if (mod.Towns.FindNpc(who.TownId, who.NpcId) is not { } m) return false;
        if (who.GetBehavior<EntityBehaviorHealth>() is { } health) { health.Health = 1; health.MarkDirty(); }
        if (Wounds.IsDown(m.npc)) return true;
        Wounds.Fall(m.npc, Hours);
        mod.Reservations.ReleaseAll(m.npc.Id);
        Hold(who);

        var at = who.Pos.AsBlockPos;
        var spawn = api.World.DefaultSpawnPosition.AsBlockPos;
        string where = $"{at.X - spawn.X}, {at.Y}, {at.Z - spawn.Z}";
        api.Logger.Notification("[VintageTowns] {0} is badly hurt and down at {1} ({2})", m.npc.Name, where, by?.SourceEntity?.Code?.Path ?? by?.Type.ToString() ?? "unknown");
        TownRegistry.Record(m.town, Today, $"{m.npc.Name} was badly hurt.");
        foreach (var player in api.World.AllOnlinePlayers.OfType<IServerPlayer>())
            if (player.Entity?.Pos.HorDistanceTo(who.Pos.XYZ) <= 200)
                player.SendMessage(GlobalConstants.GeneralChatGroup, $"{m.npc.Name} of {m.town.Name} is badly hurt at {where} and needs help.", EnumChatType.Notification);
        return true;
    }

    /// <summary>A creature still at someone who is down leaves less time to reach them.</summary>
    public void Struck(EntityTownsperson who, DamageSource by)
    {
        if (by.SourceEntity is { } from && GuardWork.NameOf(from) != null && mod.Towns.FindNpc(who.TownId, who.NpcId) is { } m && Wounds.IsDown(m.npc))
            Wounds.Hit(m.npc);
    }

    private void Hold(EntityTownsperson who)
    {
        who.WatchedAttributes.SetBool(DownAttribute, true);
        who.Activity = "badly hurt";
        mod.Walkers?.Cancel(who);
        if (held.ContainsKey(who.EntityId) || who.GetBehavior<EntityBehaviorTaskAI>() is not { } ai) return;
        ActionBoolReturn<IAiTask> veto = _ => false;
        ai.TaskManager.OnShouldExecuteTask += veto;
        ai.TaskManager.StopTasks();
        ai.PathTraverser?.Stop();
        held[who.EntityId] = (ai.TaskManager, veto, VintageTowns.Integration.Ai.AnimationUtil.Start(who, Lying));
    }

    private void Release(EntityTownsperson who)
    {
        who.WatchedAttributes.SetBool(DownAttribute, false);
        carriedBy.Remove(who.EntityId);
        if (!held.Remove(who.EntityId, out var h)) return;
        h.tasks.OnShouldExecuteTask -= h.veto;
        VintageTowns.Integration.Ai.AnimationUtil.Stop(who, h.anims);
    }

    /// <summary>Bandaged: out of danger, and abed for some days.</summary>
    public void Tend(TownData town, NpcData npc, EntityTownsperson who, string by)
    {
        Wounds.Tend(npc, Today);
        Release(who);
        if (who.GetBehavior<EntityBehaviorHealth>() is { } health) { health.Health = health.MaxHealth * 0.4f; health.MarkDirty(); }
        who.Activity = "recovering";
        api.Logger.Notification("[VintageTowns] {0} was tended by {1}, and is recovering", npc.Name, by);
        TownRegistry.Record(town, Today, $"{by} tended {npc.Name}.");
    }

    /// <summary>A right click on someone who is down. True when it was about their hurt.</summary>
    public bool Interact(EntityTownsperson who, EntityAgent byEntity, ItemSlot? slot)
    {
        if (mod.Towns.FindNpc(who.TownId, who.NpcId) is not { } m || !Wounds.IsDown(m.npc)) return false;
        if ((byEntity as EntityPlayer)?.Player is not IServerPlayer player) return true;
        void Say(string text) => player.SendMessage(GlobalConstants.GeneralChatGroup, text, EnumChatType.Notification);
        string path = slot?.Itemstack?.Collectible?.Code?.Path ?? "";
        if (path.StartsWith("bandage") || path.StartsWith("poultice"))
        {
            slot!.TakeOut(1);
            slot.MarkDirty();
            Tend(m.town, m.npc, who, player.PlayerName);
            Say($"You bandaged {m.npc.Name}, who will be a few days recovering.");
        }
        else if (carriedBy.Remove(who.EntityId)) Say($"You set {m.npc.Name} down.");
        else if (slot == null || slot.Empty)
        {
            carriedBy[who.EntityId] = player.PlayerUID;
            Say($"You are carrying {m.npc.Name}. Right click again to set them down, or with a bandage to tend them.");
        }
        else Say($"{m.npc.Name} needs a bandage, or an empty hand to carry them.");
        return true;
    }

    /// <summary>Carried people go where the player carrying them goes.</summary>
    public void Follow()
    {
        foreach (var (id, uid) in carriedBy.ToList())
        {
            if (api.World.GetEntityById(id) is not EntityTownsperson who || api.World.PlayerByUid(uid)?.Entity is not { } carrier) { carriedBy.Remove(id); continue; }
            var at = carrier.Pos.XYZ;
            who.Pos.SetPos(at.X - Math.Sin(carrier.Pos.Yaw) * 0.9, at.Y, at.Z - Math.Cos(carrier.Pos.Yaw) * 0.9);
        }
    }

    /// <summary>Time running out, days abed running out, and people who were down when the world was last saved.</summary>
    public void Tick(TownData town)
    {
        foreach (var npc in town.Npcs.ToList())
        {
            if (!((IServerWorldAccessor)api.World).LoadedEntities.TryGetValue(npc.EntityId, out var e) || e is not EntityTownsperson { Alive: true } who) continue;
            if (Wounds.Lost(npc, Hours))
            {
                Release(who);
                npc.DownUntilHour = 0;
                TownRegistry.Record(town, Today, $"Nobody reached {npc.Name} in time.");
                api.Logger.Notification("[VintageTowns] {0} died of their wounds", npc.Name);
                who.PastHelp = true;
                who.Die();
            }
            else if (Wounds.IsDown(npc))
            {
                if (!held.ContainsKey(who.EntityId)) Hold(who);
            }
            else if (npc.RecoverUntilDay > 0 && !Wounds.Recovering(npc, Today))
            {
                npc.RecoverUntilDay = 0;
                if (who.GetBehavior<EntityBehaviorHealth>() is { } health) { health.Health = health.MaxHealth; health.MarkDirty(); }
                TownRegistry.Record(town, Today, $"{npc.Name} is up and about again.");
                api.Logger.Notification("[VintageTowns] {0} has recovered", npc.Name);
            }
        }
    }
}
