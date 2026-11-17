using System.IO;
using Terraria.ModLoader;
using NearbyChestCrafting.Common.Networking;
using NearbyChestCrafting.Common.Configs;
using Terraria;
using NearbyChestCrafting.Common.Players;
using NearbyChestCrafting.Common;

namespace NearbyChestCrafting;

public sealed class NearbyChestCrafting : Mod
{
	internal static NearbyChestCrafting Instance { get; private set; }

	// Optional integration contract. Zero means nearby crafting is disabled.
	public override object Call(params object[] args)
	{
		if (args.Length == 1 && args[0] is string action) {
			if (action == "CraftingBusy") return Main.LocalPlayer.GetModPlayer<ConfirmedCraftingPlayer>().Busy;
			if (action == "CraftingPreviews") return Main.LocalPlayer.GetModPlayer<ConfirmedCraftingPlayer>().Previews;
		}
		if (args.Length == 1 && args[0] is string command && command == "GetCraftingRange") {
			var config = NearbyChestCraftingConfig.Instance;
			return config is not null && config.Enabled ? System.Math.Clamp(config.RangeInTiles, 8, 100) : 0;
		}
		return base.Call(args);
	}

	public override void Load()
	{
		Instance = this;
		MagicStorageBridge.Load();
	}

	public override void Unload()
	{
		Instance = null;
		MagicStorageBridge.Unload();
	}

	public override void HandlePacket(BinaryReader reader, int whoAmI)
	{
		NearbyChestNetwork.HandlePacket(reader, whoAmI);
	}
}
