using System.IO;
using Terraria.ModLoader;
using NearbyChestCrafting.Common.Networking;

namespace NearbyChestCrafting;

public sealed class NearbyChestCrafting : Mod
{
	internal static NearbyChestCrafting Instance { get; private set; }

	public override void Load()
	{
		Instance = this;
	}

	public override void Unload()
	{
		Instance = null;
	}

	public override void HandlePacket(BinaryReader reader, int whoAmI)
	{
		NearbyChestNetwork.HandlePacket(reader, whoAmI);
	}
}
