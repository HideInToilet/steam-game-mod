using System;
using System.Linq;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using SmartSortStorage.Content;

namespace SmartSortStorage.Common;

public enum ChestAction { None, LootAll, DepositAll, QuickStack, Restock }

public static class StorageActions
{
    public static bool CanDeposit(Item item, int slot, StorageCategory category, ChestAction action, Item[] contents, int capacity)
    {
        if (item.IsAir || item.favorited || item.type == ModContent.ItemType<TransferChestItem>() || Categories.Classify(item) != category) return false;
        if (action == ChestAction.DepositAll) return slot >= 10 && slot < 50;
        return action == ChestAction.QuickStack && slot >= 0 && slot < 50 && contents.Take(capacity).Any(i => !i.IsAir && i.type == item.type && ItemLoader.CanStack(i, item));
    }

    private static bool AcceptsSlot(int slot, Item item) => slot < 50 || (slot < 54 ? item.IsACoin : item.ammo > 0);

    public static int InventorySpace(Player player, Item item, bool existingOnly)
    {
        int space = 0;
        for (int i = 0; i < 58; i++) {
            Item target = player.inventory[i];
            if (target.IsAir) {
                if (!existingOnly && AcceptsSlot(i, item)) space += item.maxStack;
            }
            else if (target.type == item.type && ItemLoader.CanStack(target, item)) space += Math.Max(0, target.maxStack - target.stack);
        }
        return Math.Min(item.stack, space);
    }

    public static Item IntoInventory(Player player, Item item, bool existingOnly)
    {
        for (int pass = 0; pass < (existingOnly ? 1 : 2) && !item.IsAir; pass++) {
            for (int i = 0; i < 58 && !item.IsAir; i++) {
                Item target = player.inventory[i];
                if (pass == 0 && !target.IsAir && target.type == item.type && target.stack < target.maxStack) {
                    ItemLoader.TryStackItems(target, item, out _);
                    if (item.stack <= 0) item.TurnToAir();
                }
                else if (pass == 1 && target.IsAir && AcceptsSlot(i, item)) player.inventory[i] = ItemLoader.TransferWithLimit(item, item.maxStack);
            }
        }
        return item;
    }

    public static void Sort(SortingChestEntity chest, int capacity)
    {
        int limit = Math.Clamp(capacity, 0, chest.Items.Length);
        var sorted = chest.Items.Take(limit).Select(i => i.Clone()).ToArray();
        for (int i = 0; i < sorted.Length; i++) {
            if (sorted[i].IsAir) continue;
            for (int j = i + 1; j < sorted.Length && sorted[i].stack < sorted[i].maxStack; j++) {
                if (sorted[j].IsAir || sorted[i].type != sorted[j].type) continue;
                ItemLoader.TryStackItems(sorted[i], sorted[j], out _);
                if (sorted[j].stack <= 0) sorted[j].TurnToAir();
            }
        }
        var ordered = sorted.Where(i => !i.IsAir).OrderBy(i => i.type).ThenBy(i => i.prefix).ThenByDescending(i => i.stack).ToArray();
        for (int i = 0; i < limit; i++) chest.Items[i] = i < ordered.Length ? ordered[i] : new Item();
        chest.Changed();
    }
}
