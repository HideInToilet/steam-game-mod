using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using SmartSortStorage.Common;
using SmartSortStorage.Content;
using SmartSortStorage.UI;

namespace SmartSortStorageTests;

public sealed class SmartSortStorageTests : Mod { }

public sealed class TaggedMaterial : ModItem
{
    public string Tag = "";
    public override string Texture => "Terraria/Images/Item_" + ItemID.StoneBlock;
    public override void SetDefaults() { Item.maxStack = 999; Item.material = true; }
    public override bool CanStack(Item source) => source.ModItem is TaggedMaterial other && other.Tag == Tag;
    public override void SaveData(TagCompound tag) => tag["tag"] = Tag;
    public override void LoadData(TagCompound tag) => Tag = tag.GetString("tag");
    public override void NetSend(BinaryWriter writer) => writer.Write(Tag);
    public override void NetReceive(BinaryReader reader) => Tag = reader.ReadString();
}

public sealed class Verification : ModSystem
{
    private int passed;
    private readonly List<string> log = new();
    private void Check(string name, bool success)
    {
        if (!success) throw new Exception(name);
        passed++;
        log.Add("PASS " + name);
        Console.WriteLine("[SmartSort test] PASS " + name);
    }
    private static SortingChestEntity Chest(StorageCategory category) => new() { Category = category, Owner = "test" };
    private static Item Tagged(string tag, int stack)
    {
        var item = new Item(ModContent.ItemType<TaggedMaterial>(), stack);
        ((TaggedMaterial)item.ModItem).Tag = tag;
        return item;
    }

    public override void PostSetupContent()
    {
        try {
            VerifyInterfaceCoordinates();
            Check("Copper pickaxe is a tool", Categories.Classify(new Item(ItemID.CopperPickaxe)) == StorageCategory.Tools);
            Check("Iron sword is a weapon", Categories.Classify(new Item(ItemID.IronBroadsword)) == StorageCategory.Weapons);
            Check("Wood arrows are ammunition", Categories.Classify(new Item(ItemID.WoodenArrow)) == StorageCategory.Ammo);
            Check("Iron bar is ore/bar category", Categories.Classify(new Item(ItemID.IronBar)) == StorageCategory.OresBars);
            Check("Iron ore is ore/bar category", Categories.Classify(new Item(ItemID.IronOre)) == StorageCategory.OresBars);
            Check("Stone is building block", Categories.Classify(new Item(ItemID.StoneBlock)) == StorageCategory.Blocks);
            Check("Healing potion is potion", Categories.Classify(new Item(ItemID.HealingPotion)) == StorageCategory.Potions);
            Check("Cooked fish is food", Categories.Classify(new Item(ItemID.CookedFish)) == StorageCategory.Food);
            Check("Worm is fishing bait", Categories.Classify(new Item(ItemID.Worm)) == StorageCategory.Fishing);
            Check("Coins have a dedicated category", Categories.Classify(new Item(ItemID.GoldCoin)) == StorageCategory.Coins);
            Check("Configuration defaults to 120", StorageConfig.Capacity == 120);

            var a = Chest(StorageCategory.Blocks);
            var b = Chest(StorageCategory.Blocks);
            b.Items[0] = new Item(ItemID.StoneBlock, 10);
            var input = new Item(ItemID.StoneBlock, 20);
            int moved = StorageEngine.Deposit(new[] { a, b }, input, 120);
            Check("Existing network stacks fill before empty chests", a.Items.All(i => i.IsAir) && b.Items[0].stack == 30 && moved == 20 && input.IsAir);
            Check("Counts include every owned storage slot", StorageEngine.Count(new[] { a, b }, ItemID.StoneBlock) == 30);

            input = new Item(ItemID.IronBroadsword);
            Check("Wrong category retains the full input", StorageEngine.Deposit(new[] { a }, input, 120) == 0 && input.stack == 1 && a.Items.All(i => i.IsAir));
            var all = Chest(StorageCategory.Blocks);
            for (int i = 0; i < 120; i++) { all.Items[i] = new Item(ItemID.StoneBlock); all.Items[i].stack = all.Items[i].maxStack; }
            input = new Item(ItemID.StoneBlock, 15);
            Check("Full storage returns all items", StorageEngine.Deposit(new[] { all }, input, 120) == 0 && input.stack == 15);
            all.Items[119].stack -= 3;
            input = new Item(ItemID.StoneBlock, 15);
            Check("Partial deposit conserves remainder", StorageEngine.Deposit(new[] { all }, input, 120) == 3 && input.stack == 12 && all.Items[119].stack == all.Items[119].maxStack);

            all.Items[119].TurnToAir();
            input = new Item(ItemID.StoneBlock, 15);
            Check("40-slot mode cannot fill overflow slots", StorageEngine.Deposit(new[] { all }, input, 40) == 0 && input.stack == 15 && all.Items[119].IsAir);
            Check("120-slot mode can use slot 120", StorageEngine.Deposit(new[] { all }, input, 120) == 15 && all.Items[119].stack == 15);
            input = new Item(ItemID.StoneBlock, 7);
            StorageEngine.Deposit(new[] { all }, input, 40);
            Check("Disabling expansion preserves overflow contents", all.Items[119].stack == 15 && input.stack == 7);

            var modded = Chest(Categories.Classify(Tagged("blue", 1)));
            modded.Items[0] = Tagged("red", 10);
            input = Tagged("blue", 12);
            StorageEngine.Deposit(new[] { modded }, input, 120);
            Check("Modded stacking restrictions are respected", modded.Items[0].stack == 10 && ((TaggedMaterial)modded.Items[1].ModItem).Tag == "blue" && modded.Items[1].stack == 12);
            input = Tagged("blue", 8);
            StorageEngine.Deposit(new[] { modded }, input, 120);
            Check("Compatible modded items stack", modded.Items[1].stack == 20);
            modded.Items[119] = Tagged("tail", 4);
            var tag = new TagCompound(); modded.SaveData(tag);
            var restored = Chest(StorageCategory.Misc); restored.LoadData(tag);
            Check("120-slot persistence retains modded data", restored.Items[119].stack == 4 && ((TaggedMaterial)restored.Items[119].ModItem).Tag == "tail" && restored.Owner == "test");

            var world = new StorageWorld(); int executions = 0;
            TransferReceipt Apply() { executions++; return new TransferReceipt { Returned = Tagged("receipt", 5), Status = "Partial", Moved = 3 }; }
            var first = world.Once("owner", 4, Apply);
            var retry = world.Once("owner", 4, Apply);
            Check("Duplicate requests execute once", executions == 1 && retry.Moved == 3 && retry.Returned.stack == 5);
            var worldTag = new TagCompound(); world.SaveWorldData(worldTag);
            var reloaded = new StorageWorld(); reloaded.LoadWorldData(worldTag);
            var reconnect = reloaded.Once("owner", 4, Apply);
            Check("Receipt survives world reload and reconnect", executions == 1 && ((TaggedMaterial)reconnect.Returned.ModItem).Tag == "receipt");
            reloaded.Once("owner", 3, Apply);
            Check("Older requests cannot execute again", executions == 1);
            reloaded.Once("owner", 5, Apply);
            Check("Next request executes normally", executions == 2);

            var request = new TransferRequest { Sequence = 11, World = "world", Kind = TransferKind.ChestDeposit, Item = Tagged("wire", 17), Slot = 3, Revision = 9 };
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
            request.Write(writer); stream.Position = 0;
            using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
            var received = TransferRequest.Read(reader);
            Check("Network serialization preserves modded item data", received.Sequence == 11 && received.Item.stack == 17 && ((TaggedMaterial)received.Item.ModItem).Tag == "wire");
            var savedRequest = TransferRequest.Load(request.Save());
            Check("Pending transfer survives player persistence", savedRequest.World == "world" && savedRequest.Item.stack == 17 && savedRequest.Revision == 9);
            var state = new StoragePlayer { OwnerId = Guid.NewGuid().ToString("N"), Pending = request, NextSequence = 12 };
            state.Returns.Add(Tagged("return", 2));
            var playerTag = new TagCompound(); state.SaveData(playerTag);
            var restoredPlayer = new StoragePlayer(); restoredPlayer.LoadData(playerTag);
            Check("Identity, pending and return queues persist together", restoredPlayer.OwnerId == state.OwnerId && restoredPlayer.Pending.Sequence == 11 && restoredPlayer.NextSequence == 12 && restoredPlayer.Returns[0].stack == 2);

            Main.netMode = NetmodeID.SinglePlayer;
            Main.myPlayer = 0;
            Main.maxTilesX = Main.maxTilesY = 200;
            Main.tile = (Tilemap)Activator.CreateInstance(typeof(Tilemap), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new object[] { (ushort)200, (ushort)200 }, null);
            Main.ActiveWorldFileData = new Terraria.IO.WorldFileData("test.wld", false) { UniqueId = Guid.NewGuid() };
            Main.player[0] = new Player { active = true, position = new Microsoft.Xna.Framework.Vector2(1600, 1600) };
            var player = Main.player[0];
            var playerState = player.GetModPlayer<StoragePlayer>();
            var pos = new Terraria.DataStructures.Point16(100, 100);
            Tile testTile = Main.tile[100, 100];
            testTile.HasTile = true;
            testTile.TileType = (ushort)ModContent.TileType<SortingChestTile>();
            int id = ModContent.GetInstance<SortingChestEntity>().Place(100, 100);
            var placed = (SortingChestEntity)Terraria.DataStructures.TileEntity.ByID[id];
            placed.Owner = playerState.OwnerId;
            placed.Category = StorageCategory.Blocks;
            Check("Placed custom chest resolves correctly", StorageWorld.TryChest(pos, out var resolved) && resolved == placed);
            var depositRequest = new TransferRequest { Sequence = 101, World = StorageWorld.WorldKey, Kind = TransferKind.ChestDeposit, Position = pos, Item = new Item(ItemID.StoneBlock, 25) };
            var deposited = StorageWorld.Process(player, depositRequest);
            Check("Transaction deposits into real tile entity", deposited.Moved == 25 && deposited.Returned.IsAir && placed.Items[0].stack == 25);
            StorageWorld.Process(player, depositRequest);
            Check("Replayed deposit does not duplicate stored items", placed.Items[0].stack == 25);
            var withdrawal = new TransferRequest { Sequence = 102, World = StorageWorld.WorldKey, Kind = TransferKind.Withdraw, Position = pos, Slot = 0, Revision = placed.Revision };
            var taken = StorageWorld.Process(player, withdrawal);
            Check("Transaction withdraws only once", taken.Returned.stack == 25 && placed.Items[0].IsAir);
            var takenAgain = StorageWorld.Process(player, withdrawal);
            Check("Withdrawal retry returns original receipt", takenAgain.Returned.stack == 25 && placed.Items[0].IsAir);
            placed.Items[0] = new Item(ItemID.StoneBlock, 10); placed.Changed();
            withdrawal.Sequence = 103;
            var stale = StorageWorld.Process(player, withdrawal);
            Check("Stale snapshot cannot withdraw changed contents", stale.Status == "Changed" && stale.Returned.IsAir && placed.Items[0].stack == 10);
            placed.Owner = "another-owner";
            depositRequest.Sequence = 104;
            var denied = StorageWorld.Process(player, depositRequest);
            Check("Other players cannot deposit into a personal chest", denied.Status == "NotOwner" && denied.Returned.stack == 25 && placed.Items[0].stack == 10);
            placed.Owner = playerState.OwnerId;
            depositRequest.Sequence = 105; depositRequest.Item = new Item(ItemID.IronBroadsword);
            var wrongCategory = StorageWorld.Process(player, depositRequest);
            Check("Server transaction rejects a mismatched category", wrongCategory.Status == "WrongCategory" && wrongCategory.Returned.type == ItemID.IronBroadsword);
            depositRequest.Sequence = 106; depositRequest.Kind = TransferKind.RemoteDeposit; depositRequest.Item = new Item(ItemID.StoneBlock, 5);
            var missingPortable = StorageWorld.Process(player, depositRequest);
            Check("Remote transfer requires a portable chest", missingPortable.Status == "NeedTransfer" && missingPortable.Returned.stack == 5);
            player.inventory[0] = new Item(ModContent.ItemType<TransferChestItem>());
            player.position = Microsoft.Xna.Framework.Vector2.Zero;
            depositRequest.Sequence = 107;
            var remote = StorageWorld.Process(player, depositRequest);
            Check("Portable chest reaches distant owned storage", remote.Moved == 5 && placed.Items[0].stack == 15);
            depositRequest.Sequence = 108; depositRequest.Kind = TransferKind.ChestDeposit;
            var far = StorageWorld.Process(player, depositRequest);
            Check("Direct chest interaction enforces distance", far.Status == "OutOfRange" && far.Returned.stack == 5 && placed.Items[0].stack == 15);
            bool damaged = false;
            Check("Occupied chest cannot be mined", !ModContent.GetInstance<SortingChestTile>().CanKillTile(100, 100, ref damaged));
            placed.Items[0].TurnToAir();
            Check("Empty chest can be mined", ModContent.GetInstance<SortingChestTile>().CanKillTile(100, 100, ref damaged));
            var chestItem = new Item(ModContent.ItemType<SortingChestItem>());
            chestItem.ModItem.RightClick(player);
            Check("Category selection does not consume the chest", !chestItem.ModItem.ConsumeItem(player));
            Check("Placing still consumes the chest", chestItem.ModItem.ConsumeItem(player));
            playerState.NetworkOwner = "previous-session";
            playerState.PlayerDisconnect();
            Check("Disconnected player slot releases its network identity", playerState.NetworkOwner.Length == 0);
            Main.netMode = NetmodeID.Server;
            playerState.NetworkOwner = playerState.OwnerId;
            depositRequest.Sequence = 109; depositRequest.Kind = TransferKind.RemoteDeposit;
            var serverDeposit = StorageWorld.Process(player, depositRequest);
            Check("Server uses the bound connection identity", serverDeposit.Moved == 5 && placed.Items[0].stack == 5);
            var otherPlayer = new Player { active = true, position = new Microsoft.Xna.Framework.Vector2(1600, 1600) };
            otherPlayer.GetModPlayer<StoragePlayer>().NetworkOwner = Guid.NewGuid().ToString("N");
            otherPlayer.inventory[0] = new Item(ModContent.ItemType<TransferChestItem>());
            depositRequest.Sequence = 1;
            var otherRemote = StorageWorld.Process(otherPlayer, depositRequest);
            Check("Server remote routing isolates different owners", otherRemote.Status == "NoChest" && otherRemote.Returned.stack == 5 && placed.Items[0].stack == 5);
            withdrawal.Sequence = 2; withdrawal.Revision = placed.Revision;
            var otherWithdrawal = StorageWorld.Process(otherPlayer, withdrawal);
            Check("Server refuses another owner's withdrawal", otherWithdrawal.Status == "NotOwner" && otherWithdrawal.Returned.IsAir && placed.Items[0].stack == 5);
            log.Add($"RESULT: {passed} passed, 0 failed");
            File.WriteAllLines(Path.Combine(Program.SavePath, "verification.txt"), log);
            Console.WriteLine($"SMART_SORT_TESTS_PASS {passed}");
            Environment.Exit(0);
        }
        catch (Exception exception) {
            log.Add("FAIL " + exception);
            File.WriteAllLines(Path.Combine(Program.SavePath, "verification.txt"), log);
            Console.WriteLine("SMART_SORT_TESTS_FAIL " + exception);
            Environment.Exit(1);
        }
    }

    private void VerifyInterfaceCoordinates()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var boundsMethod = typeof(StorageUI).GetMethod("Bounds", flags);
        var clickMethod = typeof(StorageUI).GetMethod("Click", flags);
        var cacheInputMethod = typeof(PlayerInput).GetMethod("CacheOriginalInput", flags);
        var scaleField = typeof(Main).GetField("_uiScaleUsed", flags);
        float previousScale = Main.UIScale;
        int previousWidth = Main.screenWidth, previousHeight = Main.screenHeight;
        int previousMouseX = Main.mouseX, previousMouseY = Main.mouseY;
        bool previousLeft = Main.mouseLeft, previousRelease = Main.mouseLeftRelease;
        try {
            foreach (float scale in new[] { 1f, 1.1f, 1.25f, 1.5f, 2f }) {
                // Headless tests set the effective scale directly; the public setter requires graphics.
                scaleField.SetValue(null, scale);
                Main.screenWidth = 1920;
                Main.screenHeight = 1080;
                PlayerInput.CacheOriginalScreenDimensions();
                PlayerInput.SetZoom_UI();
                var panel = (Rectangle)boundsMethod.Invoke(null, null);
                var expected = scale <= 1.5f ? new Rectangle(590, 90, 680, 380) : new Rectangle(140, 150, 680, 380);
                Check($"Panel layout uses the UI viewport at {scale:P0}", panel == expected);

                bool Hit(Rectangle target, Point physicalPoint) {
                    Main.mouseX = physicalPoint.X;
                    Main.mouseY = physicalPoint.Y;
                    cacheInputMethod.Invoke(null, null);
                    // This is the engine conversion used by UpdateUI and InterfaceScaleType.UI layers.
                    PlayerInput.SetZoom_UI();
                    Main.mouseLeft = Main.mouseLeftRelease = true;
                    return (bool)clickMethod.Invoke(null, new object[] { target });
                }
                bool Aligned(Rectangle target) {
                    Point center = Vector2.Transform(target.Center.ToVector2(), Matrix.CreateScale(scale)).ToPoint();
                    Point outside = Vector2.Transform(new Vector2(target.Right + 8, target.Center.Y), Matrix.CreateScale(scale)).ToPoint();
                    return Hit(target, center) && !Hit(target, outside);
                }
                bool slotsAligned = Enumerable.Range(0, 40).All(i => Aligned(new Rectangle(panel.X + 16 + i % 10 * 48, panel.Y + 88 + i / 10 * 49, 44, 44)));
                Check($"All chest slots follow the visible cursor at {scale:P0}", slotsAligned);
                bool pagesAligned = Enumerable.Range(0, 3).All(p => Aligned(new Rectangle(panel.X + 277 + p * 68, panel.Y + 43, 60, 29)));
                Check($"All page buttons follow the visible cursor at {scale:P0}", pagesAligned);
            }
        }
        finally {
            scaleField.SetValue(null, previousScale);
            Main.screenWidth = previousWidth;
            Main.screenHeight = previousHeight;
            Main.mouseX = previousMouseX;
            Main.mouseY = previousMouseY;
            PlayerInput.CacheOriginalScreenDimensions();
            cacheInputMethod.Invoke(null, null);
            Main.mouseLeft = previousLeft;
            Main.mouseLeftRelease = previousRelease;
        }
    }
}
