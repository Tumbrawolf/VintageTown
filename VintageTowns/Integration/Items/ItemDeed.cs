using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VintageTowns.Integration.Items;

/// <summary>A deed hands a house a player built to the town (decisions 75, 78): right-click inside it, or on its bed or chest.</summary>
public class ItemDeed : Item
{
    public const string ClassName = "VintageTowns.ItemDeed";

    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
    {
        if (blockSel == null || !firstEvent) return;
        handling = EnumHandHandling.PreventDefault;
        if (byEntity.World.Api is not ICoreServerAPI api || byEntity is not EntityPlayer { Player: IServerPlayer player }) return;

        var mod = api.ModLoader.GetModSystem<VintageTownsModSystem>();
        var town = mod.Towns?.FindTownForMarker(blockSel.Position.X, blockSel.Position.Z);
        string message;
        bool given = false;
        if (town == null || mod.Scanner == null) message = "No town is near enough to take this house.";
        else (message, given) = mod.Scanner.GiveHouse(town, blockSel.Position, blockSel.Position.AddCopy(blockSel.Face));
        if (given)
        {
            slot.TakeOut(1);
            slot.MarkDirty();
        }
        player.SendMessage(Vintagestory.API.Config.GlobalConstants.GeneralChatGroup, message, EnumChatType.Notification);
    }
}
