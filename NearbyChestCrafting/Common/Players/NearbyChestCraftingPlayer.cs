using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using NearbyChestCrafting.Common.Configs;
using NearbyChestCrafting.Common.Networking;

namespace NearbyChestCrafting.Common.Players;

public sealed class NearbyChestCraftingPlayer : ModPlayer
{
	private const int RefreshInterval = 15;
	private int refreshTimer;
	private ulong lastNearbyChestState = ulong.MaxValue;
	private ulong remoteSnapshotHash = ulong.MaxValue;
	private readonly List<NearbyChestSlot> remoteMaterials = new();
	private readonly List<NearbyChestSlot> pendingRemoteMaterials = new();
	private ulong pendingSnapshotHash;
	private int pendingSnapshotCount;

	public override IEnumerable<Item> AddMaterialsForCrafting(out ItemConsumedCallback itemConsumedCallback)
	{
		itemConsumedCallback = null;
		NearbyChestCraftingConfig config = NearbyChestCraftingConfig.Instance;

		if (config is null || !config.Enabled || Main.gameMenu || Player.whoAmI != Main.myPlayer)
			return null;

		List<NearbyChestSlot> sources = Main.netMode == NetmodeID.MultiplayerClient
			? GetUsableRemoteMaterials(config.RangeInTiles)
			: ChestScanner.FindMaterials(Player, config.RangeInTiles);
		if (sources.Count == 0)
			return null;

		var materials = new List<Item>(sources.Count);
		var startingStacks = new int[sources.Count];
		var startingTypes = new int[sources.Count];
		for (int index = 0; index < sources.Count; index++) {
			NearbyChestSlot source = sources[index];
			materials.Add(source.Item);
			startingStacks[index] = source.Item.stack;
			startingTypes[index] = source.Item.type;
		}

		if (Main.netMode == NetmodeID.MultiplayerClient) {
			itemConsumedCallback = (item, index) => {
				if ((uint)index >= (uint)sources.Count)
					return;

				int consumedAmount = startingStacks[index] - item.stack;
				if (consumedAmount <= 0)
					return;

				NearbyChestSlot source = sources[index];
				remoteSnapshotHash = ulong.MaxValue;
				NearbyChestNetwork.SendConsumeRequest(source.ChestIndex, source.SlotIndex, startingTypes[index], consumedAmount);
			};
		}

		return materials;
	}

	public override void OnEnterWorld()
	{
		refreshTimer = 0;
		lastNearbyChestState = ulong.MaxValue;
		remoteSnapshotHash = ulong.MaxValue;
		remoteMaterials.Clear();
		pendingRemoteMaterials.Clear();
	}

	public override void PostUpdate()
	{
		if (Player.whoAmI != Main.myPlayer || Main.gameMenu)
			return;

		if (refreshTimer-- > 0)
			return;

		refreshTimer = RefreshInterval;
		NearbyChestCraftingConfig config = NearbyChestCraftingConfig.Instance;
		if (Main.netMode == NetmodeID.MultiplayerClient) {
			NearbyChestNetwork.SendSnapshotRequest(remoteSnapshotHash);
			return;
		}

		ulong currentState = config is not null && config.Enabled
			? ChestScanner.ComputeStateHash(Player, config.RangeInTiles)
			: 0UL;

		if (currentState == lastNearbyChestState)
			return;

		lastNearbyChestState = currentState;
		Recipe.FindRecipes();
	}

	internal void BeginRemoteSnapshot(ulong hash, int expectedCount)
	{
		pendingSnapshotHash = hash;
		pendingSnapshotCount = expectedCount;
		pendingRemoteMaterials.Clear();
	}

	internal void AddRemoteSnapshotChunk(List<NearbyChestSlot> chunk)
	{
		pendingRemoteMaterials.AddRange(chunk);
	}

	internal void FinishRemoteSnapshot()
	{
		if (pendingRemoteMaterials.Count != pendingSnapshotCount) {
			remoteSnapshotHash = ulong.MaxValue;
			pendingRemoteMaterials.Clear();
			return;
		}

		remoteMaterials.Clear();
		remoteMaterials.AddRange(pendingRemoteMaterials);
		pendingRemoteMaterials.Clear();
		remoteSnapshotHash = pendingSnapshotHash;
		Recipe.FindRecipes();
	}

	internal void UpdateRemoteSlot(int chestIndex, int slotIndex, int itemType, int stack, int prefix)
	{
		for (int index = 0; index < remoteMaterials.Count; index++) {
			NearbyChestSlot source = remoteMaterials[index];
			if (source.ChestIndex != chestIndex || source.SlotIndex != slotIndex)
				continue;

			SetItem(source.Item, itemType, stack, prefix);
			break;
		}

		remoteSnapshotHash = ulong.MaxValue;
		Recipe.FindRecipes();
	}

	internal void RejectRemoteConsumption()
	{
		remoteMaterials.Clear();
		pendingRemoteMaterials.Clear();
		remoteSnapshotHash = ulong.MaxValue;
		Recipe.FindRecipes();
	}

	private List<NearbyChestSlot> GetUsableRemoteMaterials(int rangeInTiles)
	{
		var result = new List<NearbyChestSlot>();
		foreach (NearbyChestSlot source in remoteMaterials) {
			if (source.ChestIndex == Player.chest || source.Item.IsAir || source.Item.stack <= 0)
				continue;

			if (ChestScanner.IsPositionInRange(Player, source.ChestX, source.ChestY, rangeInTiles))
				result.Add(source);
		}

		return result;
	}

	private static void SetItem(Item item, int itemType, int stack, int prefix)
	{
		if (itemType <= ItemID.None || stack <= 0) {
			item.TurnToAir();
			return;
		}

		item.SetDefaults(itemType);
		item.stack = stack;
		item.prefix = prefix;
	}
}
