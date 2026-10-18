using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using SmartSortStorage.Content;

namespace SmartSortStorage.Common;

public sealed class StorageIdentity : ModSystem
{
    public readonly Dictionary<string, string> Credentials = new();
    internal readonly Dictionary<int, (string Owner, string Digest)> Claims = new();
    public static string NewSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static string Digest(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    public override void ClearWorld() { Credentials.Clear(); Claims.Clear(); }
    public override void SaveWorldData(TagCompound tag) => tag["credentials"] = Credentials.Select(p => new TagCompound { ["owner"] = p.Key, ["digest"] = p.Value }).ToList();
    public override void LoadWorldData(TagCompound tag) {
        ClearWorld();
        foreach (var p in tag.GetList<TagCompound>("credentials")) Credentials[p.GetString("owner")] = p.GetString("digest");
    }
    public bool Authenticate(Player player, string owner, string secret, bool trustedLocal = false)
    {
        if (!Guid.TryParseExact(owner, "N", out _) || secret.Length != 64 || !secret.All(Uri.IsHexDigit)) return false;
        var state = player.GetModPlayer<StoragePlayer>();
        string digest = Digest(secret);
        if (trustedLocal && Main.netMode == NetmodeID.SinglePlayer) Credentials[owner] = digest;
        if (!Credentials.TryGetValue(owner, out string saved)) {
            bool legacy = TileEntity.ByID.Values.OfType<SortingChestEntity>().Any(c => c.Owner == owner)
                || ModContent.GetInstance<StorageWorld>().Receipts.ContainsKey(owner);
            if (legacy) { Claims[player.whoAmI] = (owner, digest); return false; }
            Credentials[owner] = digest;
        }
        else if (saved != digest) { Claims[player.whoAmI] = (owner, digest); return false; }
        if (state.NetworkOwner.Length > 0 && state.NetworkOwner != owner) return false;
        state.NetworkOwner = owner; Claims.Remove(player.whoAmI);
        return true;
    }
    public bool Approve(int slot) {
        if ((uint)slot >= Main.maxPlayers || !Main.player[slot].active || !Claims.TryGetValue(slot, out var claim)) return false;
        Credentials[claim.Owner] = claim.Digest;
        foreach (var other in Main.player.Where(p => p.active && p.whoAmI != slot && p.GetModPlayer<StoragePlayer>().NetworkOwner == claim.Owner))
            other.GetModPlayer<StoragePlayer>().NetworkOwner = "";
        Main.player[slot].GetModPlayer<StoragePlayer>().NetworkOwner = claim.Owner;
        Claims.Remove(slot);
        StorageNetwork.IdentityResult(Main.player[slot], true);
        return true;
    }
}

// Recovery is restricted to the server console or the engine-verified host.
public sealed class StorageOwnerCommand : ModCommand
{
    public override string Command => "storageowner";
    public override CommandType Type => CommandType.World | CommandType.Console;
    public override string Usage => "storageowner [player-slot]";
    public override string Description => "List or approve sorting-chest ownership recovery / 列出或确认旧分类箱归属";
    public override void Action(CommandCaller caller, string input, string[] args) {
        if (!StorageRecoveryAccess.Allowed(caller)) { caller.Reply("Host only / 仅服主可操作"); return; }
        var identity = ModContent.GetInstance<StorageIdentity>();
        if (args.Length == 0) {
            foreach (var claim in identity.Claims)
                caller.Reply($"{claim.Key}: {Main.player[claim.Key].name} — {claim.Value.Owner}");
            caller.Reply("Verify the player and owner before: storageowner <slot> / 核实角色与箱子归属后输入槽位确认。");
        }
        else if (args.Length == 1 && int.TryParse(args[0], out int slot) && identity.Approve(slot)) caller.Reply("Ownership confirmed / 归属已确认");
        else caller.Reply(Usage);
    }
}

internal static class StorageRecoveryAccess
{
    internal static bool Allowed(CommandCaller caller) => caller.Player == null || Main.netMode == NetmodeID.SinglePlayer
        || NetMessage.DoesPlayerSlotCountAsAHost(caller.Player.whoAmI);
}
