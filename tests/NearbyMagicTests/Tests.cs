using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using Terraria.DataStructures;
using Microsoft.Xna.Framework;
using MagicStorage.Components;
using NearbyChestCrafting.Common;
using NearbyChestCrafting.Common.Players;

namespace NearbyMagicTests;
public class NearbyMagicTests : Mod { }
public class Tests : ModSystem
{
    private bool ran;
    private int passed;
    private readonly string key = new string('a', 64);
    private void Check(bool ok, string name) { if (!ok) throw new Exception(name); passed++; Console.WriteLine("PASS " + name); }
    public override void OnWorldLoad() {
        if (ran) return; ran = true;
        try { Run(); Console.WriteLine($"INTEGRATION PASS {passed}"); Environment.Exit(0); }
        catch (Exception ex) { Console.WriteLine("INTEGRATION FAIL " + ex); Environment.Exit(1); }
    }
    private T Entity<T>(int x, int y, int tileType) where T : ModTileEntity, new() {
        for (int dx=0; dx<2; dx++) for (int dy=0; dy<2; dy++) {
            var tile = Main.tile[x+dx,y+dy]; tile.ClearEverything(); tile.HasTile = true;
            tile.TileType = (ushort)tileType; tile.TileFrameX = (short)(dx*18); tile.TileFrameY = (short)(dy*18);
        }
        int id = TileEntity.ByID.Count == 0 ? 0 : TileEntity.ByID.Keys.Max()+1;
        var entity = new T { ID=id, Position=new Point16(x,y) };
        TileEntity.ByID[id]=entity; TileEntity.ByPosition[entity.Position]=entity; return entity;
    }
    private MaterialTake Take(TEStorageHeart heart, int type, int amount) {
        var items = heart.GetStoredItems().ToArray(); int slot = Array.FindIndex(items, i=>i.type==type);
        return new(-heart.ID-2, heart.Position.X, heart.Position.Y, slot, type, items[slot].prefix, amount);
    }
    private MaterialRequest Request(params MaterialTake[] takes) => new() { World=CraftingTransfers.World, Takes=takes.ToList() };
    private int Count(TEStorageHeart heart, int type) => heart.GetStoredItems().Where(i=>i.type==type).Sum(i=>i.stack);
    private Item Stack(int type,int count) { var item=new Item(type); item.stack=count; return item; }
    private void Run() {
        Terraria.Localization.LanguageManager.Instance.SetLanguage(Terraria.Localization.GameCulture.FromName("zh-Hans"));
        Check(NearbyChestCrafting.Common.Configs.NearbyChestCraftingConfig.Instance.DisplayName.Value=="附近箱子制作","Chinese native configuration title");
        Check(Terraria.Localization.Language.GetTextValue("Mods.NearbyChestCrafting.Configs.NearbyChestCraftingConfig.Enabled.Label")=="启用附近制作","Chinese native toggle label");
        Main.gameMenu=false; Main.myPlayer=0;
        var player=Main.player[0]=new Player { whoAmI=0, active=true, dead=false, position=new Vector2(1600,1600) };
        var heart=Entity<TEStorageHeart>(100,100,ModContent.TileType<MagicStorage.Components.StorageHeart>());
        var unit=Entity<TEStorageUnit>(102,100,ModContent.TileType<MagicStorage.Components.StorageUnit>());
        heart.ComponentManager.Link(unit);
        heart.TryDeposit(Stack(ItemID.Wood,40),player); heart.TryDeposit(Stack(ItemID.StoneBlock,30),player);
        Check(Count(heart,ItemID.Wood)==40 && Count(heart,ItemID.StoneBlock)==30,"native storage fixture");
        var bridge=ModLoader.GetMod("NearbyChestCrafting").Code.GetType("NearbyChestCrafting.Common.MagicStorageBridge");
        Check((bool)bridge.GetProperty("Available").GetValue(null),"installed Magic Storage API loads");
        int PreviewCount() => ((IEnumerable)bridge.GetMethod("FindMaterials").Invoke(null,new object[]{player,36})).Cast<object>().Count();
        Check(PreviewCount()==2,"nearby heart supplies preview materials");
        player.position=new Vector2(16000,16000); Check(PreviewCount()==0,"out of range excludes storage");
        var transfers=ModContent.GetInstance<CraftingTransfers>();
        Check(!transfers.Process(player,key,Request(Take(heart,ItemID.Wood,2))).Accepted && Count(heart,ItemID.Wood)==40,"out of range withdrawal rejected");
        player.position=new Vector2(1600,1600);
        var security=typeof(TEStorageComponent).GetField("assignedNetwork",BindingFlags.Instance|BindingFlags.NonPublic);
        security.SetValue(heart,123456);
        Check(PreviewCount()==0,"unauthorized storage hidden");
        Check(!transfers.Process(player,key,Request(Take(heart,ItemID.Wood,2))).Accepted && Count(heart,ItemID.Wood)==40,"unauthorized withdrawal rejected");
        security.SetValue(heart,-1);
        var request=Request(Take(heart,ItemID.Wood,40),Take(heart,ItemID.StoneBlock,10));
        var receipt=transfers.Process(player,key,request);
        Check(receipt.Accepted && receipt.Items.Sum(i=>i.stack)==50 && Count(heart,ItemID.Wood)==0 && Count(heart,ItemID.StoneBlock)==20,"batch survives storage slot reordering");
        Check(ReferenceEquals(receipt,transfers.Process(player,key,request)) && Count(heart,ItemID.StoneBlock)==20,"retried request deducts only once");
        var tags=new TagCompound(); transfers.SaveWorldData(tags); transfers.ClearWorld(); transfers.LoadWorldData(tags);
        Check(transfers.Process(player,key,request).Accepted && Count(heart,ItemID.StoneBlock)==20,"saved receipt remains idempotent");
        var stale=Take(heart,ItemID.StoneBlock,25);
        Check(!transfers.Process(player,key,Request(stale)).Accepted && Count(heart,ItemID.StoneBlock)==20,"stale insufficient stack rejected");
        var duplicate=Take(heart,ItemID.StoneBlock,5);
        Check(!transfers.Process(player,key,Request(duplicate,duplicate)).Accepted && Count(heart,ItemID.StoneBlock)==20,"duplicate sources rejected");
        var chest=new Chest { x=104,y=100 }; Main.chest[0]=chest; chest.item[0]=Stack(ItemID.Wood,10);
        var mixed=Request(Take(heart,ItemID.StoneBlock,4),new MaterialTake(0,104,100,0,ItemID.Wood,0,3));
        Check(transfers.Process(player,key,mixed).Accepted && Count(heart,ItemID.StoneBlock)==16 && chest.item[0].stack==7,"ordinary chest and magic storage combined");
        var rejected=Request(Take(heart,ItemID.StoneBlock,4),new MaterialTake(0,104,100,0,ItemID.Wood,0,99));
        Check(!transfers.Process(player,key,rejected).Accepted && Count(heart,ItemID.StoneBlock)==16,"invalid mixed batch consumes nothing");
        Main.netMode=NetmodeID.SinglePlayer;
        Check(transfers.Process(player,key,Request(Take(heart,ItemID.StoneBlock,1))).Accepted && Count(heart,ItemID.StoneBlock)==15,"single player native withdrawal");
        Main.chest[0]=null;
        foreach (var item in player.inventory) item.TurnToAir();
        heart.TryDeposit(Stack(ItemID.Wood,40),player);
        Main.mouseItem=new Item(); Main.playerInventory=true; Main.showItemText=false;
        var preview = player.GetModPlayer<NearbyChestCraftingPlayer>().AddMaterialsForCrafting(out _)
            .Single(item => item.type == ItemID.Wood);
        preview.stack--;
        Check(Count(heart, ItemID.Wood) == 40, "Changing a crafting preview leaves the stored item untouched");
        for (int i=0; i<Main.popupText.Length; i++) Main.popupText[i]=new PopupText();
        var workbench=Main.recipe.First(r=>r.createItem.type==ItemID.WorkBench && r.requiredItem.Any(i=>i.type==ItemID.Wood));
        Recipe.FindRecipes();
        Check(Main.availableRecipe.Take(Main.numAvailableRecipes).Contains(workbench.RecipeIndex),"vanilla recipe list sees Magic Storage wood");
        var state=player.GetModPlayer<ConfirmedCraftingPlayer>();
        state.Begin(workbench); state.Advance();
        Check(Main.mouseItem.type==ItemID.WorkBench && Main.mouseItem.stack==1 && Count(heart,ItemID.Wood)==30,"vanilla crafting produces workbench and deducts 10 wood");
        Main.netMode=NetmodeID.MultiplayerClient;
        Check(PreviewCount()==0,"client cannot read server-only storage directly");
        var mod=ModLoader.GetMod("NearbyChestCrafting");
        void Packet(Action<BinaryWriter> write) {
            using var stream=new MemoryStream(); using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true)) write(writer);
            stream.Position=0; using var reader=new BinaryReader(stream); mod.HandlePacket(reader,0);
        }
        Main.mouseItem=new Item();
        var source=Take(heart,ItemID.Wood,30);
        Packet(w=>{w.Write((byte)1);w.Write(1UL);w.Write(1);});
        Packet(w=>{w.Write((byte)2);w.Write(1);w.Write(source.Chest);w.Write(source.X);w.Write(source.Y);w.Write(source.Slot);w.Write(source.Type);w.Write(30);w.Write(source.Prefix);});
        Packet(w=>w.Write((byte)3));
        Main.CraftItem(workbench);
        Check(state.Pending!=null && Main.mouseItem.IsAir,"multiplayer magic craft waits for server confirmation");
        Main.netMode=NetmodeID.Server;
        var remoteReceipt=transfers.Process(player,state.RecoveryKey,state.Pending);
        Main.netMode=NetmodeID.MultiplayerClient;
        void Deliver() {
            Packet(w=>{w.Write((byte)9);w.Write(remoteReceipt.Id);w.Write(remoteReceipt.World);w.Write(remoteReceipt.Accepted);w.Write(remoteReceipt.Items.Count);});
            foreach(var item in remoteReceipt.Items) Packet(w=>{w.Write((byte)10);w.Write(remoteReceipt.Id);ItemIO.Send(item,w,true,true);});
            Packet(w=>{w.Write((byte)11);w.Write(remoteReceipt.Id);});
        }
        Deliver(); state.Advance(); Deliver();
        Check(Main.mouseItem.type==ItemID.WorkBench && Main.mouseItem.stack==1 && Count(heart,ItemID.Wood)==20,"multiplayer packet roundtrip crafts once with duplicate delivery");
        Main.netMode=NetmodeID.Server;
    }
}
