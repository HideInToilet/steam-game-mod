using System.IO;
using Terraria.ModLoader;
using SmartSortStorage.Common;

namespace SmartSortStorage;

public sealed class SmartSortStorage : Mod
{
    public static SmartSortStorage Instance => ModContent.GetInstance<SmartSortStorage>();
    public override void HandlePacket(BinaryReader reader, int whoAmI) => StorageNetwork.Handle(reader, whoAmI);
}
