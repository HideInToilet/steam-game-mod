using Terraria;
using Terraria.ModLoader;

namespace SmartSortStorage.Common;

public sealed class StorageRecoveryCommand : ModCommand
{
    public override string Command => "storagepending";
    public override CommandType Type => CommandType.World | CommandType.Console;
    public override string Usage => "storagepending [player-slot return|complete]";
    public override string Description => "Reconcile a saved legacy transfer / 核对旧版暂存交易";
    public override void Action(CommandCaller caller, string input, string[] args) {
        if (!StorageRecoveryAccess.Allowed(caller)) { caller.Reply("Host only / 仅服主可操作"); return; }
        var world = ModContent.GetInstance<StorageWorld>();
        if (args.Length == 0) {
            foreach (var p in world.LegacyPending) caller.Reply($"{p.Key}: {Main.player[p.Key].name}, {p.Value.Kind}, {p.Value.Item.Name} x{p.Value.Item.stack}, #{p.Value.Sequence}");
            caller.Reply("Check storage/save backups first. return: restore uncommitted deposit; complete: already delivered. / 请先核对箱子和备份；return 返还未存入物品；complete 确认已到账。");
        }
        else if (args.Length == 2 && int.TryParse(args[0], out int slot) && (uint)slot < Main.maxPlayers && Main.player[slot].active
            && args[1] is "return" or "complete" && world.ResolveLegacy(Main.player[slot], args[1] == "return")) caller.Reply("Transfer reconciled / 交易已核对");
        else caller.Reply(Usage);
    }
}
