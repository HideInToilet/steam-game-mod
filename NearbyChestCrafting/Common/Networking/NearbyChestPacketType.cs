namespace NearbyChestCrafting.Common.Networking;

internal enum NearbyChestPacketType : byte
{
	SnapshotRequest,
	SnapshotStart,
	SnapshotChunk,
	SnapshotEnd,
	SnapshotUnchanged,
	ConsumeRequest,
	SlotUpdate,
	ConsumeRejected,
	MaterialRequest,
	MaterialReceipt,
	MaterialReceiptItem,
	MaterialReceiptEnd
}

