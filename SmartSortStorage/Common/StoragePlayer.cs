using System;
using System.Collections.Generic;
using System.Linq;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using SmartSortStorage.Content;
using SmartSortStorage.UI;

namespace SmartSortStorage.Common;

public sealed class StoragePlayer : ModPlayer
{
    public string OwnerId = Guid.NewGuid().ToString("N");
    public string NetworkOwner = "";
    public string OwnerSecret = StorageIdentity.NewSecret();
    public bool Authenticated;
    public int ExternalCraftStatus;
    public bool Ready => Main.netMode != NetmodeID.MultiplayerClient || Authenticated;
    public StorageCategory SelectedCategory = StorageCategory.Materials;
    public long NextSequence = 1;
    public TransferRequest Pending;
    public readonly List<Item> Returns = new();
    public readonly List<Item> CraftingItems = new();
    private int retryTimer;

    public override void SaveData(TagCompound tag)
    {
        tag["owner"] = OwnerId;
        tag["ownerSecret"] = OwnerSecret;
        tag["category"] = (int)SelectedCategory;
        tag["next"] = NextSequence;
        if (Pending != null) tag["pending"] = Pending.Save();
        tag["returns"] = Returns.Select(ItemIO.Save).ToList();
        tag["craftingItems"] = CraftingItems.Select(ItemIO.Save).ToList();
    }
    public override void LoadData(TagCompound tag)
    {
        if (Guid.TryParse(tag.GetString("owner"), out var owner)) OwnerId = owner.ToString("N");
        if (tag.GetString("ownerSecret").Length == 64) OwnerSecret = tag.GetString("ownerSecret");
        SelectedCategory = (StorageCategory)tag.GetInt("category");
        if (!Categories.Valid(SelectedCategory)) SelectedCategory = StorageCategory.Materials;
        NextSequence = Math.Max(1, tag.GetLong("next"));
        Pending = tag.ContainsKey("pending") ? TransferRequest.Load(tag.GetCompound("pending")) : null;
        Returns.Clear();
        Returns.AddRange(tag.GetList<TagCompound>("returns").Select(ItemIO.Load));
        CraftingItems.Clear();
        CraftingItems.AddRange(tag.GetList<TagCompound>("craftingItems").Select(ItemIO.Load));
    }

    public override void OnEnterWorld()
    {
        retryTimer = 0;
        Authenticated = false; ExternalCraftStatus = 0;
        if (Main.netMode == NetmodeID.SinglePlayer) ModContent.GetInstance<StorageIdentity>().Authenticate(Player, OwnerId, OwnerSecret, true);
        StorageUI.Close();
        if (Player.whoAmI == Main.myPlayer) StorageNetwork.Hello();
    }

    public override void PlayerDisconnect() { NetworkOwner = ""; ModContent.GetInstance<StorageIdentity>().Claims.Remove(Player.whoAmI); }

    public override void PostUpdate()
    {
        if (Player.whoAmI != Main.myPlayer || Main.gameMenu) return;
        if (Pending != null && Ready && Pending.World == StorageWorld.WorldKey && retryTimer-- <= 0) {
            retryTimer = 180;
            StorageNetwork.SendTransfer(Pending);
        }
        if (StorageUI.Visible && Player.dead) StorageUI.Close();
    }

    public bool BeginDeposit(ref Item source, bool remote, bool toInventory = false, bool existingOnly = false)
    {
        if (!Ready) { StorageNetwork.Hello(); return false; }
        if (Pending != null || source.IsAir || Returns.Count > 0 || Player.GetModPlayer<StorageCraftingPlayer>().IsBusy || StorageCrafting.ExternalBusy) return false;
        var request = new TransferRequest {
            Sequence = NextSequence++, World = StorageWorld.WorldKey,
            Kind = remote ? TransferKind.RemoteDeposit : TransferKind.ChestDeposit,
            Position = StorageUI.Position, Item = source.Clone(), ToInventory = toInventory, ExistingOnly = existingOnly
        };
        StorageUI.SelectItem(source);
        source = new Item();
        Pending = request;
        retryTimer = 180;
        StorageNetwork.SendTransfer(request);
        Recipe.FindRecipes();
        return true;
    }

    public void BeginWithdraw(int slot, int revision, int amount = 0, bool toInventory = false, bool existingOnly = false)
    {
        if (!Ready || Pending != null || Returns.Count > 0 || Player.GetModPlayer<StorageCraftingPlayer>().IsBusy || StorageCrafting.ExternalBusy) return;
        Pending = new TransferRequest { Sequence = NextSequence++, World = StorageWorld.WorldKey, Kind = TransferKind.Withdraw, Position = StorageUI.Position, Slot = slot, Revision = revision, Amount = amount, ToInventory = toInventory, ExistingOnly = existingOnly };
        retryTimer = 180;
        StorageNetwork.SendTransfer(Pending);
    }

    public void BeginSort(int revision)
    {
        if (!Ready || Pending != null || Returns.Count > 0 || Player.GetModPlayer<StorageCraftingPlayer>().IsBusy || StorageCrafting.ExternalBusy) return;
        Pending = new TransferRequest { Sequence = NextSequence++, World = StorageWorld.WorldKey, Kind = TransferKind.Sort, Position = StorageUI.Position, Revision = revision };
        retryTimer = 180;
        StorageNetwork.SendTransfer(Pending);
    }

    public void Complete(TransferReceipt receipt)
    {
        if (Pending == null || receipt.Sequence != Pending.Sequence || receipt.Operation != Pending.Operation || Pending.World != StorageWorld.WorldKey) return;
        if (receipt.Status == "LegacyPending") { StorageUI.Status = Categories.Text("LegacyPending"); return; }
        if (Pending.Kind == TransferKind.CraftingWithdraw) {
            var request = Pending;
            if (!receipt.Returned.IsAir) CraftingItems.Add(receipt.Returned.Clone());
            Pending = null;
            if (ExternalCraftStatus == 1 && StorageCrafting.ExternalBusy) {
                ExternalCraftStatus = receipt.Status == "Withdrawn" && receipt.Moved == request.Amount ? 2 : 3;
                Player.GetModPlayer<StorageCraftingPlayer>().StorageChanged();
                return;
            }
            Player.GetModPlayer<StorageCraftingPlayer>().Transferred(request, receipt);
            return;
        }
        bool toInventory = Pending.ToInventory;
        if (!receipt.Returned.IsAir) {
            Item returned = receipt.Returned.Clone();
            if (toInventory) returned = StorageActions.IntoInventory(Player, returned, Pending.Kind == TransferKind.Withdraw && Pending.ExistingOnly);
            if (!returned.IsAir) Returns.Add(returned);
        }
        Pending = null;
        Player.GetModPlayer<StorageCraftingPlayer>().StorageChanged();
        StorageUI.OperationFinished(receipt);
        if (!toInventory) CollectReturn();
        Recipe.FindRecipes();
        StorageUI.Refresh();
    }

    public void CollectReturn()
    {
        if (Returns.Count == 0) return;
        if (Main.mouseItem.IsAir) {
            Main.mouseItem = Returns[0];
            Returns.RemoveAt(0);
        }
        else {
            Item remaining = Player.GetItem(Player.whoAmI, Returns[0], GetItemSettings.InventoryEntityToPlayerInventorySettings);
            if (remaining.IsAir) Returns.RemoveAt(0); else Returns[0] = remaining;
        }
        Recipe.FindRecipes();
    }

    public override bool ShiftClickSlot(Item[] inventory, int context, int slot)
    {
        if (!StorageUI.AcceptsDeposits || inventory != Player.inventory || slot < 0 || slot >= 50) return false;
        if (inventory[slot].favorited || inventory[slot].type == ModContent.ItemType<TransferChestItem>()) return true;
        BeginDeposit(ref inventory[slot], StorageUI.IsTransfer, true);
        return true;
    }
}
