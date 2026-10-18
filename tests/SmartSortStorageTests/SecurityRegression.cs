using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using SmartSortStorage.Common;
using SmartSortStorage.Content;
using SmartSortStorage.UI;

namespace SmartSortStorageTests;

public static class SecurityRegression
{
    private static void Wire(Action<BinaryWriter> write, Action<BinaryReader> read) {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) write(writer);
        stream.Position = 0; using var reader = new BinaryReader(stream); read(reader);
    }
    private static Item Tagged(int count) {
        var item = new Item(ModContent.ItemType<TaggedMaterial>(), count);
        ((TaggedMaterial)item.ModItem).Tag = "preserve"; return item;
    }
    public static void VerifyStorage(Player player, SortingChestEntity chest, Action<string, bool> check) {
        Main.netMode = NetmodeID.SinglePlayer; Main.mouseItem = new Item(); player.position = new Vector2(1600, 1600);
        var state = player.GetModPlayer<StoragePlayer>();
        state.Pending = null; state.Returns.Clear(); state.CraftingItems.Clear();
        chest.Owner = state.OwnerId; chest.Category = StorageCategory.Blocks;
        chest.Items = Enumerable.Range(0, 120).Select(_ => new Item()).ToArray();
        var world = ModContent.GetInstance<StorageWorld>(); world.Receipts.Clear(); world.Transactions.Clear();
        world.Once(state.OwnerId, 1000, () => new TransferReceipt { Status = "Sorted" });
        state.NextSequence = 900;
        player.inventory[10] = new Item(ItemID.StoneBlock, 10);
        StorageUI.OpenChest(chest.Position); state.BeginDeposit(ref player.inventory[10], false, true);
        check("Restored character with lower sequence deposits all ten items", chest.Items[0].stack == 10 && player.inventory[10].IsAir && state.Pending == null);
        var request = new TransferRequest { Sequence = 900, World = StorageWorld.WorldKey, Kind = TransferKind.ChestDeposit, Position = chest.Position, Item = new Item(ItemID.StoneBlock, 5) };
        var receipt = StorageWorld.Process(player, request);
        StorageWorld.Process(player, request);
        check("Unique transaction identity distinguishes equal old sequence numbers and retries once", chest.Items[0].stack == 15 && receipt.Moved == 5);
        var tag = new TagCompound(); world.SaveWorldData(tag); world.LoadWorldData(tag);
        StorageWorld.Process(player, request);
        check("Transaction journal survives world reload without replaying deposits", chest.Items[0].stack == 15);
        var withdrawal = new TransferRequest { Sequence = 901, World = StorageWorld.WorldKey, Kind = TransferKind.Withdraw, Position = chest.Position, Slot = 0, Revision = chest.Revision, Amount = 4 };
        var taken = StorageWorld.Process(player, withdrawal);
        tag = new(); world.SaveWorldData(tag); world.LoadWorldData(tag);
        check("Withdrawal receipt survives world reload and returns original amount", StorageWorld.Process(player, withdrawal).Returned.stack == 4 && chest.Items[0].stack == 11);
        state.Pending = withdrawal; state.Returns.Clear(); Main.mouseItem = new Item();
        var unrelated = new TransferReceipt { Sequence = withdrawal.Sequence, Operation = Guid.NewGuid().ToString("N"), Returned = Tagged(9) };
        state.Complete(unrelated);
        check("Client rejects receipt for another transaction with the same sequence", state.Pending == withdrawal && Main.mouseItem.IsAir);
        state.Complete(taken); state.Complete(taken);
        check("Client delivers a matching withdrawal receipt only once", state.Pending == null && Main.mouseItem.stack == 4);
        Main.mouseItem = new Item(); StorageUI.Close();

        var legacy = new TransferRequest { Operation = "", Sequence = 1000, World = StorageWorld.WorldKey, Kind = TransferKind.Withdraw };
        check("Old pending operation can replay its saved legacy receipt", StorageWorld.Process(player, legacy).Status == "Sorted");
        legacy.Sequence = 999; legacy.Kind = TransferKind.ChestDeposit; legacy.Item = Tagged(7); state.Pending = legacy;
        state.Complete(StorageWorld.Process(player, legacy));
        check("Ambiguous old escrow remains pending and retains mod data", state.Pending == legacy && ((TaggedMaterial)state.Pending.Item.ModItem).Tag == "preserve" && state.Pending.Item.stack == 7);
        var savedPlayer = new TagCompound(); state.SaveData(savedPlayer);
        var loaded = new StoragePlayer(); loaded.LoadData(savedPlayer);
        check("Old pending escrow and new credentials persist together", loaded.Pending.Item.stack == 7 && loaded.OwnerId == state.OwnerId && loaded.OwnerSecret == state.OwnerSecret);
        check("Host reconciliation can release saved legacy escrow", world.ResolveLegacy(player, true) && state.Pending == null && Main.mouseItem.stack == 7 && ((TaggedMaterial)Main.mouseItem.ModItem).Tag == "preserve");
        state.Complete(StorageWorld.Process(player, legacy));
        check("Legacy recovery confirmation is delivered once", Main.mouseItem.stack == 7 && state.Returns.Count == 0);
        Main.mouseItem = new Item();
        state.Pending = null;

        chest.Items[119] = Tagged(6);
        var chestTag = new TagCompound(); chest.SaveData(chestTag);
        var restoredChest = new SortingChestEntity(); restoredChest.LoadData(chestTag);
        check("Legacy chest data keeps ownership, category, all pages and custom item properties", restoredChest.Owner == chest.Owner && restoredChest.Category == chest.Category && restoredChest.Items[0].stack == 11 && restoredChest.Items[119].stack == 6 && ((TaggedMaterial)restoredChest.Items[119].ModItem).Tag == "preserve");
        var identity = ModContent.GetInstance<StorageIdentity>(); identity.ClearWorld();
        check("Single-player ownership upgrade accepts the existing local character", identity.Authenticate(player, state.OwnerId, state.OwnerSecret, true));
        tag = new(); identity.SaveWorldData(tag); identity.LoadWorldData(tag);
        Main.netMode = NetmodeID.Server;
        Netplay.Clients[0] = new RemoteClient { Socket = new Terraria.Net.Sockets.TcpSocket() };
        Netplay.Clients[1] = new RemoteClient { Socket = new Terraria.Net.Sockets.TcpSocket() };
        var stranger = new Player { whoAmI = 1, active = true, position = player.position }; Main.player[1] = stranger;
        string publicOwner = null;
        Wire(w => chest.NetSend(w), r => publicOwner = r.ReadString());
        Wire(w => { w.Write((byte)0); w.Write(publicOwner); w.Write(StorageIdentity.NewSecret()); }, r => StorageNetwork.Handle(r, 1));
        check("Public chest metadata cannot authenticate another connection", stranger.GetModPlayer<StoragePlayer>().NetworkOwner.Length == 0);
        var attack = StorageWorld.Process(stranger, new TransferRequest { Sequence = 1, World = StorageWorld.WorldKey, Kind = TransferKind.Withdraw, Position = chest.Position, Slot = 0, Revision = chest.Revision });
        check("Unauthenticated connection cannot withdraw from an existing chest", attack.Moved == 0 && chest.Items[0].stack == 11);
        state.NetworkOwner = "";
        check("Saved credential authenticates after server/world reload", identity.Authenticate(player, state.OwnerId, state.OwnerSecret));
        identity.ClearWorld(); state.NetworkOwner = "";
        check("Old multiplayer ownership waits for server confirmation", !identity.Authenticate(player, state.OwnerId, state.OwnerSecret) && state.NetworkOwner.Length == 0);
        check("Server recovery authorizes existing owner without touching chest contents", identity.Approve(player.whoAmI) && state.NetworkOwner == chest.Owner && chest.Items[0].stack == 11 && chest.Items[119].stack == 6);
        Main.netMode = NetmodeID.SinglePlayer;
    }

    private static dynamic PlayerState(Mod mod, Player player, string type) => typeof(Player).GetMethods().Single(m => m.Name == "GetModPlayer" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0).MakeGenericMethod(mod.Code.GetType(type)).Invoke(player, null);
    private static dynamic SystemState(Mod mod, string type) => typeof(ModContent).GetMethod("GetInstance").MakeGenericMethod(mod.Code.GetType(type)).Invoke(null, null);
    public static void VerifyCrafting(Player player, SortingChestEntity chest, Recipe recipe, Mod nearby, Action<string, bool> check) {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        dynamic coordinator = PlayerState(nearby, player, "NearbyChestCrafting.Common.Players.ConfirmedCraftingPlayer");
        dynamic ledger = SystemState(nearby, "NearbyChestCrafting.Common.CraftingTransfers");
        var state = player.GetModPlayer<StoragePlayer>(); var storage = player.GetModPlayer<StorageCraftingPlayer>();
        var configType = nearby.Code.GetType("NearbyChestCrafting.Common.Configs.NearbyChestCraftingConfig");
        var config = configType.GetField("Instance").GetValue(null);
        void Reset() {
            Main.netMode = NetmodeID.MultiplayerClient; Main.gameMenu = false; Main.playerInventory = true; Main.showItemText = false;
            Main.mouseItem = new Item(); player.chest = -1; player.dead = false; player.position = new Vector2(1600,1600);
            configType.GetField("Enabled").SetValue(config, true);
            for (int i = 0; i < 58; i++) player.inventory[i] = new Item();
            state.Authenticated = true; state.NetworkOwner = state.OwnerId; state.Pending = null; state.Returns.Clear(); state.CraftingItems.Clear();
            coordinator.Cancel(); coordinator.Pending = null; coordinator.Staged.Clear(); coordinator.Returns.Clear(); coordinator.OnEnterWorld(); storage.OnEnterWorld();
            chest.Items = Enumerable.Range(0,120).Select(_ => new Item()).ToArray(); chest.Owner = state.OwnerId;
            Main.chest[0] = new Chest { x = 100, y = 100, item = Enumerable.Range(0,40).Select(_ => new Item()).ToArray() };
        }
        void Snapshot(params (int Type, int Count)[] items) {
            Wire(w => { w.Write((byte)1); w.Write(123UL); w.Write(items.Length); }, r => nearby.HandlePacket(r,0));
            Wire(w => { w.Write((byte)2); w.Write(items.Length); for (int i=0;i<items.Length;i++) { w.Write(0); w.Write(100); w.Write(100); w.Write(i); w.Write(items[i].Type); w.Write(items[i].Count); w.Write(0); } }, r => nearby.HandlePacket(r,0));
            Wire(w => w.Write((byte)3), r => nearby.HandlePacket(r,0));
        }
        void SortSnapshot(params (int Slot, int Type, int Count)[] items) {
            int token = (int)typeof(StorageCraftingPlayer).GetField("token",flags).GetValue(storage);
            storage.BeginSnapshot(token,456,items.Length);
            foreach(var s in items) storage.SnapshotSlot(token,new CraftingSource(chest.Position,chest.Revision,s.Slot,new Item(s.Type,s.Count)));
            storage.EndSnapshot(token);
        }
        dynamic Receive() {
            var request = coordinator.Pending;
            Main.netMode = NetmodeID.Server; dynamic result = ledger.Process(player, coordinator.RecoveryKey, request);
            Main.netMode = NetmodeID.MultiplayerClient; coordinator.Complete(result); return result;
        }
        void FinishSort() {
            for (int i=0;i<8 && (bool)coordinator.Busy;i++) {
                coordinator.Advance();
                if (state.Pending != null) {
                    Main.netMode = NetmodeID.Server; var result=StorageWorld.Process(player,state.Pending);
                    Main.netMode = NetmodeID.MultiplayerClient; state.Complete(result);
                }
            }
        }
        Reset(); Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2)); Main.CraftItem(recipe);
        check("Stale ordinary materials produce no output before server confirmation", Main.mouseItem.IsAir && (bool)coordinator.Busy && coordinator.Pending != null);
        dynamic rejected = Receive(); coordinator.Advance();
        check("Rejected ordinary materials cannot produce a free item", !(bool)rejected.Accepted && Main.mouseItem.IsAir && !(bool)coordinator.Busy);

        Reset(); Main.chest[0].item[0]=new Item(ItemID.StoneBlock,3); Main.chest[0].item[1]=new Item(ItemID.DirtBlock,2);
        Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2)); Main.CraftItem(recipe);
        var pending=coordinator.Pending; dynamic accepted=Receive();
        check("All ordinary materials are withdrawn before output", (bool)accepted.Accepted && Main.mouseItem.IsAir && Main.chest[0].item.All(i=>i.IsAir));
        coordinator.Complete(accepted); coordinator.Advance();
        check("Confirmed ordinary materials produce exactly one crafted item", Main.mouseItem.type==ItemID.GrayBrick && Main.mouseItem.stack==1 && coordinator.Staged.Count==0);
        Main.netMode=NetmodeID.Server; var worldTag=new TagCompound(); ledger.SaveWorldData(worldTag); ledger.LoadWorldData(worldTag);
        dynamic replay=ledger.Process(player,coordinator.RecoveryKey,pending);
        check("Ordinary withdrawal replay is stable across world reload", (bool)replay.Accepted && ((List<Item>)replay.Items).Sum(i=>i.stack)==5 && Main.chest[0].item.All(i=>i.IsAir));

        Reset(); Main.chest[0].item[0]=new Item(ItemID.StoneBlock,3);
        Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2)); Main.CraftItem(recipe); rejected=Receive();
        check("Invalid batch leaves every valid ingredient in its original chest", !(bool)rejected.Accepted && Main.chest[0].item[0].stack==3 && Main.mouseItem.IsAir);

        Reset(); Main.chest[0].item[0]=new Item(ItemID.StoneBlock,3); Main.chest[0].item[1]=new Item(ItemID.DirtBlock,2);
        Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2)); Main.CraftItem(recipe); pending=coordinator.Pending;
        var saved=new TagCompound(); coordinator.SaveData(saved);
        dynamic restored=Activator.CreateInstance(coordinator.GetType()); restored.LoadData(saved);
        check("Ordinary pending request and recovery credential survive character saving", restored.Pending.Id==pending.Id && restored.RecoveryKey==coordinator.RecoveryKey);
        coordinator.Cancel(); accepted=Receive(); coordinator.Complete(accepted);
        check("Late confirmed receipt after cancellation returns materials once", Main.mouseItem.IsAir && player.inventory.Where(i=>i.type==ItemID.StoneBlock||i.type==ItemID.DirtBlock).Sum(i=>i.stack)==5);

        Reset(); chest.Items[41]=new Item(ItemID.StoneBlock,4); chest.Items[119]=new Item(ItemID.DirtBlock,5); chest.Changed();
        Snapshot(); SortSnapshot((41,ItemID.StoneBlock,4),(119,ItemID.DirtBlock,5)); Main.CraftItem(recipe);
        check("Sorting-only recipe waits for confirmed withdrawals", (bool)coordinator.Busy && Main.mouseItem.IsAir);
        FinishSort();
        check("Confirmed sorting withdrawals use both overflow pages and exact amounts", Main.mouseItem.type==ItemID.GrayBrick && Main.mouseItem.stack==1 && chest.Items[41].stack==1 && chest.Items[119].stack==3 && !(bool)coordinator.Busy);

        Reset(); Main.chest[0].item[0]=new Item(ItemID.StoneBlock,3); chest.Items[119]=new Item(ItemID.DirtBlock,2); chest.Changed();
        Snapshot((ItemID.StoneBlock,3)); SortSnapshot((119,ItemID.DirtBlock,2)); Main.CraftItem(recipe); accepted=Receive(); FinishSort();
        check("Ordinary and sorting materials jointly produce one confirmed craft", Main.mouseItem.type==ItemID.GrayBrick && Main.mouseItem.stack==1 && chest.Items[119].IsAir && Main.chest[0].item[0].IsAir);

        Reset(); Main.chest[0].item[0]=new Item(ItemID.StoneBlock,3); Main.chest[0].item[1]=new Item(ItemID.DirtBlock,2);
        Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2)); Main.CraftItem(recipe); pending=coordinator.Pending;
        for(int i=0;i<50;i++) player.inventory[i]=new Item(ItemID.ClayBlock,9999);
        coordinator.Cancel(); accepted=Receive();
        check("Full inventory retains returned confirmed materials in a persistent queue", ((List<Item>)coordinator.Returns).Sum(i=>i.stack)==5 && Main.mouseItem.IsAir);
        saved=new(); coordinator.SaveData(saved); restored=Activator.CreateInstance(coordinator.GetType()); restored.LoadData(saved);
        check("Full-inventory recovery queue survives player save", ((List<Item>)restored.Returns).Sum(i=>i.stack)==5);
        Main.netMode=NetmodeID.SinglePlayer;
    }
}
