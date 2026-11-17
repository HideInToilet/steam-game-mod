using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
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
			case NearbyChestPacketType.MaterialRequest when Main.netMode == NetmodeID.Server:
				string key = reader.ReadString();
				var request = MaterialRequest.Read(reader);
				if (!TryGetPlayer(whoAmI, out var requestingPlayer)) return;
				var receipt = ModContent.GetInstance<CraftingTransfers>().Process(requestingPlayer, key, request);
				SendMaterialReceipt(receipt, whoAmI);
				break;
			case NearbyChestPacketType.MaterialReceipt when Main.netMode == NetmodeID.MultiplayerClient:
				Main.LocalPlayer.GetModPlayer<ConfirmedCraftingPlayer>().BeginReceipt(reader.ReadString(), reader.ReadString(), reader.ReadBoolean(), reader.ReadInt32());
				break;
			case NearbyChestPacketType.MaterialReceiptItem when Main.netMode == NetmodeID.MultiplayerClient:
				Main.LocalPlayer.GetModPlayer<ConfirmedCraftingPlayer>().ReceiptItem(reader.ReadString(), ItemIO.Receive(reader, true, true));
				break;
			case NearbyChestPacketType.MaterialReceiptEnd when Main.netMode == NetmodeID.MultiplayerClient:
				Main.LocalPlayer.GetModPlayer<ConfirmedCraftingPlayer>().EndReceipt(reader.ReadString());
				break;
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
				// Crafting requires a confirmed withdrawal; legacy optimistic consumption is rejected.
				RejectConsumption(whoAmI);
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

	public static void RequestMaterials(string recoveryKey, MaterialRequest request) {
		if (Main.netMode == NetmodeID.SinglePlayer) {
			var receipt = ModContent.GetInstance<CraftingTransfers>().Process(Main.LocalPlayer, recoveryKey, request);
			Main.LocalPlayer.GetModPlayer<ConfirmedCraftingPlayer>().Complete(receipt);
			return;
		}
		if (Main.netMode != NetmodeID.MultiplayerClient) return;
		var packet = NewPacket(NearbyChestPacketType.MaterialRequest);
		packet.Write(recoveryKey); request.Write(packet); packet.Send();
	}
	private static void SendMaterialReceipt(MaterialReceipt receipt, int client) {
		var start = NewPacket(NearbyChestPacketType.MaterialReceipt);
		start.Write(receipt.Id); start.Write(receipt.World); start.Write(receipt.Accepted); start.Write(receipt.Items.Count); start.Send(client);
		foreach (var item in receipt.Items) {
			var slot = NewPacket(NearbyChestPacketType.MaterialReceiptItem); slot.Write(receipt.Id); ItemIO.Send(item, slot, true, true); slot.Send(client);
		}
		var end = NewPacket(NearbyChestPacketType.MaterialReceiptEnd); end.Write(receipt.Id); end.Send(client);
	}

	public static void SendSnapshotRequest(ulong knownHash)
	{
		if (Main.netMode != NetmodeID.MultiplayerClient)
			return;

		ModPacket packet = NewPacket(NearbyChestPacketType.SnapshotRequest);
		packet.Write(knownHash);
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
