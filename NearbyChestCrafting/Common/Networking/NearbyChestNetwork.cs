using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using NearbyChestCrafting.Common.Configs;
using NearbyChestCrafting.Common.Players;

namespace NearbyChestCrafting.Common.Networking;

internal static class NearbyChestNetwork
{
	private const int SnapshotChunkSize = 400;
	private const int MaximumSnapshotItems = 100000;

	public static void HandlePacket(BinaryReader reader, int whoAmI)
	{
		NearbyChestPacketType packetType = (NearbyChestPacketType)reader.ReadByte();
		switch (packetType) {
			case NearbyChestPacketType.SnapshotRequest when Main.netMode == NetmodeID.Server:
				SendSnapshot(whoAmI, reader.ReadUInt64());
				break;
			case NearbyChestPacketType.SnapshotStart when Main.netMode == NetmodeID.MultiplayerClient:
				ReceiveSnapshotStart(reader);
				break;
			case NearbyChestPacketType.SnapshotChunk when Main.netMode == NetmodeID.MultiplayerClient:
				ReceiveSnapshotChunk(reader);
				break;
			case NearbyChestPacketType.SnapshotEnd when Main.netMode == NetmodeID.MultiplayerClient:
				Main.LocalPlayer.GetModPlayer<NearbyChestCraftingPlayer>().FinishRemoteSnapshot();
				break;
			case NearbyChestPacketType.SnapshotUnchanged:
				break;
			case NearbyChestPacketType.ConsumeRequest when Main.netMode == NetmodeID.Server:
				ReceiveConsumeRequest(reader, whoAmI);
				break;
			case NearbyChestPacketType.SlotUpdate when Main.netMode == NetmodeID.MultiplayerClient:
				ReceiveSlotUpdate(reader);
				break;
			case NearbyChestPacketType.ConsumeRejected when Main.netMode == NetmodeID.MultiplayerClient:
				Main.LocalPlayer.GetModPlayer<NearbyChestCraftingPlayer>().RejectRemoteConsumption();
				Main.NewText(Language.GetTextValue("Mods.NearbyChestCrafting.Messages.MaterialChanged"), Color.OrangeRed);
				break;
		}
	}

	public static void SendSnapshotRequest(ulong knownHash)
	{
		if (Main.netMode != NetmodeID.MultiplayerClient)
			return;

		ModPacket packet = NewPacket(NearbyChestPacketType.SnapshotRequest);
		packet.Write(knownHash);
		packet.Send();
	}

	public static void SendConsumeRequest(int chestIndex, int slotIndex, int itemType, int amount)
	{
		if (Main.netMode != NetmodeID.MultiplayerClient)
			return;

		ModPacket packet = NewPacket(NearbyChestPacketType.ConsumeRequest);
		packet.Write(chestIndex);
		packet.Write(slotIndex);
		packet.Write(itemType);
		packet.Write(amount);
		packet.Send();
	}

	private static void SendSnapshot(int clientIndex, ulong knownHash)
	{
		if (!TryGetPlayer(clientIndex, out Player player))
			return;

		NearbyChestCraftingConfig config = NearbyChestCraftingConfig.Instance;
		List<NearbyChestSlot> sources = config is not null && config.Enabled
			? ChestScanner.FindMaterials(player, config.RangeInTiles)
			: new List<NearbyChestSlot>();
		ulong hash = ChestScanner.ComputeStateHash(sources);

		if (hash == knownHash) {
			NewPacket(NearbyChestPacketType.SnapshotUnchanged).Send(clientIndex);
			return;
		}

		ModPacket start = NewPacket(NearbyChestPacketType.SnapshotStart);
		start.Write(hash);
		start.Write(sources.Count);
		start.Send(clientIndex);

		for (int offset = 0; offset < sources.Count; offset += SnapshotChunkSize) {
			int count = Math.Min(SnapshotChunkSize, sources.Count - offset);
			ModPacket chunk = NewPacket(NearbyChestPacketType.SnapshotChunk);
			chunk.Write(count);
			for (int index = 0; index < count; index++)
				WriteSource(chunk, sources[offset + index]);
			chunk.Send(clientIndex);
		}

		NewPacket(NearbyChestPacketType.SnapshotEnd).Send(clientIndex);
	}

	private static void ReceiveSnapshotStart(BinaryReader reader)
	{
		ulong hash = reader.ReadUInt64();
		int expectedCount = reader.ReadInt32();
		if (expectedCount < 0 || expectedCount > MaximumSnapshotItems)
			return;

		Main.LocalPlayer.GetModPlayer<NearbyChestCraftingPlayer>().BeginRemoteSnapshot(hash, expectedCount);
	}

	private static void ReceiveSnapshotChunk(BinaryReader reader)
	{
		int count = reader.ReadInt32();
		if (count < 0 || count > SnapshotChunkSize)
			return;

		var chunk = new List<NearbyChestSlot>(count);
		for (int index = 0; index < count; index++)
			chunk.Add(ReadSource(reader));
		Main.LocalPlayer.GetModPlayer<NearbyChestCraftingPlayer>().AddRemoteSnapshotChunk(chunk);
	}

	private static void ReceiveConsumeRequest(BinaryReader reader, int clientIndex)
	{
		int chestIndex = reader.ReadInt32();
		int slotIndex = reader.ReadInt32();
		int expectedItemType = reader.ReadInt32();
		int amount = reader.ReadInt32();
		NearbyChestCraftingConfig config = NearbyChestCraftingConfig.Instance;

		if (!TryGetPlayer(clientIndex, out Player player) || config is null || !config.Enabled || amount <= 0 ||
			!ChestScanner.IsChestUsable(player, chestIndex, config.RangeInTiles)) {
			RejectConsumption(clientIndex);
			return;
		}

		Chest chest = Main.chest[chestIndex];
		if ((uint)slotIndex >= (uint)chest.item.Length) {
			RejectConsumption(clientIndex);
			return;
		}

		Item item = chest.item[slotIndex];
		if (item is null || item.IsAir || item.type != expectedItemType || amount > item.stack) {
			RejectConsumption(clientIndex);
			return;
		}

		item.stack -= amount;
		if (item.stack <= 0)
			item.TurnToAir();

		NetMessage.SendData(MessageID.SyncChestItem, -1, -1, null, chestIndex, slotIndex);
		SendSlotUpdate(chestIndex, slotIndex, item);
	}

	private static void SendSlotUpdate(int chestIndex, int slotIndex, Item item)
	{
		ModPacket packet = NewPacket(NearbyChestPacketType.SlotUpdate);
		packet.Write(chestIndex);
		packet.Write(slotIndex);
		packet.Write(item.type);
		packet.Write(item.stack);
		packet.Write(item.prefix);
		packet.Send();
	}

	private static void ReceiveSlotUpdate(BinaryReader reader)
	{
		int chestIndex = reader.ReadInt32();
		int slotIndex = reader.ReadInt32();
		int itemType = reader.ReadInt32();
		int stack = reader.ReadInt32();
		int prefix = reader.ReadInt32();
		Main.LocalPlayer.GetModPlayer<NearbyChestCraftingPlayer>().UpdateRemoteSlot(chestIndex, slotIndex, itemType, stack, prefix);
	}

	private static void RejectConsumption(int clientIndex)
	{
		NewPacket(NearbyChestPacketType.ConsumeRejected).Send(clientIndex);
	}

	private static void WriteSource(BinaryWriter writer, NearbyChestSlot source)
	{
		writer.Write(source.ChestIndex);
		writer.Write(source.ChestX);
		writer.Write(source.ChestY);
		writer.Write(source.SlotIndex);
		writer.Write(source.Item.type);
		writer.Write(source.Item.stack);
		writer.Write(source.Item.prefix);
	}

	private static NearbyChestSlot ReadSource(BinaryReader reader)
	{
		int chestIndex = reader.ReadInt32();
		int chestX = reader.ReadInt32();
		int chestY = reader.ReadInt32();
		int slotIndex = reader.ReadInt32();
		int itemType = reader.ReadInt32();
		int stack = reader.ReadInt32();
		int prefix = reader.ReadInt32();
		var item = new Item();
		item.SetDefaults(itemType);
		item.stack = stack;
		item.prefix = prefix;
		return new NearbyChestSlot(chestIndex, chestX, chestY, slotIndex, item);
	}

	private static ModPacket NewPacket(NearbyChestPacketType packetType)
	{
		ModPacket packet = global::NearbyChestCrafting.NearbyChestCrafting.Instance.GetPacket();
		packet.Write((byte)packetType);
		return packet;
	}

	private static bool TryGetPlayer(int playerIndex, out Player player)
	{
		player = null;
		if ((uint)playerIndex >= (uint)Main.maxPlayers)
			return false;

		player = Main.player[playerIndex];
		return player is not null && player.active;
	}
}
