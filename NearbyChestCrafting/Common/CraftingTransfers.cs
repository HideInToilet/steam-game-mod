using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using NearbyChestCrafting.Common.Configs;

namespace NearbyChestCrafting.Common;

public sealed record MaterialTake(int Chest, int X, int Y, int Slot, int Type, int Prefix, int Amount);
public sealed class MaterialRequest
{
    public string Id = Guid.NewGuid().ToString("N"), World = "";
    public List<MaterialTake> Takes = new();
    public TagCompound Save() => new() { ["id"] = Id, ["world"] = World, ["takes"] = Takes.Select(t => new TagCompound {
        ["chest"] = t.Chest, ["x"] = t.X, ["y"] = t.Y, ["slot"] = t.Slot, ["type"] = t.Type, ["prefix"] = t.Prefix, ["amount"] = t.Amount }).ToList() };
    public static MaterialRequest Load(TagCompound tag) => new() { Id = tag.GetString("id"), World = tag.GetString("world"),
        Takes = tag.GetList<TagCompound>("takes").Select(t => new MaterialTake(t.GetInt("chest"), t.GetInt("x"), t.GetInt("y"), t.GetInt("slot"), t.GetInt("type"), t.GetInt("prefix"), t.GetInt("amount"))).ToList() };
    public void Write(BinaryWriter w) {
        w.Write(Id); w.Write(World); w.Write(Takes.Count);
        foreach (var t in Takes) { w.Write(t.Chest); w.Write(t.X); w.Write(t.Y); w.Write(t.Slot); w.Write(t.Type); w.Write(t.Prefix); w.Write(t.Amount); }
    }
    public static MaterialRequest Read(BinaryReader r) {
        var request = new MaterialRequest { Id = r.ReadString(), World = r.ReadString() };
        int count = r.ReadInt32();
        if (count < 0 || count > 1000) throw new IOException("Invalid material count");
        for (int i = 0; i < count; i++) request.Takes.Add(new(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32()));
        return request;
    }
}
public sealed class MaterialReceipt
{
    public string Id = "", World = "";
    public bool Accepted;
    public List<Item> Items = new();
    public TagCompound Save() => new() { ["id"] = Id, ["world"] = World, ["accepted"] = Accepted, ["items"] = Items.Select(ItemIO.Save).ToList() };
    public static MaterialReceipt Load(TagCompound t) => new() { Id = t.GetString("id"), World = t.GetString("world"), Accepted = t.GetBool("accepted"), Items = t.GetList<TagCompound>("items").Select(ItemIO.Load).ToList() };
    public void Write(BinaryWriter w) { w.Write(Id); w.Write(World); w.Write(Accepted); w.Write(Items.Count); foreach (var item in Items) ItemIO.Send(item, w, true, true); }
    public static MaterialReceipt Read(BinaryReader r) {
        var result = new MaterialReceipt { Id = r.ReadString(), World = r.ReadString(), Accepted = r.ReadBoolean() };
        int count = r.ReadInt32();
        if (count < 0 || count > 1000) throw new IOException("Invalid receipt count");
        for (int i = 0; i < count; i++) result.Items.Add(ItemIO.Receive(r, true, true));
        return result;
    }
}

public sealed class CraftingTransfers : ModSystem
{
    public static string World => Main.ActiveWorldFileData.UniqueId.ToString("N");
    public readonly Dictionary<string, MaterialReceipt> Receipts = new();
    public override void ClearWorld() => Receipts.Clear();
    public override void SaveWorldData(TagCompound tag) => tag["materialTransfers"] = Receipts.Select(p => new TagCompound { ["key"] = p.Key, ["receipt"] = p.Value.Save() }).ToList();
    public override void LoadWorldData(TagCompound tag) {
        Receipts.Clear();
        foreach (var t in tag.GetList<TagCompound>("materialTransfers")) Receipts[t.GetString("key")] = MaterialReceipt.Load(t.GetCompound("receipt"));
    }
    public MaterialReceipt Process(Player player, string recoveryKey, MaterialRequest request) {
        var result = new MaterialReceipt { Id = request.Id, World = request.World };
        if (request.World != World || recoveryKey.Length != 64 || !recoveryKey.All(Uri.IsHexDigit) || !Guid.TryParseExact(request.Id, "N", out _)) return result;
        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recoveryKey))) + ":" + request.Id;
        if (Receipts.TryGetValue(key, out var saved)) return saved;
        var config = NearbyChestCraftingConfig.Instance;
        bool valid = player.active && !player.dead && config is { Enabled: true } && request.Takes.Count is > 0 and <= 1000;
        var seen = new HashSet<(int, int)>();
        var seenItems = new HashSet<Item>(ReferenceEqualityComparer.Instance);
        var magic = new List<(MaterialTake Take, TileEntity Heart, Item Template)>();
        foreach (var take in request.Takes) {
            if (!valid || !seen.Add((take.Chest, take.Slot)) || take.Amount <= 0) { valid = false; break; }
            if (MagicStorageBridge.IsMagic(take.Chest)) {
                if (!MagicStorageBridge.TryResolve(player, take, config.RangeInTiles, out var heart, out var stored) || !seenItems.Add(stored)) { valid = false; break; }
                // Capture templates before withdrawals can reorder the storage's item list.
                magic.Add((take, heart, stored.Clone()));
                continue;
            }
            if (!ChestScanner.IsChestUsable(player, take.Chest, config.RangeInTiles)) { valid = false; break; }
            var chest = Main.chest[take.Chest];
            if (chest.x != take.X || chest.y != take.Y || (uint)take.Slot >= chest.item.Length) { valid = false; break; }
            var item = chest.item[take.Slot];
            if (item is null || item.IsAir || item.type != take.Type || item.prefix != take.Prefix || item.stack < take.Amount) { valid = false; break; }
        }
        if (valid) {
            foreach (var source in magic) {
                var item = MagicStorageBridge.Withdraw(player, source.Heart, source.Template, source.Take.Amount);
                if (item != null && !item.IsAir) result.Items.Add(item);
                if (item == null || item.IsAir || item.type != source.Take.Type || item.prefix != source.Take.Prefix || item.stack != source.Take.Amount) { valid = false; break; }
            }
            // A rejected partial withdrawal is returned through the receipt, never used to craft.
        }
        if (valid) {
            foreach (var take in request.Takes.Where(t => !MagicStorageBridge.IsMagic(t.Chest))) {
                result.Items.Add(ItemLoader.TransferWithLimit(Main.chest[take.Chest].item[take.Slot], take.Amount));
                if (Main.netMode == NetmodeID.Server) NetMessage.SendData(MessageID.SyncChestItem, -1, -1, null, take.Chest, take.Slot);
            }
            result.Accepted = true;
        }
        Receipts[key] = result;
        return result;
    }
}
