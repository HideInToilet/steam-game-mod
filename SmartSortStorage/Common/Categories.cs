using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.Localization;

namespace SmartSortStorage.Common;

public enum StorageCategory : byte
{
    Tools, Weapons, Armor, Accessories, Ammo, Food, Potions, OresBars, Blocks, Furniture, Fishing, Materials, Coins, Misc
}

public static class Categories
{
    public const int Count = 14;
    public static bool Valid(StorageCategory category) => (byte)category < Count;
    public static string Name(StorageCategory category) => Language.GetTextValue("Mods.SmartSortStorage.Categories." + category);
    public static string Text(string key, params object[] args) => Language.GetTextValue("Mods.SmartSortStorage.UI." + key, args);
    public static Color Color(StorageCategory category) => category switch {
        StorageCategory.Tools => new Color(244, 182, 86),
        StorageCategory.Weapons => new Color(245, 103, 112),
        StorageCategory.Armor => new Color(149, 169, 210),
        StorageCategory.Accessories => new Color(204, 143, 239),
        StorageCategory.Ammo => new Color(221, 171, 123),
        StorageCategory.Food => new Color(147, 212, 111),
        StorageCategory.Potions => new Color(238, 136, 182),
        StorageCategory.OresBars => new Color(245, 218, 111),
        StorageCategory.Blocks => new Color(175, 177, 172),
        StorageCategory.Furniture => new Color(197, 153, 113),
        StorageCategory.Fishing => new Color(110, 192, 238),
        StorageCategory.Materials => new Color(106, 210, 188),
        StorageCategory.Coins => new Color(255, 220, 100),
        _ => new Color(185, 192, 205)
    };

    // Specific gameplay roles take priority over the general material/placeable flags.
    public static StorageCategory Classify(Item item)
    {
        if (item.IsAir) return StorageCategory.Misc;
        if (item.type >= ItemID.CopperCoin && item.type <= ItemID.PlatinumCoin) return StorageCategory.Coins;
        if (item.pick > 0 || item.axe > 0 || item.hammer > 0) return StorageCategory.Tools;
        if (item.fishingPole > 0 || item.bait > 0) return StorageCategory.Fishing;
        if (item.headSlot >= 0 || item.bodySlot >= 0 || item.legSlot >= 0) return StorageCategory.Armor;
        if (item.accessory) return StorageCategory.Accessories;
        if (item.ammo > 0) return StorageCategory.Ammo;
        if (item.consumable && item.buffType > 0 && (item.buffType == BuffID.WellFed || item.buffType == BuffID.WellFed2 || item.buffType == BuffID.WellFed3)) return StorageCategory.Food;
        if (item.consumable && (item.healLife > 0 || item.healMana > 0 || item.buffType > 0)) return StorageCategory.Potions;
        if (item.damage > 0) return StorageCategory.Weapons;
        if (item.createTile >= 0 && (item.createTile == TileID.MetalBars || TileID.Sets.Ore[item.createTile])) return StorageCategory.OresBars;
        if (item.createWall > 0 || (item.createTile >= 0 && Main.tileSolid[item.createTile] && !Main.tileFrameImportant[item.createTile])) return StorageCategory.Blocks;
        if (item.createTile >= 0) return StorageCategory.Furniture;
        if (item.material) return StorageCategory.Materials;
        return StorageCategory.Misc;
    }
}
