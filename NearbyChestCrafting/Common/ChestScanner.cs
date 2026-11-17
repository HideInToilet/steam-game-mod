using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;

namespace NearbyChestCrafting.Common;

internal readonly record struct NearbyChestSlot(int ChestIndex, int ChestX, int ChestY, int SlotIndex, Item Item);

internal static class ChestScanner
{
	private const float PixelsPerTile = 16f;
	private const float ChestSizeInPixels = 32f;

	public static List<NearbyChestSlot> FindMaterials(Player player, int rangeInTiles)
	{
		var result = new List<NearbyChestSlot>();
		float rangeInPixels = Math.Clamp(rangeInTiles, 8, 100) * PixelsPerTile;
		float rangeSquared = rangeInPixels * rangeInPixels;

		for (int chestIndex = 0; chestIndex < Main.chest.Length; chestIndex++) {
			Chest chest = Main.chest[chestIndex];
			if (!CanUseChest(player, chestIndex, chest, rangeSquared))
				continue;

			for (int slotIndex = 0; slotIndex < chest.item.Length; slotIndex++) {
				Item item = chest.item[slotIndex];
				if (item is not null && !item.IsAir && item.stack > 0)
					result.Add(new NearbyChestSlot(chestIndex, chest.x, chest.y, slotIndex, item));
			}
		}

		result.AddRange(MagicStorageBridge.FindMaterials(player, rangeInTiles));
		return result;
	}

	public static ulong ComputeStateHash(Player player, int rangeInTiles)
	{
		return ComputeStateHash(FindMaterials(player, rangeInTiles));
	}

	public static ulong ComputeStateHash(IEnumerable<NearbyChestSlot> sources)
	{
		const ulong offset = 14695981039346656037UL;
		const ulong prime = 1099511628211UL;
		ulong hash = offset;

		foreach (NearbyChestSlot source in sources) {
			hash = Mix(hash, (uint)source.ChestIndex, prime);
			hash = Mix(hash, (uint)source.ChestX, prime);
			hash = Mix(hash, (uint)source.ChestY, prime);
			hash = Mix(hash, (uint)source.SlotIndex, prime);
			hash = Mix(hash, (uint)source.Item.type, prime);
			hash = Mix(hash, (uint)source.Item.stack, prime);
			hash = Mix(hash, (uint)source.Item.prefix, prime);
		}

		return hash;
	}

	public static bool IsChestUsable(Player player, int chestIndex, int rangeInTiles)
	{
		if ((uint)chestIndex >= (uint)Main.chest.Length)
			return false;

		float rangeInPixels = Math.Clamp(rangeInTiles, 8, 100) * PixelsPerTile;
		return CanUseChest(player, chestIndex, Main.chest[chestIndex], rangeInPixels * rangeInPixels);
	}

	public static bool IsPositionInRange(Player player, int chestX, int chestY, int rangeInTiles)
	{
		float rangeInPixels = Math.Clamp(rangeInTiles, 8, 100) * PixelsPerTile;
		return IsPositionInRange(player, chestX, chestY, rangeInPixels * rangeInPixels);
	}

	private static bool CanUseChest(Player player, int chestIndex, Chest chest, float rangeSquared)
	{
		if (chest is null || chestIndex == player.chest || chest.x < 0 || chest.y < 0)
			return false;

		if (Chest.IsLocked(chest.x, chest.y))
			return false;

		return IsPositionInRange(player, chest.x, chest.y, rangeSquared);
	}

	private static bool IsPositionInRange(Player player, int chestX, int chestY, float rangeSquared)
	{
		Vector2 playerCenter = player.Center;
		float left = chestX * PixelsPerTile;
		float top = chestY * PixelsPerTile;
		float nearestX = MathHelper.Clamp(playerCenter.X, left, left + ChestSizeInPixels);
		float nearestY = MathHelper.Clamp(playerCenter.Y, top, top + ChestSizeInPixels);
		return Vector2.DistanceSquared(playerCenter, new Vector2(nearestX, nearestY)) <= rangeSquared;
	}

	private static ulong Mix(ulong hash, uint value, ulong prime)
	{
		hash ^= value;
		return hash * prime;
	}
}
