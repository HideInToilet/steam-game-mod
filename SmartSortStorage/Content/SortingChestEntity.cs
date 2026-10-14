using System;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using Terraria.ObjectData;
using SmartSortStorage.Common;

namespace SmartSortStorage.Content;

public sealed class SortingChestEntity : ModTileEntity
{
    public const int MaxSlots = 120;
    public string Owner = "";
    public StorageCategory Category = StorageCategory.Materials;
    public int Revision;
    public bool RemoteHasContents;
    public Item[] Items = Enumerable.Range(0, MaxSlots).Select(_ => new Item()).ToArray();
    public bool HasContents => Main.netMode == NetmodeID.MultiplayerClient ? RemoteHasContents : Items.Any(i => !i.IsAir);

    public override bool IsTileValidForEntity(int x, int y) => WorldGen.InWorld(x, y) && Main.tile[x, y].HasTile && Main.tile[x, y].TileType == ModContent.TileType<SortingChestTile>();

    public override int Hook_AfterPlacement(int i, int j, int type, int style, int direction, int alternate)
    {
        int result = Generic_Hook_AfterPlacement(i, j, type, style, direction, alternate);
        Point16 topLeft = TileObjectData.TopLeft(i, j);
        StorageNetwork.Configure(topLeft, Main.LocalPlayer.GetModPlayer<StoragePlayer>().SelectedCategory);
        return result;
    }

    public void Changed()
    {
        Revision++;
        if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.TileEntitySharing, number: ID);
    }

    // Only metadata is broadcast globally. Contents are sent to the owner on demand.
    public override void NetSend(BinaryWriter writer)
    {
        writer.Write(Owner);
        writer.Write((byte)Category);
        writer.Write(Revision);
        writer.Write(Items.Any(i => !i.IsAir));
    }

    public override void NetReceive(BinaryReader reader)
    {
        Owner = reader.ReadString();
        Category = (StorageCategory)reader.ReadByte();
        Revision = reader.ReadInt32();
        RemoteHasContents = reader.ReadBoolean();
    }

    public override void SaveData(TagCompound tag)
    {
        tag["owner"] = Owner;
        tag["category"] = (int)Category;
        tag["revision"] = Revision;
        tag["items"] = Items.Select(ItemIO.Save).ToList();
    }

    public override void LoadData(TagCompound tag)
    {
        Owner = tag.GetString("owner");
        Category = (StorageCategory)tag.GetInt("category");
        if (!Categories.Valid(Category)) Category = StorageCategory.Misc;
        Revision = tag.GetInt("revision");
        var saved = tag.GetList<TagCompound>("items");
        for (int i = 0; i < Math.Min(saved.Count, MaxSlots); i++) Items[i] = ItemIO.Load(saved[i]);
    }

    public override void OnKill()
    {
        // Handles forced tile destruction as well as normal mining, without deleting contents.
        if (Main.netMode == NetmodeID.MultiplayerClient) return;
        foreach (Item item in Items.Where(i => !i.IsAir)) {
            Item.NewItem(new EntitySource_TileBreak(Position.X, Position.Y), Position.ToWorldCoordinates(), item);
            item.TurnToAir();
        }
    }
}
