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
    private Recipe craftingRecipe;
    private Recipe groupRecipe;
    public override void AddRecipes()
    {
        craftingRecipe = Recipe.Create(ItemID.GrayBrick).AddIngredient(ItemID.StoneBlock, 3).AddIngredient(ItemID.DirtBlock, 2).Register();
        groupRecipe = Recipe.Create(ItemID.WoodPlatform).AddRecipeGroup("Wood", 2).Register();
    }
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

    public override void PostSetupRecipes()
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
            VerifyChestActions(player, placed);
            VerifyCrafting(player, placed);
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

    private void VerifyCrafting(Player player, SortingChestEntity chest)
    {
        Main.netMode = NetmodeID.SinglePlayer; Main.gameMenu = false; Main.playerInventory = true;
        Main.showItemText = false;
        Main.mouseItem = new Item(); Main.guideItem = new Item();
        player.chest = -1; player.dead = false; player.position = new Vector2(1600, 1600);
        for (int i = 0; i < 58; i++) player.inventory[i] = new Item();
        var state = player.GetModPlayer<StoragePlayer>();
        var crafting = player.GetModPlayer<StorageCraftingPlayer>();
        state.Pending = null; state.Returns.Clear(); state.CraftingItems.Clear();
        chest.Owner = state.OwnerId;
        chest.Items = Enumerable.Range(0, 120).Select(_ => new Item()).ToArray();
        chest.Items[41] = new Item(ItemID.StoneBlock, 10);
        chest.Items[119] = new Item(ItemID.DirtBlock, 10);
        chest.Changed();
        if (!ModLoader.TryGetMod("NearbyChestCrafting", out var nearby)) {
            Check("Optional crafting integration stays inactive when Nearby Chest Crafting is absent", StorageCrafting.Range == 0 && StorageCrafting.Sources(player).Count == 0 && crafting.AddMaterialsForCrafting(out _) == null);
            return;
        }
        var configType = nearby.Code.GetType("NearbyChestCrafting.Common.Configs.NearbyChestCraftingConfig");
        var config = configType.GetField("Instance").GetValue(null);
        var enabled = configType.GetField("Enabled");
        var range = configType.GetField("RangeInTiles");
        enabled.SetValue(config, true); range.SetValue(config, 36);
        Check("Compatibility reads the nearby crafting range", StorageCrafting.Range == 36);
        var sources = StorageCrafting.Sources(player);
        Check("Crafting sources include the second and third pages", sources.Select(s => s.Slot).SequenceEqual(new[] { 41, 119 }));
        ModContent.GetInstance<StorageConfig>().TripleCapacity = false;
        Check("Overflow materials remain craftable in 40-slot mode", StorageCrafting.Sources(player).Count == 2);
        ModContent.GetInstance<StorageConfig>().TripleCapacity = true;
        player.position = new Vector2(2000, 1600);
        Check("Nearby crafting reaches beyond direct chest interaction", !StorageWorld.Near(player, chest.Position) && StorageCrafting.Sources(player).Count == 2);
        range.SetValue(config, 8);
        Check("Crafting respects a reduced configured range", StorageCrafting.Sources(player).Count == 0);
        range.SetValue(config, 36);
        enabled.SetValue(config, false);
        Check("Disabling nearby crafting disables custom chest materials", StorageCrafting.Sources(player).Count == 0 && crafting.AddMaterialsForCrafting(out _) == null);
        enabled.SetValue(config, true);
        chest.Owner = "other-player";
        Check("Crafting excludes other players' sorting chests", StorageCrafting.Sources(player).Count == 0);
        chest.Owner = state.OwnerId;
        player.position = new Vector2(1600, 1600);
        Recipe.FindRecipes();
        Check("The real recipe list includes materials from both overflow pages", Main.availableRecipe.Take(Main.numAvailableRecipes).Contains(craftingRecipe.RecipeIndex));
        int revision = chest.Revision;
        craftingRecipe.Create();
        Check("The real crafting engine consumes exact amounts from both pages", chest.Items[41].stack == 7 && chest.Items[119].stack == 8 && chest.Revision == revision + 2);
        var originalChest = Main.chest[0];
        Main.chest[0] = new Chest { x = 100, y = 100 };
        Main.chest[0].item[0] = new Item(ItemID.DirtBlock, 2);
        chest.Items[119] = new Item();
        Recipe.FindRecipes();
        Check("Ordinary and sorting chests can jointly satisfy one recipe", Main.availableRecipe.Take(Main.numAvailableRecipes).Contains(craftingRecipe.RecipeIndex));
        craftingRecipe.Create();
        Check("Mixed-source crafting consumes both actual chest inventories", Main.chest[0].item[0].IsAir && chest.Items[41].stack == 4);
        Main.chest[0] = originalChest;
        chest.Items[41] = new Item(ItemID.StoneBlock, 7); chest.Items[119] = new Item(ItemID.DirtBlock, 8); chest.Changed();
        var plan = StorageCrafting.Plan(craftingRecipe, new[] { new Item(ItemID.StoneBlock, 2) }, StorageCrafting.Sources(player));
        Check("Withdrawal planning uses inventory before storage", plan.Count == 2 && plan[0].Amount == 1 && plan[1].Amount == 2 && chest.Items[41].stack == 7);
        var groupSources = new[] { new CraftingSource(chest.Position, 1, 0, new Item(ItemID.BorealWood, 5)) };
        Check("Crafting plans support vanilla recipe groups", StorageCrafting.Plan(groupRecipe, Array.Empty<Item>(), groupSources).Single().Amount == 2);
        Check("Incomplete ingredient plans cannot begin crafting", StorageCrafting.Plan(craftingRecipe, Array.Empty<Item>(), Array.Empty<CraftingSource>()) == null);
        var persistent = new StoragePlayer(); persistent.CraftingItems.Add(Tagged("crafting-save", 4));
        var saved = new TagCompound(); persistent.SaveData(saved);
        var restored = new StoragePlayer(); restored.LoadData(saved);
        Check("Confirmed crafting materials survive player saving with mod data", restored.CraftingItems.Single().stack == 4 && ((TaggedMaterial)restored.CraftingItems.Single().ModItem).Tag == "crafting-save");

        Main.netMode = NetmodeID.Server; state.NetworkOwner = state.OwnerId;
        player.position = new Vector2(2000, 1600);
        var request = new TransferRequest { Sequence = state.NextSequence++, World = StorageWorld.WorldKey, Kind = TransferKind.CraftingWithdraw,
            Position = chest.Position, Slot = 41, Revision = chest.Revision, Amount = 3 };
        var receipt = StorageWorld.Process(player, request);
        Check("Server crafting withdrawals use the configured range", receipt.Status == "Withdrawn" && receipt.Moved == 3 && chest.Items[41].stack == 4);
        Check("Crafting withdrawal retry does not consume twice", StorageWorld.Process(player, request).Moved == 3 && chest.Items[41].stack == 4);
        request.Sequence = state.NextSequence++;
        Check("Stale crafting withdrawals preserve storage", StorageWorld.Process(player, request).Status == "Changed" && chest.Items[41].stack == 4);
        request.Sequence = state.NextSequence++; request.Revision = chest.Revision;
        chest.Owner = "other-player";
        Check("Server crafting withdrawal enforces ownership", StorageWorld.Process(player, request).Status == "NotOwner");
        chest.Owner = state.OwnerId;
        request.Sequence = state.NextSequence++; enabled.SetValue(config, false);
        Check("Server rejects crafting withdrawals when integration is disabled", StorageWorld.Process(player, request).Status == "OutOfRange");
        enabled.SetValue(config, true);
        request.Sequence = state.NextSequence++; player.position = Vector2.Zero;
        Check("Server rejects distant crafting withdrawals", StorageWorld.Process(player, request).Status == "OutOfRange");
        player.position = new Vector2(1600, 1600);

        Main.netMode = NetmodeID.MultiplayerClient;
        crafting.OnEnterWorld();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        int token = (int)typeof(StorageCraftingPlayer).GetField("token", flags).GetValue(crafting);
        crafting.BeginSnapshot(token, 123, 2);
        crafting.SnapshotSlot(token, new CraftingSource(chest.Position, chest.Revision, 41, new Item(ItemID.StoneBlock, 4)));
        crafting.SnapshotSlot(token, new CraftingSource(chest.Position, chest.Revision, 119, new Item(ItemID.DirtBlock, 8)));
        crafting.EndSnapshot(token);
        Check("Remote snapshots make the recipe visible", Main.availableRecipe.Take(Main.numAvailableRecipes).Contains(craftingRecipe.RecipeIndex));
        Main.CraftItem(craftingRecipe);
        Check("A multiplayer craft waits for confirmed material withdrawals", Main.mouseItem.IsAir && crafting.IsBusy && state.CraftingItems.Count == 0);
        var queue = (Queue<CraftingWithdrawal>)typeof(StorageCraftingPlayer).GetField("withdrawals", flags).GetValue(crafting);
        Check("The craft requests the two required material stacks", queue.Count == 2 && queue.Sum(w => w.Amount) == 5);
        int initialRevision = chest.Revision;
        while (queue.TryDequeue(out var withdrawal)) {
            request = new TransferRequest { Sequence = state.NextSequence++, World = StorageWorld.WorldKey, Kind = TransferKind.CraftingWithdraw,
                Position = withdrawal.Position, Slot = withdrawal.Slot, Revision = withdrawal.Revision, Amount = withdrawal.Amount };
            state.Pending = request;
            Main.netMode = NetmodeID.Server; receipt = StorageWorld.Process(player, request);
            Main.netMode = NetmodeID.MultiplayerClient; state.Complete(receipt);
            Check("Confirmed crafting material is staged before producing output", !receipt.Returned.IsAir && Main.mouseItem.IsAir);
        }
        Check("Multiple withdrawals advance the same chest revision", chest.Revision == initialRevision + 2 && state.CraftingItems.Sum(i => i.stack) == 5);
        typeof(StorageCraftingPlayer).GetMethod("Advance", flags).Invoke(crafting, null);
        Check("Confirmed materials produce one item through the real crafting entry point", Main.mouseItem.type == ItemID.GrayBrick && Main.mouseItem.stack == 1 && state.CraftingItems.Count == 0 && !crafting.IsBusy);
        Check("Crafting consumes only the requested stored materials", chest.Items[41].stack == 1 && chest.Items[119].stack == 6);
        Main.mouseItem = new Item();
        state.CraftingItems.Add(Tagged("recovered", 2));
        crafting.OnEnterWorld();
        typeof(StorageCraftingPlayer).GetMethod("ReleaseItems", flags).Invoke(crafting, null);
        Check("Re-entering a world returns staged materials without crafting an item", state.CraftingItems.Count == 0 && Main.mouseItem.IsAir && player.inventory.Any(i => i.ModItem is TaggedMaterial tagged && tagged.Tag == "recovered" && i.stack == 2));
        for (int i = 0; i < 50; i++) player.inventory[i] = new Item(ItemID.ClayBlock, 9999);
        chest.Items[41] = new Item(ItemID.StoneBlock, 4); chest.Items[119] = new Item(ItemID.DirtBlock, 8); chest.Changed();
        token = (int)typeof(StorageCraftingPlayer).GetField("token", flags).GetValue(crafting);
        crafting.BeginSnapshot(token, 456, 2);
        crafting.SnapshotSlot(token, new CraftingSource(chest.Position, chest.Revision, 41, chest.Items[41].Clone()));
        crafting.SnapshotSlot(token, new CraftingSource(chest.Position, chest.Revision, 119, chest.Items[119].Clone()));
        crafting.EndSnapshot(token);
        Main.CraftItem(craftingRecipe);
        Check("A full inventory can still begin crafting from sorting chests", crafting.IsBusy && Main.mouseItem.IsAir);
        var firstWithdrawal = queue.Dequeue();
        request = new TransferRequest { Sequence = state.NextSequence++, World = StorageWorld.WorldKey, Kind = TransferKind.CraftingWithdraw,
            Position = firstWithdrawal.Position, Slot = firstWithdrawal.Slot, Revision = firstWithdrawal.Revision, Amount = firstWithdrawal.Amount };
        state.Pending = request;
        Main.netMode = NetmodeID.Server; receipt = StorageWorld.Process(player, request);
        Main.netMode = NetmodeID.MultiplayerClient; state.Complete(receipt);
        var lastWithdrawal = queue.Dequeue();
        request = new TransferRequest { Sequence = state.NextSequence++, World = StorageWorld.WorldKey, Kind = TransferKind.CraftingWithdraw,
            Position = lastWithdrawal.Position, Slot = lastWithdrawal.Slot, Revision = lastWithdrawal.Revision, Amount = lastWithdrawal.Amount };
        state.Pending = request;
        Main.playerInventory = false; crafting.PostUpdate();
        Check("Closing inventory cancels crafting and preserves staged items in a full inventory", !crafting.IsBusy && Main.mouseItem.IsAir && state.Returns.Sum(i => i.stack) == 3 && state.Pending == request);
        Main.netMode = NetmodeID.Server; receipt = StorageWorld.Process(player, request);
        Main.netMode = NetmodeID.MultiplayerClient; state.Complete(receipt); state.Complete(receipt);
        Check("A late receipt after cancellation returns materials exactly once", state.Pending == null && state.Returns.Sum(i => i.stack) == 5 && Main.mouseItem.IsAir);
        Main.netMode = NetmodeID.SinglePlayer;
    }

    private void VerifyChestActions(Player player, SortingChestEntity chest)
    {
        chest.Items = Enumerable.Range(0, 120).Select(_ => new Item()).ToArray();
        chest.Items[41] = new Item(ItemID.StoneBlock, 20);
        chest.Items[119] = new Item(ItemID.StoneBlock, 30);
        chest.Items[10] = new Item(ItemID.DirtBlock, 10);
        StorageActions.Sort(chest, 120);
        Check("Sort merges matching stacks across all pages", chest.Items.Count(i => !i.IsAir) == 2 && chest.Items.Single(i => i.type == ItemID.StoneBlock).stack == 50);
        Check("Sort puts items in order before empty slots", !chest.Items[0].IsAir && !chest.Items[1].IsAir && chest.Items[0].type < chest.Items[1].type && chest.Items.Skip(2).All(i => i.IsAir));
        chest.Items[119] = Tagged("overflow", 7);
        var overflow = chest.Items[119];
        StorageActions.Sort(chest, 40);
        Check("Sorting 40 slots preserves overflow objects and data", ReferenceEquals(chest.Items[119], overflow) && ((TaggedMaterial)chest.Items[119].ModItem).Tag == "overflow");
        chest.Items[0] = Tagged("a", 3); chest.Items[1] = Tagged("b", 4); chest.Items[2] = Tagged("a", 5);
        StorageActions.Sort(chest, 40);
        Check("Sort respects modded stacking restrictions", chest.Items.Take(40).Count(i => !i.IsAir) == 2 && chest.Items.Take(40).Single(i => !i.IsAir && ((TaggedMaterial)i.ModItem).Tag == "a").stack == 8);

        var stone = new Item(ItemID.StoneBlock, 20);
        var contents = Enumerable.Range(0, 120).Select(_ => new Item()).ToArray();
        Check("Deposit all skips the hotbar", !StorageActions.CanDeposit(stone, 0, StorageCategory.Blocks, ChestAction.DepositAll, contents, 120));
        Check("Deposit all accepts matching backpack items", StorageActions.CanDeposit(stone, 10, StorageCategory.Blocks, ChestAction.DepositAll, contents, 120));
        stone.favorited = true;
        Check("Deposit all protects favorite items", !StorageActions.CanDeposit(stone, 10, StorageCategory.Blocks, ChestAction.DepositAll, contents, 120));
        stone.favorited = false;
        Check("Deposit all respects the selected category", !StorageActions.CanDeposit(stone, 10, StorageCategory.Ammo, ChestAction.DepositAll, contents, 120));
        Check("Quick stack skips new item types", !StorageActions.CanDeposit(stone, 10, StorageCategory.Blocks, ChestAction.QuickStack, contents, 120));
        contents[41] = new Item(ItemID.StoneBlock);
        Check("Quick stack matches across active pages", StorageActions.CanDeposit(stone, 0, StorageCategory.Blocks, ChestAction.QuickStack, contents, 120));
        Check("Quick stack ignores disabled overflow pages", !StorageActions.CanDeposit(stone, 10, StorageCategory.Blocks, ChestAction.QuickStack, contents, 40));

        for (int i = 0; i < 58; i++) player.inventory[i] = new Item();
        player.inventory[0] = new Item(ItemID.StoneBlock, stone.maxStack - 3) { favorited = true };
        Check("Restock requests only the missing quantity", StorageActions.InventorySpace(player, stone, true) == 3);
        Item rest = StorageActions.IntoInventory(player, stone.Clone(), true);
        Check("Restock fills favorites and leaves new slots empty", rest.stack == 17 && player.inventory[0].stack == stone.maxStack && player.inventory[0].favorited && player.inventory.Skip(1).All(i => i.IsAir));
        for (int i = 0; i < 50; i++) player.inventory[i] = new Item(ItemID.DirtBlock, 9999);
        Check("Loot all detects a full inventory", StorageActions.InventorySpace(player, stone, false) == 0);
        player.inventory[11].TurnToAir();
        Check("Loot all uses an available inventory slot", StorageActions.IntoInventory(player, stone.Clone(), false).IsAir && player.inventory[11].stack == 20);

        Main.netMode = NetmodeID.SinglePlayer;
        player.position = new Vector2(1600, 1600);
        var state = player.GetModPlayer<StoragePlayer>();
        state.NextSequence = 1000;
        state.Pending = null; state.Returns.Clear(); Main.mouseItem = new Item();
        chest.Items = Enumerable.Range(0, 120).Select(_ => new Item()).ToArray();
        chest.Items[119] = Tagged("split", 12);
        var partial = new TransferRequest { Sequence = state.NextSequence++, World = StorageWorld.WorldKey, Kind = TransferKind.Withdraw, Position = chest.Position, Slot = 119, Revision = chest.Revision, Amount = 5, ToInventory = true, ExistingOnly = true };
        var receipt = StorageWorld.Process(player, partial);
        Check("Partial withdrawal preserves quantity and modded data", receipt.Returned.stack == 5 && chest.Items[119].stack == 7 && ((TaggedMaterial)receipt.Returned.ModItem).Tag == "split");
        StorageWorld.Process(player, partial);
        Check("Partial withdrawal retry executes once", chest.Items[119].stack == 7);
        var loaded = TransferRequest.Load(partial.Save());
        Check("Bulk transfer destination and amount survive saving", loaded.Amount == 5 && loaded.ToInventory && loaded.ExistingOnly);
        using (var wire = new MemoryStream()) {
            using var writer = new BinaryWriter(wire, System.Text.Encoding.UTF8, true);
            partial.Write(writer); wire.Position = 0;
            using var reader = new BinaryReader(wire);
            var network = TransferRequest.Read(reader);
            Check("Bulk transfer parameters survive networking", network.Amount == 5 && network.ToInventory && network.ExistingOnly);
        }
        var sort = new TransferRequest { Sequence = state.NextSequence++, World = StorageWorld.WorldKey, Kind = TransferKind.Sort, Position = chest.Position, Revision = chest.Revision };
        receipt = StorageWorld.Process(player, sort);
        int version = chest.Revision;
        Check("Sort transaction operates on the owned chest", receipt.Status == "Sorted" && chest.Items[0].stack == 7 && chest.Items[119].IsAir);
        StorageWorld.Process(player, sort);
        Check("Sort transaction retry executes once", chest.Revision == version);
        sort.Sequence = state.NextSequence++;
        Check("Sort rejects a stale snapshot", StorageWorld.Process(player, sort).Status == "Changed");
        sort.Sequence = state.NextSequence++; sort.Revision = chest.Revision;
        chest.Owner = "another-owner";
        Check("Sort checks chest ownership", StorageWorld.Process(player, sort).Status == "NotOwner");
        chest.Owner = state.OwnerId;
        sort.Sequence = state.NextSequence++; player.position = Vector2.Zero;
        Check("Sort checks interaction distance", StorageWorld.Process(player, sort).Status == "OutOfRange");
        player.position = new Vector2(1600, 1600);

        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var start = typeof(StorageUI).GetMethod("StartAction", flags);
        var pump = typeof(StorageUI).GetMethod("PumpAction", flags);
        var actionField = typeof(StorageUI).GetField("bulkAction", flags);
        void Run(ChestAction action) {
            StorageUI.OpenChest(chest.Position);
            start.Invoke(null, new object[] { action });
            for (int i = 0; i < 150 && (ChestAction)actionField.GetValue(null) != ChestAction.None; i++) pump.Invoke(null, null);
            Check($"{action} queue completes", (ChestAction)actionField.GetValue(null) == ChestAction.None && state.Pending == null && state.Returns.Count == 0);
        }
        chest.Items = Enumerable.Range(0, 120).Select(_ => new Item()).ToArray();
        for (int i = 0; i < 58; i++) player.inventory[i] = new Item();
        player.inventory[0] = new Item(ItemID.StoneBlock, 3);
        player.inventory[10] = new Item(ItemID.StoneBlock, 20);
        player.inventory[11] = new Item(ItemID.DirtBlock, 7) { favorited = true };
        player.inventory[12] = new Item(ItemID.IronBroadsword);
        Run(ChestAction.DepositAll);
        Check("Deposit all moves eligible items and preserves protected slots", chest.Items[0].stack == 20 && player.inventory[10].IsAir && player.inventory[0].stack == 3 && player.inventory[11].stack == 7 && player.inventory[12].type == ItemID.IronBroadsword);
        player.inventory[13] = new Item(ItemID.DirtBlock, 8);
        Run(ChestAction.QuickStack);
        Check("Quick stack moves matching hotbar items and leaves new types", chest.Items[0].stack == 23 && player.inventory[0].IsAir && player.inventory[13].stack == 8);
        player.inventory[0] = new Item(ItemID.StoneBlock, stone.maxStack - 4);
        Run(ChestAction.Restock);
        Check("Restock queue withdraws exactly the inventory deficit", chest.Items[0].stack == 19 && player.inventory[0].stack == stone.maxStack);
        chest.Items[119] = new Item(ItemID.StoneBlock, 6);
        Run(ChestAction.LootAll);
        Check("Loot all reaches every page and leaves the mouse free", chest.Items.All(i => i.IsAir) && Main.mouseItem.IsAir && player.inventory.Where(i => i.type == ItemID.StoneBlock).Sum(i => i.stack) == stone.maxStack + 25);
        chest.Items[0] = new Item(ItemID.StoneBlock, 12);
        for (int i = 0; i < 50; i++) player.inventory[i] = new Item(ItemID.DirtBlock, 9999);
        Run(ChestAction.LootAll);
        Check("Loot all leaves items in the chest when inventory is full", chest.Items[0].stack == 12 && state.Returns.Count == 0);
        StorageUI.Close();
    }

    private void VerifyInterfaceCoordinates()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var boundsMethod = typeof(StorageUI).GetMethod("Bounds", flags);
        var clickMethod = typeof(StorageUI).GetMethod("Click", flags);
        var slotMethod = typeof(StorageUI).GetMethod("SlotBounds", flags);
        var pageMethod = typeof(StorageUI).GetMethod("PageBounds", flags);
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
                Check($"Panel layout uses the UI viewport at {scale:P0}", panel.X == 73 && panel.Width == 650 && panel.Bottom <= Main.screenHeight && panel.Y >= 252);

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
                bool slotsAligned = Enumerable.Range(0, 40).All(i => Aligned((Rectangle)slotMethod.Invoke(null, new object[] { panel, i })));
                Check($"All chest slots follow the visible cursor at {scale:P0}", slotsAligned);
                bool pagesAligned = Enumerable.Range(0, 3).All(p => Aligned((Rectangle)pageMethod.Invoke(null, new object[] { panel, p })));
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
