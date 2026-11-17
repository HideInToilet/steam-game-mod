using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using NearbyChestCrafting.Common;
using NearbyChestCrafting.Common.Configs;
using NearbyChestCrafting.Common.Players;

namespace NearbyChestCraftingTests;
public sealed class NearbyChestCraftingTests : Mod { }
public sealed class Verification : ModSystem
{
    private Recipe recipe, groupRecipe;
    private readonly List<string> log = new();
    public override void AddRecipes() {
        recipe = Recipe.Create(ItemID.GrayBrick).AddIngredient(ItemID.StoneBlock,3).AddIngredient(ItemID.DirtBlock,2).Register();
        groupRecipe = Recipe.Create(ItemID.WoodPlatform).AddRecipeGroup("Wood",2).Register();
    }
    private void Check(string name, bool result) { if(!result) throw new Exception(name); log.Add("PASS "+name); }
    private static void Wire(Action<BinaryWriter> write, Action<BinaryReader> read) {
        using var s=new MemoryStream(); using(var w=new BinaryWriter(s,System.Text.Encoding.UTF8,true))write(w);
        s.Position=0; using var r=new BinaryReader(s); read(r);
    }
    public override void PostSetupRecipes() {
        try { Run(); log.Add($"RESULT: {log.Count} passed, 0 failed"); }
        catch(Exception ex) { log.Add("FAIL "+ex); }
        File.WriteAllLines(Path.Combine(Program.SavePath,"verification.txt"),log);
        foreach(var line in log) Console.WriteLine(line);
        Environment.Exit(log.Any(l=>l.StartsWith("FAIL"))?1:0);
    }
    private void Run() {
        Main.netMode=NetmodeID.MultiplayerClient; Main.myPlayer=0; Main.gameMenu=false; Main.playerInventory=true; Main.showItemText=false;
        Main.maxTilesX=Main.maxTilesY=200;
        Main.tile=(Tilemap)Activator.CreateInstance(typeof(Tilemap),BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{(ushort)200,(ushort)200},null);
        Main.ActiveWorldFileData=new Terraria.IO.WorldFileData("test.wld",false){UniqueId=Guid.NewGuid()};
        var player=new Player{whoAmI=0,active=true,position=new Vector2(1600,1600)}; Main.player[0]=player; player.chest=-1;
        var coordinator=player.GetModPlayer<ConfirmedCraftingPlayer>(); var ledger=ModContent.GetInstance<CraftingTransfers>();
        var mod=ModLoader.GetMod("NearbyChestCrafting"); NearbyChestCraftingConfig.Instance.Enabled=true; NearbyChestCraftingConfig.Instance.RangeInTiles=36;
        void Reset() {
            Main.netMode=NetmodeID.MultiplayerClient; Main.mouseItem=new Item(); Main.playerInventory=true; player.dead=false;
            for(int i=0;i<58;i++)player.inventory[i]=new Item();
            coordinator.Cancel(); coordinator.Pending=null; coordinator.Returns.Clear(); coordinator.OnEnterWorld();
            Main.chest[0]=new Chest{x=100,y=100,item=Enumerable.Range(0,40).Select(_=>new Item()).ToArray()};
        }
        void Snapshot(params (int Type,int Amount)[] items) {
            Wire(w=>{w.Write((byte)1);w.Write(1UL);w.Write(items.Length);},r=>mod.HandlePacket(r,0));
            Wire(w=>{w.Write((byte)2);w.Write(items.Length);for(int i=0;i<items.Length;i++){w.Write(0);w.Write(100);w.Write(100);w.Write(i);w.Write(items[i].Type);w.Write(items[i].Amount);w.Write(0);}},r=>mod.HandlePacket(r,0));
            Wire(w=>w.Write((byte)3),r=>mod.HandlePacket(r,0));
        }
        MaterialReceipt Receipt() { Main.netMode=NetmodeID.Server; var r=ledger.Process(player,coordinator.RecoveryKey,coordinator.Pending);Main.netMode=NetmodeID.MultiplayerClient;return r; }
        void Deliver(MaterialReceipt r, bool omitLast=false) {
            Wire(w=>{w.Write((byte)9);w.Write(r.Id);w.Write(r.World);w.Write(r.Accepted);w.Write(r.Items.Count);},reader=>mod.HandlePacket(reader,0));
            foreach(var item in r.Items.Take(r.Items.Count-(omitLast?1:0))) Wire(w=>{w.Write((byte)10);w.Write(r.Id);ItemIO.Send(item,w,true,true);},reader=>mod.HandlePacket(reader,0));
            Wire(w=>{w.Write((byte)11);w.Write(r.Id);},reader=>mod.HandlePacket(reader,0));
        }
        Reset(); Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2)); Main.CraftItem(recipe);
        Check("Standalone craft waits for the server",coordinator.Pending!=null&&Main.mouseItem.IsAir);
        Deliver(Receipt()); coordinator.Advance();
        Check("Stale snapshot rejection yields no crafted item",!coordinator.Busy&&Main.mouseItem.IsAir);
        Reset(); Main.chest[0].item[0]=new Item(ItemID.StoneBlock,3); Main.chest[0].item[1]=new Item(ItemID.DirtBlock,2);
        Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2)); Main.CraftItem(recipe); var request=coordinator.Pending;var receipt=Receipt();
        Deliver(receipt,true); coordinator.Advance();
        Check("Incomplete chunked receipt never completes a craft",Main.mouseItem.IsAir&&coordinator.Pending==request);
        Deliver(receipt); coordinator.Advance(); Deliver(receipt);
        Check("Complete receipt produces one output even after duplicate delivery",Main.mouseItem.type==ItemID.GrayBrick&&Main.mouseItem.stack==1&&Main.chest[0].item.All(i=>i.IsAir));
        Reset(); Main.chest[0].item[0]=new Item(ItemID.StoneBlock,3); Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2)); Main.CraftItem(recipe);
        receipt=Receipt(); Deliver(receipt);
        Check("Batch rejection preserves the available ingredient",!receipt.Accepted&&Main.chest[0].item[0].stack==3&&Main.mouseItem.IsAir);
        Reset(); Main.chest[0].item[0]=new Item(ItemID.BorealWood,5); Snapshot((ItemID.BorealWood,5));Main.CraftItem(groupRecipe);Deliver(Receipt());coordinator.Advance();
        Check("Recipe groups use confirmed alternate wood materials",Main.mouseItem.type==ItemID.WoodPlatform&&Main.chest[0].item[0].stack==3);
        Reset(); player.inventory[0]=new Item(ItemID.StoneBlock,2);Main.chest[0].item[0]=new Item(ItemID.StoneBlock,4);Main.chest[0].item[1]=new Item(ItemID.DirtBlock,5);
        Snapshot((ItemID.StoneBlock,4),(ItemID.DirtBlock,5));Main.CraftItem(recipe);
        Check("Inventory ingredients reduce remote withdrawal quantities",coordinator.Pending.Takes.Sum(t=>t.Amount)==3);
        Deliver(Receipt());coordinator.Advance();
        Check("Mixed inventory and chest ingredients are consumed exactly once",Main.mouseItem.type==ItemID.GrayBrick&&player.inventory[0].IsAir&&Main.chest[0].item[0].stack==3&&Main.chest[0].item[1].stack==3);
        Reset(); Main.chest[0].item[0]=new Item(ItemID.StoneBlock,3);Main.chest[0].item[1]=new Item(ItemID.DirtBlock,2);Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2));Main.CraftItem(recipe);request=coordinator.Pending;receipt=Receipt();
        var other=new Player{active=true,position=player.position,chest=-1};
        Main.netMode=NetmodeID.Server;var competitor=ledger.Process(other,StorageKey(),new MaterialRequest{World=request.World,Takes=request.Takes.ToList()});Main.netMode=NetmodeID.MultiplayerClient;
        Check("Concurrent second withdrawal cannot reuse spent chest materials",receipt.Accepted&&!competitor.Accepted);
        Main.playerInventory=false;coordinator.PostUpdate();Deliver(receipt);
        Check("Closing inventory returns a late receipt instead of crafting",Main.mouseItem.IsAir&&player.inventory.Where(i=>i.type==ItemID.StoneBlock||i.type==ItemID.DirtBlock).Sum(i=>i.stack)==5);
        Reset();Main.chest[0].item[0]=new Item(ItemID.StoneBlock,3);Main.chest[0].item[1]=new Item(ItemID.DirtBlock,2);Snapshot((ItemID.StoneBlock,3),(ItemID.DirtBlock,2));Main.CraftItem(recipe);request=coordinator.Pending;
        NearbyChestCraftingConfig.Instance.Enabled=false;receipt=Receipt();Deliver(receipt);NearbyChestCraftingConfig.Instance.Enabled=true;
        Check("Disabled server configuration rejects without consuming",!receipt.Accepted&&Main.chest[0].item[0].stack==3);
        var duplicate=new MaterialRequest{World=CraftingTransfers.World,Takes=new(){new(0,100,100,0,ItemID.StoneBlock,0,2),new(0,100,100,0,ItemID.StoneBlock,0,2)}};
        Check("Repeated slots are rejected atomically",!ledger.Process(player,StorageKey(),duplicate).Accepted&&Main.chest[0].item[0].stack==3);
        Main.netMode=NetmodeID.SinglePlayer;
    }
    private static string StorageKey()=>Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
}
