using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using SmartSortStorage.Content;
using SmartSortStorage.UI;

namespace SmartSortStorage.Common;

public sealed class StorageWorld : ModSystem
{
    public static string WorldKey => Main.ActiveWorldFileData.UniqueId.ToString("N");
    public readonly Dictionary<string, TransferReceipt> Receipts = new();
    public readonly Dictionary<string, TransferReceipt> Transactions = new();
    public readonly Dictionary<int, TransferRequest> LegacyPending = new();
    public override void ClearWorld() { Receipts.Clear(); Transactions.Clear(); LegacyPending.Clear(); StorageUI.Close(); }
    public override void SaveWorldData(TagCompound tag) {
        tag["receipts"] = Receipts.Select(p => new TagCompound { ["owner"] = p.Key, ["receipt"] = p.Value.Save() }).ToList();
        tag["transactions"] = Transactions.Select(p => new TagCompound { ["key"] = p.Key, ["receipt"] = p.Value.Save() }).ToList();
    }
    public override void LoadWorldData(TagCompound tag)
    {
        Receipts.Clear();
        Transactions.Clear();
        LegacyPending.Clear();
        foreach (var entry in tag.GetList<TagCompound>("receipts")) Receipts[entry.GetString("owner")] = TransferReceipt.Load(entry.GetCompound("receipt"));
        foreach (var entry in tag.GetList<TagCompound>("transactions")) Transactions[entry.GetString("key")] = TransferReceipt.Load(entry.GetCompound("receipt"));
    }

    // A player has only one outstanding operation. Keeping its latest receipt makes
    // packet retries and reconnects idempotent, including withdrawals.
    public TransferReceipt Once(string owner, long sequence, Func<TransferReceipt> execute)
    {
        if (Receipts.TryGetValue(owner, out var previous)) {
            if (sequence == previous.Sequence) return previous;
            if (sequence < previous.Sequence) return new TransferReceipt { Sequence = sequence, Status = "Stale" };
        }
        var result = execute();
        result.Sequence = sequence;
        Receipts[owner] = result;
        return result;
    }

    public static bool Near(Player player, Point16 position) => Microsoft.Xna.Framework.Vector2.DistanceSquared(player.Center, position.ToWorldCoordinates()) <= 12 * 16 * 12 * 16;
    public static bool TryChest(Point16 position, out SortingChestEntity chest)
    {
        chest = null;
        if (TileEntity.ByPosition.TryGetValue(position, out var entity) && entity is SortingChestEntity candidate && candidate.IsTileValidForEntity(position.X, position.Y)) {
            chest = candidate;
            return true;
        }
        return false;
    }

    public static TransferReceipt Process(Player player, TransferRequest request)
    {
        var state = player.GetModPlayer<StoragePlayer>();
        string owner = Main.netMode == NetmodeID.Server ? state.NetworkOwner : state.OwnerId;
        if (string.IsNullOrEmpty(owner) || request.World != WorldKey || request.Sequence <= 0)
            return new TransferReceipt { Operation = request.Operation, Sequence = request.Sequence, Status = "WrongWorld", Returned = request.Item.Clone() };
        var world = ModContent.GetInstance<StorageWorld>();
        if (request.Operation.Length == 0) {
            if (world.Transactions.TryGetValue("legacy:" + owner + ":" + request.Sequence, out var resolved)) return resolved;
            // Only an exact legacy receipt is safe to replay. Preserve ambiguous old escrow.
            if (!world.Receipts.TryGetValue(owner, out var old) || old.Sequence <= request.Sequence)
                return world.Once(owner, request.Sequence, () => Execute(player, owner, request));
            world.LegacyPending[player.whoAmI] = request;
            return new TransferReceipt { Sequence = request.Sequence, Status = "LegacyPending" };
        }
        if (!Guid.TryParseExact(request.Operation, "N", out _))
            return new TransferReceipt { Operation = request.Operation, Sequence = request.Sequence, Status = "Unavailable", Returned = request.Item.Clone() };
        string key = owner + ":" + request.Operation + ":" + request.Sequence;
        if (world.Transactions.TryGetValue(key, out var saved)) return saved;
        var result = Execute(player, owner, request);
        result.Operation = request.Operation; result.Sequence = request.Sequence;
        world.Transactions[key] = result;
        return result;
    }

    public bool ResolveLegacy(Player player, bool returnEscrow) {
        if (!LegacyPending.TryGetValue(player.whoAmI, out var request)) return false;
        string owner = Main.netMode == NetmodeID.Server ? player.GetModPlayer<StoragePlayer>().NetworkOwner : player.GetModPlayer<StoragePlayer>().OwnerId;
        if (owner.Length == 0 || request.World != WorldKey) return false;
        string key = "legacy:" + owner + ":" + request.Sequence;
        if (!Transactions.TryGetValue(key, out var receipt)) {
            receipt = new TransferReceipt { Sequence = request.Sequence, Status = "Recovered",
                Returned = returnEscrow && request.Kind is TransferKind.ChestDeposit or TransferKind.RemoteDeposit ? request.Item.Clone() : new Item() };
            Transactions[key] = receipt;
        }
        LegacyPending.Remove(player.whoAmI); StorageNetwork.DeliverReceipt(player, receipt); return true;
    }

    private static TransferReceipt Execute(Player player, string owner, TransferRequest request)
    {
        Item item = request.Item.Clone();
        var result = new TransferReceipt { Returned = item };
        if (player.dead || (byte)request.Kind > (byte)TransferKind.CraftingWithdraw) { result.Status = "Unavailable"; return result; }
        if ((request.Kind == TransferKind.ChestDeposit || request.Kind == TransferKind.RemoteDeposit) && (item.IsAir || item.stack <= 0 || item.stack > item.maxStack)) { result.Status = "Unavailable"; return result; }

        if (request.Kind == TransferKind.RemoteDeposit) {
            if (!player.HasItem(ModContent.ItemType<TransferChestItem>())) { result.Status = "NeedTransfer"; return result; }
            var targets = StorageEngine.Owned(owner).Where(c => c.Category == Categories.Classify(item)).ToArray();
            if (targets.Length == 0) { result.Status = "NoChest"; return result; }
            result.Moved = StorageEngine.Deposit(targets, item, StorageConfig.Capacity);
        }
        else {
            bool inRange = request.Kind == TransferKind.CraftingWithdraw
                ? StorageCrafting.InRange(player, request.Position, StorageCrafting.Range)
                : Near(player, request.Position);
            if (!TryChest(request.Position, out var chest) || !inRange) { result.Status = "OutOfRange"; return result; }
            if (chest.Owner != owner) { result.Status = "NotOwner"; return result; }
            if (request.Kind == TransferKind.Sort) {
                if (request.Revision != chest.Revision) { result.Status = "Changed"; return result; }
                StorageActions.Sort(chest, StorageConfig.Capacity);
                result.Status = "Sorted";
                return result;
            }
            if (request.Kind == TransferKind.Withdraw || request.Kind == TransferKind.CraftingWithdraw) {
                result.Returned = new Item();
                if ((uint)request.Slot >= SortingChestEntity.MaxSlots || request.Revision != chest.Revision || chest.Items[request.Slot].IsAir) { result.Status = "Changed"; return result; }
                if (request.Amount < 0 || (request.Kind == TransferKind.CraftingWithdraw && request.Amount == 0)) { result.Status = "Unavailable"; return result; }
                result.Returned = ItemLoader.TransferWithLimit(chest.Items[request.Slot], request.Amount == 0 ? chest.Items[request.Slot].stack : request.Amount);
                chest.Changed();
                result.Moved = result.Returned.stack;
                result.Status = "Withdrawn";
                return result;
            }
            if (chest.Category != Categories.Classify(item)) { result.Status = "WrongCategory"; return result; }
            if (request.ExistingOnly && !chest.Items.Take(StorageConfig.Capacity).Any(i => !i.IsAir && i.type == item.type && ItemLoader.CanStack(i, item))) { result.Status = "NoMatchingStack"; return result; }
            result.Moved = StorageEngine.Deposit(new[] { chest }, item, StorageConfig.Capacity);
        }
        result.Status = item.IsAir ? "Deposited" : result.Moved > 0 ? "Partial" : "Full";
        return result;
    }
}
