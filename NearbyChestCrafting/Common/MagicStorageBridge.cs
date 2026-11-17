using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace NearbyChestCrafting.Common;

// Magic Storage owns item mutations and network updates; preview stacks are never consumed directly.
internal static class MagicStorageBridge
{
    private static Type heartType;
    private static MethodInfo storedItems, withdraw, canAccess;
    private static FieldInfo assignedNetwork;
    public static bool Available => heartType != null;
    public static bool IsMagic(int source) => source <= -2;

    public static void Load()
    {
        Unload();
        if (!ModLoader.TryGetMod("MagicStorage", out var magic)) return;
        var heart = magic.Code.GetType("MagicStorage.Components.TEStorageHeart");
        var component = magic.Code.GetType("MagicStorage.Components.TEStorageComponent");
        var security = magic.Code.GetType("MagicStorage.Common.Systems.SecuritySystem");
        storedItems = heart?.GetMethod("GetStoredItems", Type.EmptyTypes);
        withdraw = heart?.GetMethod("TryWithdraw", new[] { typeof(Item), typeof(bool), typeof(Player), typeof(bool) });
        assignedNetwork = component?.GetField("assignedNetwork", BindingFlags.Instance | BindingFlags.NonPublic);
        canAccess = security?.GetMethod("CanPlayerAccessImmediately", new[] { typeof(Player), typeof(int) });
        if (storedItems == null || withdraw == null || assignedNetwork == null || canAccess == null) {
            global::NearbyChestCrafting.NearbyChestCrafting.Instance.Logger.Warn("Magic Storage crafting integration disabled: required storage/security APIs are unavailable.");
            Unload(); return;
        }
        heartType = heart;
    }

    public static void Unload() { heartType = null; storedItems = withdraw = canAccess = null; assignedNetwork = null; }

    private static bool Usable(Player player, TileEntity entity, int range)
    {
        return Available && player.active && !player.dead && heartType.IsInstanceOfType(entity)
            && ChestScanner.IsPositionInRange(player, entity.Position.X, entity.Position.Y, range)
            && entity is ModTileEntity modEntity && modEntity.IsTileValidForEntity(entity.Position.X, entity.Position.Y)
            && canAccess.Invoke(null, new object[] { player, (int)assignedNetwork.GetValue(entity) }) is true;
    }

    private static Item[] Items(TileEntity heart) => ((IEnumerable<Item>)storedItems.Invoke(heart, null)).ToArray();

    public static IEnumerable<NearbyChestSlot> FindMaterials(Player player, int range)
    {
        if (!Available || Main.netMode == NetmodeID.MultiplayerClient) yield break;
        var seen = new HashSet<Item>(ReferenceEqualityComparer.Instance);
        foreach (var heart in TileEntity.ByID.Values.OrderBy(e => e.ID)) {
            if (!Usable(player, heart, range)) continue;
            var items = Items(heart);
            for (int slot = 0; slot < items.Length; slot++) {
                var item = items[slot];
                if (item != null && !item.IsAir && item.stack > 0 && seen.Add(item))
                    yield return new NearbyChestSlot(-heart.ID - 2, heart.Position.X, heart.Position.Y, slot, item.Clone());
            }
        }
    }

    public static bool TryResolve(Player player, MaterialTake take, int range, out TileEntity heart, out Item item)
    {
        heart = null; item = null;
        if (!IsMagic(take.Chest) || !TileEntity.ByID.TryGetValue(-take.Chest - 2, out heart)
            || heart.Position.X != take.X || heart.Position.Y != take.Y || !Usable(player, heart, range)) return false;
        var items = Items(heart);
        if ((uint)take.Slot >= items.Length) return false;
        item = items[take.Slot];
        return item != null && !item.IsAir && item.type == take.Type && item.prefix == take.Prefix && item.stack >= take.Amount;
    }

    public static Item Withdraw(Player player, TileEntity heart, Item template, int amount)
    {
        if (Main.netMode == NetmodeID.MultiplayerClient) throw new InvalidOperationException("Storage withdrawal requires authority.");
        var request = template.Clone(); request.stack = amount;
        return (Item)withdraw.Invoke(heart, new object[] { request, false, player, false });
    }
}
