using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using SmartSortStorage.Common;
using SmartSortStorage.UI;

namespace SmartSortStorage.Content;

public sealed class SortingChestItem : ModItem
{
    private bool selectingCategory;
    public override string Texture => "SmartSortStorage/Content/SortingChestItem";
    public override void SetDefaults()
    {
        Item.DefaultToPlaceableTile(ModContent.TileType<SortingChestTile>());
        Item.value = Item.buyPrice(silver: 2);
        Item.rare = ItemRarityID.Blue;
    }
    public override bool CanRightClick() => true;
    // Inventory right-click selects a category; placing still consumes one chest.
    public override bool ConsumeItem(Player player)
    {
        if (!selectingCategory) return true;
        selectingCategory = false;
        return false;
    }
    public override void RightClick(Player player)
    {
        selectingCategory = true;
        StorageUI.OpenSelector();
    }
    public override void ModifyTooltips(List<TooltipLine> tooltips)
    {
        if (!Main.dedServ) tooltips.Add(new TooltipLine(Mod, "Category", Categories.Text("Selected", Categories.Name(Main.LocalPlayer.GetModPlayer<StoragePlayer>().SelectedCategory))));
    }
    public override void AddRecipes() => CreateRecipe().AddRecipeGroup(RecipeGroupID.Wood, 20).AddRecipeGroup(RecipeGroupID.IronBar, 2).AddTile(TileID.WorkBenches).Register();
}

public sealed class TransferChestItem : ModItem
{
    public override string Texture => "SmartSortStorage/Content/TransferChestItem";
    public override void SetDefaults()
    {
        Item.width = 28;
        Item.height = 24;
        Item.maxStack = 1;
        Item.rare = ItemRarityID.Green;
        Item.value = Item.buyPrice(silver: 10);
        Item.useStyle = ItemUseStyleID.HoldUp;
        Item.useTime = Item.useAnimation = 20;
    }
    public override bool CanRightClick() => true;
    public override bool ConsumeItem(Player player) => false;
    public override void RightClick(Player player) => StorageUI.OpenTransfer();
    public override bool? UseItem(Player player)
    {
        if (player.whoAmI == Main.myPlayer) StorageUI.OpenTransfer();
        return true;
    }
    public override void AddRecipes() => CreateRecipe().AddIngredient<SortingChestItem>().AddIngredient(ItemID.FallenStar, 3).AddRecipeGroup(RecipeGroupID.IronBar, 5).AddTile(TileID.WorkBenches).Register();
}
