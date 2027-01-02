using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace VintageTowns.Integration.Entities;

/// <summary>
/// A member of a town. Builds on the game's villager so it gets the villager's body,
/// clothing, animations and voice. Listed in docs/COMPATIBILITY.md (known fragile spots).
/// </summary>
public class EntityTownsperson : EntityVillager
{
    public const string ClassName = "VintageTowns.EntityTownsperson";

    /// <summary>Slots in the bag a townsperson carries goods in (logs, harvest) until delivered.</summary>
    public const int CarrySlots = 16;

    private const string TownIdKey = "vintagetownsTownId";
    private const string NpcIdKey = "vintagetownsNpcId";
    private const string CarryKey = "vintagetownsCarry";

    public string TownId
    {
        get => WatchedAttributes.GetString(TownIdKey, "");
        set => WatchedAttributes.SetString(TownIdKey, value);
    }

    public string NpcId
    {
        get => WatchedAttributes.GetString(NpcIdKey, "");
        set => WatchedAttributes.SetString(NpcIdKey, value);
    }

    private const string BagKey = "vintagetownsBag";

    /// <summary>The bag worn, which adds its slots to those carried in (decision 413). Server side only; saved with the entity.</summary>
    public ItemStack? Bag { get; private set; }

    /// <summary>Puts a bag on, in place of any worn before; the old one is the caller's to put away.</summary>
    public void Wear(ItemStack bag)
    {
        var old = Carry!;
        Bag = bag;
        WatchedAttributes.SetItemstack(BagKey, bag);
        Carry = new InventoryGeneric(CarrySlots + BagWork.Slots(bag), "vintagetownscarry-" + EntityId, Api);
        int i = 0;
        foreach (var slot in old.Where(s => !s.Empty).ToList()) if (i < Carry.Count) Carry[i++].Itemstack = slot.Itemstack;
        SaveCarry();
    }

    /// <summary>Goods being carried. Server side only; saved with the entity.</summary>
    public InventoryGeneric? Carry { get; private set; }

    /// <summary>What the townsperson is doing, for /vt town info. Not saved.</summary>
    public string Activity { get; set; } = "";

    private Core.Crafting.Recipe? kitchen;
    private long kitchenUntilMs;
    private const long KitchenHoldMs = 3 * 60_000;

    /// <summary>Marks what the cook is gathering for, so their other errands do not carry it off before it is used.</summary>
    public void HoldForKitchen(Core.Crafting.Recipe recipe)
    {
        kitchen = recipe;
        kitchenUntilMs = World.ElapsedMilliseconds + KitchenHoldMs;
    }

    /// <summary>Whether this is in the bag for the pot or the oven. It lapses, so what an abandoned recipe leaves goes back to storage.</summary>
    public bool KeptForKitchen(ItemStack stack) => kitchen != null && World.ElapsedMilliseconds < kitchenUntilMs
        && kitchen.Inputs.Any(i => i.Matches(stack.Collectible.Code.ToString()));

    /// <summary>Townspeople carry on with no player near (decision 422): the game would otherwise stop their AI.</summary>
    private const float SmallFall = 1.5f;

    /// <summary>Armour takes the edge off what hurts (decision 597).</summary>
    public override bool ReceiveDamage(Vintagestory.API.Common.DamageSource damageSource, float damage)
    {
        // Down already: no further harm, only less time (decision 609)
        if (Api?.Side == EnumAppSide.Server && damage > 0 && damageSource.Type != Vintagestory.API.Common.EnumDamageType.Heal)
            Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Standing?.Struck(this, damageSource);
        if (Api?.Side == EnumAppSide.Server && WatchedAttributes.GetBool(WoundWork.DownAttribute) && damageSource.Type != Vintagestory.API.Common.EnumDamageType.Heal)
        {
            Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Wounds?.Struck(this, damageSource);
            return false;
        }
        // The knocks of a step or a short drop: walking is moved for them, and these added up to deaths (decision 664)
        if (damageSource.Source == Vintagestory.API.Common.EnumDamageSource.Fall && damage <= SmallFall) return false;
        if (damageSource.Type != Vintagestory.API.Common.EnumDamageType.Heal && (damageSource.SourceEntity != null || damageSource.CauseEntity != null))
            damage *= WatchedAttributes.GetFloat(ArmourWork.Attribute, 1f);
        return base.ReceiveDamage(damageSource, damage);
    }

    public override bool AlwaysActive
    {
        get => base.AlwaysActive || Api?.ModLoader.GetModSystem<VintageTownsModSystem>() is { Config.KeepTownsLoaded: true } mod && !mod.Asleep(TownId) && !TownId.StartsWith(Core.Leavers.Prefix);
        set => base.AlwaysActive = value;
    }

    /// <summary>Until this time (ms) they do not run from animals: they are hunting one, with company.</summary>
    public long StandingGroundUntilMs { get; set; }

    public bool StandingGround => Api?.World.ElapsedMilliseconds < StandingGroundUntilMs;

    /// <summary>Until this time (ms) they could reach hardly anywhere from where they stand.</summary>
    public long TrappedUntilMs { get; set; }

    public bool Trapped => Api?.World.ElapsedMilliseconds < TrappedUntilMs;

    /// <summary>What to show a player: what they are doing, or that they are stuck.</summary>
    public string Status => Trapped ? "STUCK: cannot walk out from where they are" : Activity;

    public bool IsCarrying => Carry != null && Carry.Any(s => !s.Empty);

    public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
    {
        base.Initialize(properties, api, InChunkIndex3d);
        if (api.Side != EnumAppSide.Server) return;

        Bag = WatchedAttributes.GetItemstack(BagKey);
        Bag?.ResolveBlockOrItem(api.World);
        Carry = new InventoryGeneric(CarrySlots + BagWork.Slots(Bag), "vintagetownscarry-" + EntityId, api);
        var tree = WatchedAttributes.GetTreeAttribute(CarryKey);
        if (tree != null)
        {
            Carry.FromTreeAttributes(tree);
            Carry.ResolveBlocksOrItems();
        }
    }

    /// <summary>Writes the carried goods into the entity's saved attributes. Call after changing them.</summary>
    public void SaveCarry()
    {
        if (Carry == null) return;
        var tree = new TreeAttribute();
        Carry.ToTreeAttributes(tree);
        WatchedAttributes[CarryKey] = tree;
        WatchedAttributes.MarkPathDirty(CarryKey);
    }

    /// <summary>
    /// The game's villager assumes every villager has the activity behaviour and crashes without it.
    /// The crash comes after health has been taken but before the death check, so townspeople went
    /// below 0 health and never died. Nothing between the villager and Entity adds anything here,
    /// and Entity.OnHurt is empty, so skipping it when the behaviour is missing loses nothing.
    /// </summary>
    public override void OnHurt(DamageSource dmgSource, float damage)
    {
        if (Api?.Side == EnumAppSide.Server && damage > 0)
        {
            // Seen in play: townspeople walking off edges. Say what they were doing when they were hurt.
            var walkers = Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Walkers;
            Api.Logger.Notification("[VintageTowns] {0} took {1:0.0} damage ({2}) at {3:0.0},{4:0.0},{5:0.0}; {6}",
                GetName(), damage, dmgSource?.Type, Pos.X, Pos.Y, Pos.Z, walkers?.Describe(this) ?? "no walker");
        }
        if (GetBehavior<EntityBehaviorActivityDriven>() == null) return;
        base.OnHurt(dmgSource, damage);
    }

    /// <summary>Set when their time has run out, so that this time they do die.</summary>
    public bool PastHelp { get; set; }

    public override void OnInteract(EntityAgent byEntity, ItemSlot itemslot, Vec3d hitPosition, EnumInteractMode mode)
    {
        if (mode == EnumInteractMode.Interact && WatchedAttributes.GetBool(WoundWork.DownAttribute))
        {
            if (Api.Side == EnumAppSide.Server) Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Wounds?.Interact(this, byEntity, itemslot);
            return;
        }
        if (mode == EnumInteractMode.Interact && itemslot.Empty && Api.Side == EnumAppSide.Server && byEntity is EntityPlayer { Player: Vintagestory.API.Server.IServerPlayer met })
            Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Standing?.Greet(this, met);
        // Those in a camp only talk
        if (mode == EnumInteractMode.Interact && TownId.StartsWith(Core.Leavers.Prefix))
        {
            if (Api.Side == EnumAppSide.Server && byEntity is EntityPlayer { Player: Vintagestory.API.Server.IServerPlayer speaking }
                && Api.ModLoader.GetModSystem<VintageTownsModSystem>() is { } system) OutcastWork.Talk(system, speaking, this);
            return;
        }
        // Asking the leader for a copy of a book (decision 702)
        if (mode == EnumInteractMode.Interact && itemslot.Empty && Api.Side == EnumAppSide.Server && byEntity is EntityPlayer { Player: Vintagestory.API.Server.IServerPlayer asking }
            && Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Towns.FindNpc(TownId, NpcId) is { } me && me.town.LeaderId == me.npc.Id)
        {
            LibraryWork.Offer((Vintagestory.API.Server.ICoreServerAPI)Api, asking, me.town);
            return;
        }
        base.OnInteract(byEntity, itemslot, hitPosition, mode);
    }

    public override void Die(EnumDespawnReason reason = EnumDespawnReason.Death, DamageSource? damageSourceForDeath = null)
    {
        // Badly hurt first; dead only if nobody comes (decision 609)
        if (Api?.Side == EnumAppSide.Server && reason == EnumDespawnReason.Death && Alive && !PastHelp
            && Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Wounds?.Fall(this, damageSourceForDeath) == true) return;
        if (Api?.Side == EnumAppSide.Server && reason == EnumDespawnReason.Death && Carry != null)
        {
            Carry.DropAll(Pos.XYZ);
            if (Bag != null) { Api.World.SpawnItemEntity(Bag, Pos.XYZ); Bag = null; WatchedAttributes.RemoveAttribute(BagKey); }
            SaveCarry();
        }
        bool died = Alive && reason == EnumDespawnReason.Death && Api?.Side == EnumAppSide.Server;
        base.Die(reason, damageSourceForDeath);
        if (died) Api!.ModLoader.GetModSystem<VintageTownsModSystem>()?.Standing?.Died(this);
        if (died) Api!.ModLoader.GetModSystem<VintageTownsModSystem>()?.OnTownspersonDied(this);
    }
}
