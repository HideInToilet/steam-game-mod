using System.IO;
using Terraria.ModLoader;
using Terraria;
using Terraria.DataStructures;
using SmartSortStorage.Common;

namespace SmartSortStorage;

public sealed class SmartSortStorage : Mod
{
    public static SmartSortStorage Instance => ModContent.GetInstance<SmartSortStorage>();
    public override void HandlePacket(BinaryReader reader, int whoAmI) => StorageNetwork.Handle(reader, whoAmI);
    public override object Call(params object[] args) {
        if (args.Length == 0 || args[0] is not string command) return base.Call(args);
        var player = Main.LocalPlayer;
        var crafting = player.GetModPlayer<StorageCraftingPlayer>();
        return command switch {
            "GetTransactionalSources" => crafting.TransactionalSources(),
            "BeginCraftingWithdrawal" when args.Length == 5 => crafting.BeginExternalWithdrawal((Point16)args[1], (int)args[2], (int)args[3], (int)args[4]),
            "CraftingWithdrawalStatus" => player.GetModPlayer<StoragePlayer>().ExternalCraftStatus,
            "ReleaseCraftingMaterials" => Release(crafting),
            _ => base.Call(args)
        };
    }
    private static bool Release(StorageCraftingPlayer crafting) { crafting.ReleaseExternal(); return true; }
}
