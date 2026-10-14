using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.ModLoader;
using SmartSortStorage.Content;

namespace SmartSortStorage.Common;

public static class StorageEngine
{
    public static IEnumerable<SortingChestEntity> Owned(string owner) => Terraria.DataStructures.TileEntity.ByID.Values
        .OfType<SortingChestEntity>().Where(c => c.Owner == owner && c.IsTileValidForEntity(c.Position.X, c.Position.Y))
        .OrderBy(c => c.Position.X).ThenBy(c => c.Position.Y);

    public static long Count(IEnumerable<SortingChestEntity> chests, int type) => chests.Sum(c => c.Items.Where(i => !i.IsAir && i.type == type).Sum(i => (long)i.stack));

    // Two passes fill existing stacks across the whole network before using empty slots.
    // ItemLoader preserves modded stacking restrictions and split/stack hooks.
    public static int Deposit(IEnumerable<SortingChestEntity> source, Item incoming, int capacity)
    {
        int before = incoming.stack;
        var chests = source.Where(c => c.Category == Categories.Classify(incoming)).ToArray();
        var changed = new HashSet<SortingChestEntity>();
        for (int pass = 0; pass < 2 && !incoming.IsAir; pass++) {
            foreach (var chest in chests) {
                for (int slot = 0; slot < Math.Clamp(capacity, 0, SortingChestEntity.MaxSlots) && !incoming.IsAir; slot++) {
                    Item destination = chest.Items[slot];
                    if (pass == 0 && !destination.IsAir && destination.type == incoming.type && destination.stack < destination.maxStack) {
                        if (ItemLoader.TryStackItems(destination, incoming, out int moved) && moved > 0) changed.Add(chest);
                        if (incoming.stack <= 0) incoming.TurnToAir();
                    }
                    else if (pass == 1 && destination.IsAir) {
                        chest.Items[slot] = ItemLoader.TransferWithLimit(incoming, incoming.maxStack);
                        chest.Items[slot].favorited = false;
                        changed.Add(chest);
                    }
                }
            }
        }
        foreach (var chest in changed) chest.Changed();
        return before - (incoming.IsAir ? 0 : incoming.stack);
    }
}
