using System.ComponentModel;
using Terraria.ModLoader.Config;

namespace NearbyChestCrafting.Common.Configs;

public sealed class NearbyChestCraftingConfig : ModConfig
{
	public static NearbyChestCraftingConfig Instance;

	public override ConfigScope Mode => ConfigScope.ServerSide;

	[DefaultValue(true)]
	public bool Enabled;

	[DefaultValue(36)]
	[Range(8, 100)]
	[Increment(1)]
	[Slider]
	public int RangeInTiles;
}
