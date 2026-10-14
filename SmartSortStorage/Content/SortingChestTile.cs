using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ObjectData;
using SmartSortStorage.Common;
using SmartSortStorage.UI;

namespace SmartSortStorage.Content;

public sealed class SortingChestTile : ModTile
{
    public override string Texture => "Terraria/Images/Tiles_" + TileID.Containers;
    public override void SetStaticDefaults()
    {
        Main.tileFrameImportant[Type] = true;
        Main.tileNoAttach[Type] = true;
        Main.tileLavaDeath[Type] = false;
        TileID.Sets.DisableSmartCursor[Type] = true;
        TileID.Sets.PreventsTileRemovalIfOnTopOfIt[Type] = true;
        TileID.Sets.PreventsTileHammeringIfOnTopOfIt[Type] = true;
        TileID.Sets.AvoidedByMeteorLanding[Type] = true;
        TileObjectData.newTile.CopyFrom(TileObjectData.Style2x2);
        TileObjectData.newTile.CoordinateHeights = new[] { 16, 18 };
        TileObjectData.newTile.LavaDeath = false;
        TileObjectData.newTile.HookPostPlaceMyPlayer = new PlacementHook(ModContent.GetInstance<SortingChestEntity>().Hook_AfterPlacement, -1, 0, true);
        TileObjectData.addTile(Type);
        AddMapEntry(new Color(100, 204, 188), CreateMapEntryName(), (_, i, j) => TileEntity.TryGet(i, j, out SortingChestEntity c) ? Categories.Name(c.Category) : Categories.Text("SortingChest"));
        RegisterItemDrop(ModContent.ItemType<SortingChestItem>());
        DustType = DustID.WoodFurniture;
    }

    public override bool RightClick(int i, int j)
    {
        Point16 position = TileObjectData.TopLeft(i, j);
        StorageUI.OpenChest(position);
        return true;
    }

    public override void MouseOver(int i, int j)
    {
        Main.LocalPlayer.noThrow = 2;
        Main.LocalPlayer.cursorItemIconEnabled = true;
        Main.LocalPlayer.cursorItemIconID = -1;
        Main.LocalPlayer.cursorItemIconText = TileEntity.TryGet(i, j, out SortingChestEntity chest) ? Categories.Name(chest.Category) : Categories.Text("SortingChest");
    }

    public override bool CanKillTile(int i, int j, ref bool blockDamaged) => !TileEntity.TryGet(i, j, out SortingChestEntity chest) || !chest.HasContents;
    public override bool CanExplode(int i, int j) => false;
    public override void KillMultiTile(int i, int j, int frameX, int frameY) => ModContent.GetInstance<SortingChestEntity>().Kill(i, j);

    public override void PostDraw(int i, int j, SpriteBatch spriteBatch)
    {
        if (!TileObjectData.IsTopLeft(i, j) || !TileEntity.TryGet(i, j, out SortingChestEntity chest)) return;
        Vector2 offset = Main.drawToScreen ? Vector2.Zero : new Vector2(Main.offScreenRange);
        Vector2 point = new Vector2(i * 16 + 10, j * 16 + 6) - Main.screenPosition + offset;
        spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle((int)point.X, (int)point.Y, 12, 4), Categories.Color(chest.Category));
    }
}
