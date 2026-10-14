using System.ComponentModel;
using Terraria.ModLoader;
using Terraria.ModLoader.Config;

namespace SmartSortStorage.Common;

public sealed class StorageConfig : ModConfig
{
    public override ConfigScope Mode => ConfigScope.ServerSide;
    [DefaultValue(true)]
    public bool TripleCapacity = true;
    public static int Capacity => ModContent.GetInstance<StorageConfig>().TripleCapacity ? 120 : 40;
}
