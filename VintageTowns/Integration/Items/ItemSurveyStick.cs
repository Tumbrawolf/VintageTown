using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;

namespace VintageTowns.Integration.Items;

/// <summary>
/// The surveyor's stick: right-click two opposite corners to mark an area, sneak and right-click inside one to take it away.
/// The tool mode (F) picks the kind of area. The server does the work (see <see cref="MarkerService"/>).
/// </summary>
public class ItemSurveyStick : Item
{
    public const string ClassName = "VintageTowns.ItemSurveyStick";
    private const string ModeKey = "toolMode";

    private SkillItem[] modes = System.Array.Empty<SkillItem>();

    public static string JobOf(ItemStack stack) =>
        WorkAreas.AllJobs[GameMath.Clamp(stack.Attributes.GetInt(ModeKey), 0, WorkAreas.AllJobs.Length - 1)];

    public override void OnLoaded(ICoreAPI api)
    {
        base.OnLoaded(api);
        modes = WorkAreas.AllJobs.Select(job =>
        {
            var mode = new SkillItem { Code = new AssetLocation("vintagetowns", job), Name = MarkerService.JobName(job) + " area" };
            if (api is ICoreClientAPI capi) mode.WithLetterIcon(capi, MarkerService.JobName(job).Substring(0, 1));
            return mode;
        }).ToArray();
    }

    public override void OnUnloaded(ICoreAPI api)
    {
        foreach (var mode in modes) mode.Dispose();
    }

    public override SkillItem[] GetToolModes(ItemSlot slot, IClientPlayer forPlayer, BlockSelection blockSel) => modes;

    public override int GetToolMode(ItemSlot slot, IPlayer byPlayer, BlockSelection blockSelection) =>
        slot.Itemstack?.Attributes.GetInt(ModeKey) ?? 0;

    public override void SetToolMode(ItemSlot slot, IPlayer byPlayer, BlockSelection blockSelection, int toolMode)
    {
        slot.Itemstack?.Attributes.SetInt(ModeKey, toolMode);
        slot.MarkDirty();
    }

    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel,
        bool firstEvent, ref EnumHandHandling handling)
    {
        if (blockSel == null) { base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling); return; }
        handling = EnumHandHandling.PreventDefault;
        if (!firstEvent || byEntity.World.Side != EnumAppSide.Server || slot.Itemstack == null) return;
        if ((byEntity as EntityPlayer)?.Player is not IServerPlayer player) return;

        // A corner stands where a marker post would: on the block clicked, or in the plant clicked
        var clicked = byEntity.World.BlockAccessor.GetBlock(blockSel.Position);
        var corner = clicked.Replaceable >= 6000 ? blockSel.Position.Copy() : blockSel.Position.UpCopy();
        byEntity.World.Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Markers
            ?.Survey(player, corner, JobOf(slot.Itemstack), byEntity.Controls.Sneak);
    }

    public override void GetHeldItemInfo(ItemSlot inSlot, System.Text.StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
    {
        base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
        if (inSlot.Itemstack != null) dsc.AppendLine("Marking: " + MarkerService.JobName(JobOf(inSlot.Itemstack)) + " area (F changes)");
    }
}
