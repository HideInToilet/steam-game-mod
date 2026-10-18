using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using SmartSortStorage.Content;
using SmartSortStorage.UI;

namespace SmartSortStorage.Common;

public sealed record CraftingSource(Point16 Position, int Revision, int Slot, Item Item);
public sealed record CraftingWithdrawal(Point16 Position, int Revision, int Slot, int Amount);

public static class StorageCrafting
{
    public static bool ExternalCoordinator => ModLoader.TryGetMod("NearbyChestCrafting", out var mod) && mod.Version >= new Version(1, 1, 3);
    public static bool ExternalBusy => ExternalCoordinator && ModLoader.GetMod("NearbyChestCrafting").Call("CraftingBusy") is true;
    public static bool ExternalPreviews => !ExternalCoordinator || ModLoader.GetMod("NearbyChestCrafting").Call("CraftingPreviews") is true;
    public static int Range => ModLoader.TryGetMod("NearbyChestCrafting", out var mod)
        && mod.Version >= new Version(1, 1, 2) && mod.Call("GetCraftingRange") is int range
        ? Math.Clamp(range, 0, 100) : 0;

    public static bool InRange(Player player, Point16 position, int range)
    {
        if (range <= 0) return false;
        var nearest = Vector2.Clamp(player.Center, new Vector2(position.X * 16, position.Y * 16),
            new Vector2(position.X * 16 + 32, position.Y * 16 + 32));
        return Vector2.DistanceSquared(player.Center, nearest) <= range * range * 256f;
    }

    public static List<CraftingSource> Sources(Player player)
    {
        int range = Range;
        var state = player.GetModPlayer<StoragePlayer>();
        string owner = Main.netMode == NetmodeID.Server ? state.NetworkOwner : state.OwnerId;
        var result = new List<CraftingSource>();
        if (range == 0 || string.IsNullOrEmpty(owner) || player.dead) return result;
        foreach (var chest in StorageEngine.Owned(owner)) {
            if (!InRange(player, chest.Position, range)) continue;
            for (int i = 0; i < chest.Items.Length; i++)
                if (!chest.Items[i].IsAir)
                    result.Add(new CraftingSource(chest.Position, chest.Revision, i, chest.Items[i]));
        }
        return result;
    }

    public static ulong Hash(IEnumerable<CraftingSource> sources)
    {
        ulong hash = 14695981039346656037UL;
        foreach (var source in sources)
            foreach (int value in new[] { (int)source.Position.X, source.Position.Y, source.Revision, source.Slot, source.Item.type, source.Item.stack, source.Item.prefix })
                hash = unchecked((hash ^ (uint)value) * 1099511628211UL);
        return hash;
    }

    public static bool Matches(Recipe recipe, Item item, Item ingredient) => !item.IsAir
        && ((item.type == ingredient.type && item.netID == ingredient.netID) || recipe.AcceptedByItemGroups(item.type, ingredient.type));

    // Plan against copies: finding a recipe must never alter actual storage.
    public static List<CraftingWithdrawal> Plan(Recipe recipe, IEnumerable<Item> available, IReadOnlyList<CraftingSource> sources)
    {
        var held = available.Where(i => !i.IsAir).Select(i => i.Clone()).ToArray();
        var remaining = sources.Select(s => s.Item.stack).ToArray();
        var taken = new int[sources.Count];
        foreach (Item ingredient in recipe.requiredItem) {
            int needed = ingredient.stack;
            foreach (Item item in held) {
                if (!Matches(recipe, item, ingredient)) continue;
                int used = Math.Min(needed, item.stack);
                item.stack -= used; needed -= used;
            }
            for (int i = 0; i < sources.Count && needed > 0; i++) {
                if (!Matches(recipe, sources[i].Item, ingredient)) continue;
                int used = Math.Min(needed, remaining[i]);
                remaining[i] -= used; taken[i] += used; needed -= used;
            }
            if (needed > 0) return null;
        }
        return sources.Select((s, i) => new CraftingWithdrawal(s.Position, s.Revision, s.Slot, taken[i]))
            .Where(w => w.Amount > 0).ToList();
    }
}

public sealed class StorageCraftingSystem : ModSystem
{
    public override void Load() => On_Main.CraftItem += CraftItem;
    private static void CraftItem(On_Main.orig_CraftItem orig, Recipe recipe)
    {
        var crafting = Main.LocalPlayer.GetModPlayer<StorageCraftingPlayer>();
        if (Main.netMode == NetmodeID.MultiplayerClient && StorageCrafting.Range > 0 && !StorageCrafting.ExternalCoordinator && !crafting.Completing) {
            crafting.Begin(recipe);
            return;
        }
        orig(recipe);
        if (StorageUI.Visible) StorageUI.Refresh();
    }
}

public sealed class StorageCraftingPlayer : ModPlayer
{
    private readonly List<CraftingSource> remote = new();
    private readonly List<CraftingSource> incoming = new();
    private readonly Queue<CraftingWithdrawal> withdrawals = new();
    private Recipe recipe;
    private int timer, token, expectedCount;
    private ulong hash = ulong.MaxValue, incomingHash;
    private bool previews = true;
    private bool awaitingSnapshot;
    private int snapshotTimeout;
    private string craftingWorld = "";
    public bool Completing { get; private set; }
    public bool IsBusy => recipe != null;
    private StoragePlayer State => Player.GetModPlayer<StoragePlayer>();

    public override IEnumerable<Item> AddMaterialsForCrafting(out ItemConsumedCallback itemConsumedCallback)
    {
        itemConsumedCallback = null;
        if (Main.gameMenu || Player.whoAmI != Main.myPlayer || StorageCrafting.Range == 0) return null;
        if (Main.netMode == NetmodeID.MultiplayerClient) {
            var items = State.CraftingItems.Where(i => !i.IsAir).ToList();
            if (previews && StorageCrafting.ExternalPreviews && recipe == null && State.Pending == null && State.Ready)
                items.AddRange(UsableRemote().Select(s => s.Item.Clone()));
            return items;
        }
        var sources = StorageCrafting.Sources(Player);
        itemConsumedCallback = (item, index) => {
            if ((uint)index < (uint)sources.Count && StorageWorld.TryChest(sources[index].Position, out var chest))
                chest.Changed();
        };
        return sources.Select(s => s.Item).ToList();
    }

    public override void OnEnterWorld()
    {
        recipe = null; withdrawals.Clear(); remote.Clear(); incoming.Clear();
        hash = ulong.MaxValue; token++; timer = 0; previews = true; Completing = false; awaitingSnapshot = false;
    }

    public override void PostUpdate()
    {
        if (Player.whoAmI != Main.myPlayer || Main.gameMenu) return;
        if (recipe != null) {
            if (Player.dead || !Main.playerInventory || craftingWorld != StorageWorld.WorldKey || StorageCrafting.Range == 0) Cancel();
            else if (State.Pending == null) Advance();
            return;
        }
        if (State.Pending == null && !StorageCrafting.ExternalBusy) ReleaseItems();
        if (awaitingSnapshot && --snapshotTimeout <= 0) awaitingSnapshot = false;
        if (timer-- > 0) return;
        timer = 15;
        if (Main.netMode == NetmodeID.MultiplayerClient) {
            if (!awaitingSnapshot && State.Pending == null && State.Ready && StorageCrafting.Range > 0) {
                awaitingSnapshot = true; snapshotTimeout = 180;
                StorageNetwork.CraftingView(++token, hash);
            }
        }
        else {
            ulong current = StorageCrafting.Hash(StorageCrafting.Sources(Player));
            if (current != hash) { hash = current; Recipe.FindRecipes(); }
        }
    }

    private List<CraftingSource> UsableRemote() => remote
        .Where(s => !s.Item.IsAir && StorageCrafting.InRange(Player, s.Position, StorageCrafting.Range)).ToList();

    public List<(Point16 Position, int Revision, int Slot, Item Item)> TransactionalSources() => State.Ready
        ? UsableRemote().Select(s => (s.Position, s.Revision, s.Slot, s.Item.Clone())).ToList() : new();
    public bool BeginExternalWithdrawal(Point16 position, int revision, int slot, int amount) {
        if (!State.Ready || State.Pending != null || !StorageCrafting.ExternalBusy || amount <= 0) return false;
        State.ExternalCraftStatus = 1;
        State.Pending = new TransferRequest { Sequence = State.NextSequence++, World = StorageWorld.WorldKey,
            Kind = TransferKind.CraftingWithdraw, Position = position, Revision = revision, Slot = slot, Amount = amount };
        StorageNetwork.SendTransfer(State.Pending);
        return true;
    }
    public void ReleaseExternal() { State.ExternalCraftStatus = 0; ReleaseItems(); StorageChanged(); }

    private IEnumerable<Item> HeldMaterials()
    {
        var items = Player.inventory.Take(58).ToList();
        Item[] chest = Player.chest switch {
            >= 0 => Main.chest[Player.chest]?.item,
            -2 => Player.bank.item, -3 => Player.bank2.item, -4 => Player.bank3.item, -5 => Player.bank4.item,
            _ => null
        };
        if (chest != null) items.AddRange(chest);
        if (Player.chest != -5 && Player.IsVoidVaultEnabled) items.AddRange(Player.bank4.item);
        foreach (var (materials, _) in PlayerLoader.GetModdedCraftingMaterials(Player)) items.AddRange(materials);
        return items;
    }

    private static bool Available(Recipe candidate) => Array.IndexOf(Main.availableRecipe, candidate.RecipeIndex, 0, Main.numAvailableRecipes) >= 0;

    public void Begin(Recipe candidate)
    {
        if (recipe != null || State.Pending != null || Player.dead) return;
        previews = false;
        try {
            Recipe.FindRecipes();
            if (Available(candidate)) {
                Completing = true;
                Main.CraftItem(candidate);
                return;
            }
            var plan = StorageCrafting.Plan(candidate, HeldMaterials(), UsableRemote());
            if (plan == null || plan.Count == 0) return;
            recipe = candidate; craftingWorld = StorageWorld.WorldKey;
            foreach (var request in plan) withdrawals.Enqueue(request);
            token++; incoming.Clear(); awaitingSnapshot = false;
        }
        finally { Completing = false; previews = true; Recipe.FindRecipes(); }
    }

    private void Advance()
    {
        if (withdrawals.TryDequeue(out var withdrawal)) {
            var request = new TransferRequest { Sequence = State.NextSequence++, World = craftingWorld,
                Kind = TransferKind.CraftingWithdraw, Position = withdrawal.Position, Slot = withdrawal.Slot,
                Revision = withdrawal.Revision, Amount = withdrawal.Amount };
            State.Pending = request;
            StorageNetwork.SendTransfer(request);
            return;
        }
        previews = false;
        try {
            Recipe.FindRecipes();
            bool mouseFits = Main.mouseItem.IsAir || (Main.mouseItem.type == recipe.createItem.type && Main.mouseItem.netID == recipe.createItem.netID
                && Main.mouseItem.stack + recipe.createItem.stack <= Main.mouseItem.maxStack
                && ItemLoader.CanStack(Main.mouseItem, recipe.createItem));
            if (Available(recipe) && mouseFits) {
                Completing = true;
                Main.CraftItem(recipe);
            }
        }
        finally { Completing = false; previews = true; Cancel(); }
    }

    public void Transferred(TransferRequest request, TransferReceipt receipt)
    {
        hash = ulong.MaxValue;
        remote.Clear();
        if (recipe == null || receipt.Moved != request.Amount || receipt.Status != "Withdrawn") {
            if (recipe != null && !Main.dedServ) Main.NewText(Categories.Text("CraftingChanged"), Color.OrangeRed);
            Cancel(); return;
        }
        // A successful withdrawal changes this chest's revision exactly once.
        var next = withdrawals.Select(w => w.Position == request.Position ? w with { Revision = request.Revision + 1 } : w).ToArray();
        withdrawals.Clear();
        foreach (var entry in next) withdrawals.Enqueue(entry);
    }

    private void Cancel()
    {
        recipe = null; withdrawals.Clear(); remote.Clear(); incoming.Clear(); token++;
        hash = ulong.MaxValue; timer = 0; awaitingSnapshot = false;
        ReleaseItems();
        Recipe.FindRecipes();
    }

    private void ReleaseItems()
    {
        if (State.CraftingItems.Count == 0) return;
        foreach (var item in State.CraftingItems) {
            if (item.IsAir) continue;
            var remaining = StorageActions.IntoInventory(Player, item, false);
            if (!remaining.IsAir) State.Returns.Add(remaining);
        }
        State.CraftingItems.Clear();
    }

    public void BeginSnapshot(int id, ulong stateHash, int count)
    {
        if (id != token || recipe != null || count < 0 || count > 100000) return;
        incoming.Clear(); incomingHash = stateHash; expectedCount = count;
    }
    public void SnapshotSlot(int id, CraftingSource source)
    {
        if (id == token && recipe == null && incoming.Count < expectedCount) incoming.Add(source);
    }
    public void EndSnapshot(int id)
    {
        if (id != token || recipe != null || incoming.Count != expectedCount) return;
        remote.Clear(); remote.AddRange(incoming); incoming.Clear(); hash = incomingHash; awaitingSnapshot = false;
        Recipe.FindRecipes();
    }

    public void SnapshotUnchanged(int id)
    {
        if (id != token) return;
        awaitingSnapshot = false;
        Recipe.FindRecipes();
    }

    public void StorageChanged()
    {
        remote.Clear(); incoming.Clear(); hash = ulong.MaxValue; token++; timer = 0; awaitingSnapshot = false;
    }
}
