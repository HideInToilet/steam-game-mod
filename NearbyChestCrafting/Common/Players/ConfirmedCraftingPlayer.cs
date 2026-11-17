using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using NearbyChestCrafting.Common.Configs;
using NearbyChestCrafting.Common.Networking;

namespace NearbyChestCrafting.Common.Players;

public sealed class ConfirmedCraftingSystem : ModSystem
{
    public override void Load() => On_Main.CraftItem += Craft;
    private static void Craft(On_Main.orig_CraftItem orig, Recipe recipe) {
        var state = Main.LocalPlayer.GetModPlayer<ConfirmedCraftingPlayer>();
        if ((Main.netMode == NetmodeID.MultiplayerClient || MagicStorageBridge.Available) && NearbyChestCraftingConfig.Instance.Enabled && !state.Completing) state.Begin(recipe);
        else orig(recipe);
    }
}

public sealed class ConfirmedCraftingPlayer : ModPlayer
{
    public string RecoveryKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public MaterialRequest Pending;
    public readonly List<Item> Staged = new(), Returns = new();
    public bool Previews { get; private set; } = true;
    public bool Completing { get; private set; }
    public bool Busy => recipe != null;
    private Recipe recipe;
    private string world;
    private int retryTimer;
    private bool waitingSort;
    private MaterialReceipt incoming;
    private int expectedItems;
    private (Point16 Position, int Revision, int Slot, int Amount) currentSort;
    private readonly Queue<(Point16 Position, int Revision, int Slot, int Amount)> sorting = new();
    private Mod Storage => ModLoader.TryGetMod("SmartSortStorage", out var mod) && mod.Version >= new Version(0, 1, 5) ? mod : null;
    private bool Available(Recipe candidate) => Main.availableRecipe.Take(Main.numAvailableRecipes).Contains(candidate.RecipeIndex);
    public override void SaveData(TagCompound tag) {
        tag["recoveryKey"] = RecoveryKey;
        if (Pending != null) tag["pending"] = Pending.Save();
        tag["staged"] = Staged.Select(ItemIO.Save).ToList();
        tag["returns"] = Returns.Select(ItemIO.Save).ToList();
    }
    public override void LoadData(TagCompound tag) {
        if (tag.GetString("recoveryKey").Length == 64) RecoveryKey = tag.GetString("recoveryKey");
        Pending = tag.ContainsKey("pending") ? MaterialRequest.Load(tag.GetCompound("pending")) : null;
        Staged.Clear(); Staged.AddRange(tag.GetList<TagCompound>("staged").Select(ItemIO.Load));
        Returns.Clear(); Returns.AddRange(tag.GetList<TagCompound>("returns").Select(ItemIO.Load));
    }
    public override void OnEnterWorld() { recipe = null; sorting.Clear(); waitingSort = false; incoming = null; Previews = true; Completing = false; retryTimer = 0; }
    public override void PostUpdate() {
        if (Player.whoAmI != Main.myPlayer || Main.gameMenu) return;
        if (Pending != null && Pending.World == CraftingTransfers.World && retryTimer-- <= 0) { retryTimer = 180; NearbyChestNetwork.RequestMaterials(RecoveryKey, Pending); }
        if (Busy && (Player.dead || !Main.playerInventory || world != CraftingTransfers.World || !NearbyChestCraftingConfig.Instance.Enabled)) Cancel();
        if (Busy && Pending == null) Advance();
        if (!Busy) Release();
    }
    public override IEnumerable<Item> AddMaterialsForCrafting(out ItemConsumedCallback callback) {
        callback = null;
        return Player.whoAmI == Main.myPlayer && !Main.gameMenu ? Staged.Where(i => !i.IsAir) : null;
    }
    private IEnumerable<Item> Held() {
        var items = Player.inventory.Take(58).ToList();
        Item[] open = Player.chest switch { >= 0 => Main.chest[Player.chest]?.item, -2 => Player.bank.item, -3 => Player.bank2.item, -4 => Player.bank3.item, -5 => Player.bank4.item, _ => null };
        if (open != null) items.AddRange(open);
        if (Player.chest != -5 && Player.IsVoidVaultEnabled) items.AddRange(Player.bank4.item);
        foreach (var (materials, _) in PlayerLoader.GetModdedCraftingMaterials(Player)) items.AddRange(materials);
        return items.Where(i => i != null && !i.IsAir).Select(i => i.Clone()).ToArray();
    }
    private static bool Matches(Recipe recipe, Item item, Item ingredient) => !item.IsAir && ((item.type == ingredient.type && item.netID == ingredient.netID) || recipe.AcceptedByItemGroups(item.type, ingredient.type));
    public void Begin(Recipe candidate) {
        if (Busy || Pending != null || Player.dead || Returns.Count > 0) return;
        Recipe.FindRecipes();
        if (!Available(candidate)) return;
        Previews = false;
        try {
            Recipe.FindRecipes();
            if (Available(candidate)) { Completing = true; Main.CraftItem(candidate); return; }
            var held = Held().ToArray();
            var ordinary = Main.netMode == NetmodeID.MultiplayerClient ? Player.GetModPlayer<NearbyChestCraftingPlayer>().RemoteSources()
                : ChestScanner.FindMaterials(Player, NearbyChestCraftingConfig.Instance.RangeInTiles).Where(s => MagicStorageBridge.IsMagic(s.ChestIndex)).ToList();
            var custom = Main.netMode == NetmodeID.MultiplayerClient
                ? Storage?.Call("GetTransactionalSources") as List<(Point16 Position, int Revision, int Slot, Item Item)> ?? new()
                : new List<(Point16 Position, int Revision, int Slot, Item Item)>();
            var sources = ordinary.Select(s => s.Item).Concat(custom.Select(s => s.Item)).ToArray();
            var remaining = sources.Select(i => i.stack).ToArray();
            var taken = new int[sources.Length];
            foreach (var ingredient in candidate.requiredItem) {
                int needed = ingredient.stack;
                foreach (var item in held) {
                    if (!Matches(candidate, item, ingredient)) continue;
                    int used = Math.Min(needed, item.stack); item.stack -= used; needed -= used;
                }
                for (int i = 0; i < sources.Length && needed > 0; i++) {
                    if (!Matches(candidate, sources[i], ingredient)) continue;
                    int used = Math.Min(needed, remaining[i]); taken[i] += used; remaining[i] -= used; needed -= used;
                }
                if (needed > 0) return;
            }
            recipe = candidate; world = CraftingTransfers.World;
            for (int i = 0; i < custom.Count; i++) if (taken[i + ordinary.Count] > 0) {
                var s = custom[i]; sorting.Enqueue((s.Position, s.Revision, s.Slot, taken[i + ordinary.Count]));
            }
            var request = new MaterialRequest { World = world };
            for (int i = 0; i < ordinary.Count; i++) if (taken[i] > 0) {
                var s = ordinary[i]; request.Takes.Add(new(s.ChestIndex, s.ChestX, s.ChestY, s.SlotIndex, s.Item.type, s.Item.prefix, taken[i]));
            }
            if (request.Takes.Count > 0) { Pending = request; retryTimer = 180; NearbyChestNetwork.RequestMaterials(RecoveryKey, request); }
        }
        finally { Completing = false; Previews = !Busy; Recipe.FindRecipes(); }
    }
    public void Complete(MaterialReceipt receipt) {
        if (Pending == null || receipt.Id != Pending.Id || receipt.World != Pending.World || receipt.World != CraftingTransfers.World) return;
        Pending = null;
        Staged.AddRange(receipt.Items.Select(i => i.Clone()));
        Player.GetModPlayer<NearbyChestCraftingPlayer>().RejectRemoteConsumption();
        if (!receipt.Accepted || !Busy) Cancel();
    }
    public void BeginReceipt(string id, string receiptWorld, bool accepted, int count) {
        incoming = null;
        if (Pending == null || id != Pending.Id || receiptWorld != Pending.World || count < 0 || count > 1000) return;
        expectedItems = count; incoming = new MaterialReceipt { Id = id, World = receiptWorld, Accepted = accepted };
    }
    public void ReceiptItem(string id, Item item) {
        if (incoming != null && incoming.Id == id && incoming.Items.Count < expectedItems) incoming.Items.Add(item);
    }
    public void EndReceipt(string id) {
        if (incoming == null || incoming.Id != id || incoming.Items.Count != expectedItems) return;
        var receipt = incoming; incoming = null; Complete(receipt);
    }
    public void Advance() {
        if (!Busy || Pending != null) return;
        if (waitingSort) {
            int status = (int)(Storage?.Call("CraftingWithdrawalStatus") ?? 3);
            if (status == 1) return;
            waitingSort = false;
            if (status != 2) { Cancel(); return; }
            var rest = sorting.Select(s => s.Position == currentSort.Position ? (s.Position, currentSort.Revision + 1, s.Slot, s.Amount) : s).ToArray();
            sorting.Clear(); foreach (var s in rest) sorting.Enqueue(s);
        }
        if (sorting.TryDequeue(out currentSort)) {
            waitingSort = true;
            if (Storage?.Call("BeginCraftingWithdrawal", currentSort.Position, currentSort.Revision, currentSort.Slot, currentSort.Amount) is not true) Cancel();
            return;
        }
        try {
            Recipe.FindRecipes();
            bool mouseFits = Main.mouseItem.IsAir || (Main.mouseItem.type == recipe.createItem.type && Main.mouseItem.netID == recipe.createItem.netID && Main.mouseItem.stack + recipe.createItem.stack <= Main.mouseItem.maxStack && ItemLoader.CanStack(Main.mouseItem, recipe.createItem));
            if (Available(recipe) && mouseFits) { Completing = true; Main.CraftItem(recipe); }
        }
        finally { Completing = false; Cancel(); }
    }
    public void Cancel() {
        recipe = null; sorting.Clear(); waitingSort = false; Previews = true;
        Storage?.Call("ReleaseCraftingMaterials"); Release(); Recipe.FindRecipes();
    }
    private void Release() {
        Returns.AddRange(Staged.Where(i => !i.IsAir)); Staged.Clear();
        if (Player.dead) return;
        for (int i = Returns.Count - 1; i >= 0; i--) {
            var remaining = Player.GetItem(Player.whoAmI, Returns[i], GetItemSettings.InventoryEntityToPlayerInventorySettings);
            if (remaining.IsAir) Returns.RemoveAt(i); else Returns[i] = remaining;
        }
    }
}
