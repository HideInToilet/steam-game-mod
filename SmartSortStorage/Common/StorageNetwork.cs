using System;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using SmartSortStorage.Content;
using SmartSortStorage.UI;

namespace SmartSortStorage.Common;

internal enum Packet : byte { Hello, Configure, Transfer, Receipt, View, ViewStart, ViewSlot, ViewEnd, Stock, StockResult, Notice, CraftingView, CraftingStart, CraftingSlot, CraftingEnd, CraftingUnchanged, Identity }

public static class StorageNetwork
{
    private static ModPacket New(Packet kind) { var packet = global::SmartSortStorage.SmartSortStorage.Instance.GetPacket(); packet.Write((byte)kind); return packet; }
    private static string Owner(Player p) => Main.netMode == NetmodeID.Server ? p.GetModPlayer<StoragePlayer>().NetworkOwner : p.GetModPlayer<StoragePlayer>().OwnerId;
    public static void Hello()
    {
        if (Main.netMode != NetmodeID.MultiplayerClient) return;
        var state = Main.LocalPlayer.GetModPlayer<StoragePlayer>();
        var packet = New(Packet.Hello); packet.Write(state.OwnerId); packet.Write(state.OwnerSecret); packet.Send();
    }
    public static void IdentityResult(Player player, bool accepted) {
        if (Main.netMode != NetmodeID.Server) { player.GetModPlayer<StoragePlayer>().Authenticated = accepted; return; }
        var packet = New(Packet.Identity); packet.Write(accepted); packet.Send(player.whoAmI);
    }
    public static void DeliverReceipt(Player player, TransferReceipt receipt) {
        if (Main.netMode != NetmodeID.Server) { player.GetModPlayer<StoragePlayer>().Complete(receipt); return; }
        var packet = New(Packet.Receipt); receipt.Write(packet); packet.Send(player.whoAmI);
    }
    public static void Configure(Point16 position, StorageCategory category)
    {
        if (Main.netMode != NetmodeID.MultiplayerClient) { ConfigureServer(Main.LocalPlayer, position, category); return; }
        Hello();
        var packet = New(Packet.Configure); packet.Write(position.X); packet.Write(position.Y); packet.Write((byte)category); packet.Send();
    }
    private static void ConfigureServer(Player player, Point16 pos, StorageCategory category)
    {
        string owner = Owner(player);
        if (string.IsNullOrEmpty(owner) || !Categories.Valid(category) || !StorageWorld.Near(player, pos) || !StorageWorld.TryChest(pos, out var chest)) return;
        if (chest.Owner.Length > 0 && chest.Owner != owner) { Notice(player, "NotOwner"); return; }
        if (chest.Items.Any(i => !i.IsAir)) { Notice(player, "EmptyFirst"); return; }
        chest.Owner = owner; chest.Category = category; chest.Changed();
        Notice(player, "Configured");
    }
    public static void SendTransfer(TransferRequest request)
    {
        if (Main.netMode != NetmodeID.MultiplayerClient) { Main.LocalPlayer.GetModPlayer<StoragePlayer>().Complete(StorageWorld.Process(Main.LocalPlayer, request)); return; }
        Hello();
        // Keep the server's normal inventory view current for the portable-item check.
        for (int i = 0; i < 50; i++) if (Main.LocalPlayer.inventory[i].type == ModContent.ItemType<TransferChestItem>())
            NetMessage.SendData(MessageID.SyncEquipment, number: Main.myPlayer, number2: i);
        var packet = New(Packet.Transfer); request.Write(packet); packet.Send();
    }
    public static void View(Point16 position, int token)
    {
        if (Main.netMode != NetmodeID.MultiplayerClient) { SendView(Main.LocalPlayer, position, token); return; }
        Hello(); var packet = New(Packet.View); packet.Write(position.X); packet.Write(position.Y); packet.Write(token); packet.Send();
    }
    private static void SendView(Player player, Point16 position, int token)
    {
        if (!StorageWorld.TryChest(position, out var chest) || !StorageWorld.Near(player, position)) { Notice(player, "OutOfRange"); return; }
        if (chest.Owner != Owner(player)) { Notice(player, "NotOwner"); return; }
        if (Main.netMode != NetmodeID.Server) { StorageUI.SetView(token, chest.Category, chest.Revision, StorageConfig.Capacity, chest.Items.Select(i => i.Clone()).ToArray()); return; }
        var start = New(Packet.ViewStart); start.Write(token); start.Write((byte)chest.Category); start.Write(chest.Revision); start.Write(StorageConfig.Capacity); start.Send(player.whoAmI);
        for (int slot = 0; slot < chest.Items.Length; slot++) {
            if (chest.Items[slot].IsAir) continue;
            var entry = New(Packet.ViewSlot); entry.Write(token); entry.Write((byte)slot); ItemIO.Send(chest.Items[slot], entry, true, true); entry.Send(player.whoAmI);
        }
        var end = New(Packet.ViewEnd); end.Write(token); end.Send(player.whoAmI);
    }
    public static void Stock(int itemType)
    {
        if (Main.netMode != NetmodeID.MultiplayerClient) { SendStock(Main.LocalPlayer, itemType); return; }
        Hello(); var packet = New(Packet.Stock); packet.Write(itemType); packet.Send();
    }
    private static void SendStock(Player player, int type)
    {
        if (type <= 0 || type >= ItemLoader.ItemCount || string.IsNullOrEmpty(Owner(player))) return;
        var chests = StorageEngine.Owned(Owner(player)).ToArray();
        var sample = new Item(type);
        long count = StorageEngine.Count(chests, type);
        int matches = chests.Count(c => c.Category == Categories.Classify(sample));
        if (Main.netMode != NetmodeID.Server) { StorageUI.SetStock(type, count, matches); return; }
        var packet = New(Packet.StockResult); packet.Write(type); packet.Write(count); packet.Write(matches); packet.Send(player.whoAmI);
    }
    private static void Notice(Player player, string key)
    {
        if (Main.netMode != NetmodeID.Server) { StorageUI.Status = Categories.Text(key); return; }
        var packet = New(Packet.Notice); packet.Write(key); packet.Send(player.whoAmI);
    }

    public static void CraftingView(int token, ulong knownHash)
    {
        if (Main.netMode != NetmodeID.MultiplayerClient) return;
        Hello();
        var packet = New(Packet.CraftingView); packet.Write(token); packet.Write(knownHash); packet.Send();
    }

    private static void SendCraftingView(Player player, int token, ulong knownHash)
    {
        var sources = StorageCrafting.Sources(player);
        ulong hash = StorageCrafting.Hash(sources);
        if (hash == knownHash) {
            var unchanged = New(Packet.CraftingUnchanged); unchanged.Write(token); unchanged.Send(player.whoAmI); return;
        }
        var start = New(Packet.CraftingStart); start.Write(token); start.Write(hash); start.Write(sources.Count); start.Send(player.whoAmI);
        foreach (var source in sources) {
            var slot = New(Packet.CraftingSlot); slot.Write(token);
            slot.Write(source.Position.X); slot.Write(source.Position.Y); slot.Write(source.Revision); slot.Write((byte)source.Slot);
            ItemIO.Send(source.Item, slot, true, true); slot.Send(player.whoAmI);
        }
        var end = New(Packet.CraftingEnd); end.Write(token); end.Send(player.whoAmI);
    }

    public static void Handle(BinaryReader reader, int whoAmI)
    {
        try {
            Packet kind = (Packet)reader.ReadByte();
            if (Main.netMode == NetmodeID.Server) {
                if ((uint)whoAmI >= Main.maxPlayers || !Main.player[whoAmI].active) return;
                Player player = Main.player[whoAmI];
                var state = player.GetModPlayer<StoragePlayer>();
                switch (kind) {
                    case Packet.Hello:
                        string id = reader.ReadString();
                        bool accepted = ModContent.GetInstance<StorageIdentity>().Authenticate(player, id, reader.ReadString());
                        IdentityResult(player, accepted);
                        break;
                    case Packet.Configure:
                        ConfigureServer(player, new Point16(reader.ReadInt16(), reader.ReadInt16()), (StorageCategory)reader.ReadByte()); break;
                    case Packet.Transfer:
                        var request = TransferRequest.Read(reader);
                        var receipt = StorageWorld.Process(player, request);
                        var response = New(Packet.Receipt); receipt.Write(response); response.Send(whoAmI); break;
                    case Packet.View:
                        SendView(player, new Point16(reader.ReadInt16(), reader.ReadInt16()), reader.ReadInt32()); break;
                    case Packet.Stock:
                        SendStock(player, reader.ReadInt32()); break;
                    case Packet.CraftingView:
                        SendCraftingView(player, reader.ReadInt32(), reader.ReadUInt64()); break;
                }
            }
            else if (Main.netMode == NetmodeID.MultiplayerClient) {
                switch (kind) {
                    case Packet.Identity:
                        Main.LocalPlayer.GetModPlayer<StoragePlayer>().Authenticated = reader.ReadBoolean();
                        if (!Main.LocalPlayer.GetModPlayer<StoragePlayer>().Authenticated) StorageUI.Status = Categories.Text("OwnerRecovery");
                        break;
                    case Packet.Receipt: Main.LocalPlayer.GetModPlayer<StoragePlayer>().Complete(TransferReceipt.Read(reader)); break;
                    case Packet.ViewStart: StorageUI.BeginView(reader.ReadInt32(), (StorageCategory)reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32()); break;
                    case Packet.ViewSlot: StorageUI.ViewSlot(reader.ReadInt32(), reader.ReadByte(), ItemIO.Receive(reader, true, true)); break;
                    case Packet.ViewEnd: StorageUI.EndView(reader.ReadInt32()); break;
                    case Packet.StockResult: StorageUI.SetStock(reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt32()); break;
                    case Packet.Notice: StorageUI.Status = Categories.Text(reader.ReadString()); break;
                    case Packet.CraftingStart: Main.LocalPlayer.GetModPlayer<StorageCraftingPlayer>().BeginSnapshot(reader.ReadInt32(), reader.ReadUInt64(), reader.ReadInt32()); break;
                    case Packet.CraftingSlot:
                        int token = reader.ReadInt32();
                        var source = new CraftingSource(new Point16(reader.ReadInt16(), reader.ReadInt16()), reader.ReadInt32(), reader.ReadByte(), ItemIO.Receive(reader, true, true));
                        Main.LocalPlayer.GetModPlayer<StorageCraftingPlayer>().SnapshotSlot(token, source); break;
                    case Packet.CraftingEnd: Main.LocalPlayer.GetModPlayer<StorageCraftingPlayer>().EndSnapshot(reader.ReadInt32()); break;
                    case Packet.CraftingUnchanged: Main.LocalPlayer.GetModPlayer<StorageCraftingPlayer>().SnapshotUnchanged(reader.ReadInt32()); break;
                }
            }
        }
        catch (IOException exception) { global::SmartSortStorage.SmartSortStorage.Instance.Logger.Warn("Incomplete storage packet", exception); }
    }
}
