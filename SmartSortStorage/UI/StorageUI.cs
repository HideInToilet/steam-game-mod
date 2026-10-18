using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using Terraria.DataStructures;
using Terraria.Audio;
using SmartSortStorage.Common;
using SmartSortStorage.Content;

namespace SmartSortStorage.UI;

public sealed class StorageUI : ModSystem
{
    private enum Mode { Closed, Select, Chest, Transfer }
    private static Mode mode;
    private static bool selectingPlacedChest;
    public static bool Visible => mode != Mode.Closed;
    public static bool IsTransfer => mode == Mode.Transfer;
    public static bool AcceptsDeposits => bulkAction == ChestAction.None && (mode == Mode.Transfer || (mode == Mode.Chest && viewReady));
    public static Point16 Position;
    private static string status = "";
    private static int statusTimer;
    public static string Status { get => status; set { status = value; statusTimer = 240; } }
    private static ChestAction bulkAction;
    private static int bulkSlot;
    private static int page, viewToken, revision, capacity = 120, refreshTimer;
    private static bool viewReady, hasView;
    private static StorageCategory category;
    private static Item[] items = EmptyItems(), incoming;
    private static int incomingToken, incomingRevision, incomingCapacity;
    private static StorageCategory incomingCategory;
    private static Item selected = new();
    private static long stock;
    private static int matchingChests;
    private static bool stockReady;
    private static readonly Color Accent = new(255, 240, 180);

    private static Item[] EmptyItems() => Enumerable.Range(0, 120).Select(_ => new Item()).ToArray();
    private static StoragePlayer State => Main.LocalPlayer.GetModPlayer<StoragePlayer>();

    public static void Close()
    {
        mode = Mode.Closed;
        bulkAction = ChestAction.None;
        viewToken++;
        incoming = null;
        viewReady = false;
        hasView = false;
        selected = new Item();
        items = EmptyItems();
    }
    private static void Open(Mode value)
    {
        mode = value;
        bulkAction = ChestAction.None;
        Main.playerInventory = true;
        if (Main.LocalPlayer.chest >= 0 && Main.netMode == NetmodeID.MultiplayerClient)
            NetMessage.SendData(MessageID.SyncPlayerChest, number: Main.myPlayer, number2: -1);
        Main.LocalPlayer.chest = -1;
        Main.LocalPlayer.SetTalkNPC(-1);
        Main.recBigList = false;
        Status = "";
        page = 0;
        refreshTimer = 0;
        Main.mouseLeftRelease = false;
    }
    public static void OpenSelector()
    {
        selectingPlacedChest = false;
        Open(Mode.Select);
    }
    public static void OpenChest(Point16 position)
    {
        Position = position;
        Open(Mode.Chest);
        viewReady = false;
        hasView = false;
        items = EmptyItems();
        StorageNetwork.View(Position, ++viewToken);
    }
    public static void OpenTransfer()
    {
        Open(Mode.Transfer);
        selected = new Item();
        stockReady = false;
    }
    public static void SelectItem(Item item)
    {
        if (item.IsAir || selected.type == item.type) return;
        selected = item.Clone();
        selected.stack = 1;
        stockReady = false;
        StorageNetwork.Stock(item.type);
    }
    public static void SetStock(int type, long count, int matches)
    {
        if (selected.type != type) return;
        stock = count; matchingChests = matches; stockReady = true;
    }
    public static void Refresh()
    {
        if (mode == Mode.Chest) { viewReady = false; StorageNetwork.View(Position, ++viewToken); }
        if (!selected.IsAir) StorageNetwork.Stock(selected.type);
    }
    public static void SetView(int token, StorageCategory value, int version, int limit, Item[] contents)
    {
        if (token != viewToken || mode != Mode.Chest) return;
        category = value; revision = version; capacity = limit; items = contents; viewReady = hasView = true;
    }
    public static void BeginView(int token, StorageCategory value, int version, int limit)
    {
        if (token != viewToken || mode != Mode.Chest) return;
        incomingToken = token; incomingCategory = value; incomingRevision = version; incomingCapacity = limit; incoming = EmptyItems();
    }
    public static void ViewSlot(int token, int slot, Item item)
    {
        if (incoming != null && token == incomingToken && (uint)slot < incoming.Length) incoming[slot] = item;
    }
    public static void EndView(int token)
    {
        if (incoming == null || token != incomingToken) return;
        SetView(token, incomingCategory, incomingRevision, incomingCapacity, incoming);
        incoming = null;
    }

    private static Rectangle Bounds()
    {
        // UpdateUI and InterfaceScaleType.UI drawing already use the engine's UI coordinates.
        int height = mode == Mode.Transfer ? 180 : 272;
        int x = Main.screenWidth >= 740 ? 73 : 8;
        int y = Math.Max(260, (Main.instance?.invBottom ?? 252) + 8);
        return new Rectangle(x, Math.Max(8, Math.Min(y, Main.screenHeight - height - 8)), 650, height);
    }
    private static Rectangle SlotBounds(Rectangle panel, int slot) => new(panel.X + slot % 10 * 46, panel.Y + 32 + slot / 10 * 46, 44, 44);
    private static Rectangle PageBounds(Rectangle panel, int pageIndex) => new(panel.X + pageIndex * 44, panel.Y + 222, 36, 24);
    private static Point Mouse => Main.MouseScreen.ToPoint();
    private static bool Click(Rectangle box) => box.Contains(Mouse) && Main.mouseLeft && Main.mouseLeftRelease;
    private static void UsedClick() => Main.mouseLeftRelease = false;

    public override void UpdateUI(GameTime gameTime)
    {
        if (!Visible || Main.gameMenu) return;
        if (!Main.playerInventory || Main.LocalPlayer.dead) { Close(); return; }
        if ((mode == Mode.Chest || (mode == Mode.Select && selectingPlacedChest)) && !StorageWorld.Near(Main.LocalPlayer, Position)) { Close(); return; }
        if (mode == Mode.Transfer && !Main.LocalPlayer.HasItem(ModContent.ItemType<TransferChestItem>())) { Close(); return; }
        if (Bounds().Contains(Mouse)) Main.LocalPlayer.mouseInterface = true;
        if (!Main.mouseItem.IsAir && mode != Mode.Select) SelectItem(Main.mouseItem);
        if (statusTimer > 0 && --statusTimer == 0) status = "";
        PumpAction();
        if (refreshTimer-- <= 0 && State.Pending == null && bulkAction == ChestAction.None) { refreshTimer = 120; Refresh(); }
    }

    public static void OperationFinished(TransferReceipt receipt)
    {
        if (receipt.Status is "Changed" or "OutOfRange" or "NotOwner" or "Unavailable" or "WrongWorld" or "Stale") bulkAction = ChestAction.None;
        Status = Categories.Text(receipt.Status, receipt.Moved);
    }

    private static void StartAction(ChestAction action)
    {
        if (!State.Ready || StorageCrafting.ExternalBusy || !viewReady || State.Pending != null || State.Returns.Count > 0 || !Main.mouseItem.IsAir) return;
        bulkAction = action;
        bulkSlot = action == ChestAction.DepositAll ? 10 : 0;
        Status = "";
    }

    private static void PumpAction()
    {
        if (bulkAction == ChestAction.None || mode != Mode.Chest || !viewReady || State.Pending != null) return;
        if (State.Returns.Count > 0 || !Main.mouseItem.IsAir) { bulkAction = ChestAction.None; return; }
        bool deposit = bulkAction is ChestAction.DepositAll or ChestAction.QuickStack;
        while (bulkSlot < (deposit ? 50 : items.Length)) {
            int slot = bulkSlot++;
            if (deposit) {
                if (!StorageActions.CanDeposit(Main.LocalPlayer.inventory[slot], slot, category, bulkAction, items, capacity)) continue;
                viewReady = false;
                State.BeginDeposit(ref Main.LocalPlayer.inventory[slot], false, true, bulkAction == ChestAction.QuickStack);
            }
            else {
                if (items[slot].IsAir) continue;
                bool restock = bulkAction == ChestAction.Restock;
                int amount = StorageActions.InventorySpace(Main.LocalPlayer, items[slot], restock);
                if (amount == 0) continue;
                viewReady = false;
                State.BeginWithdraw(slot, revision, amount, true, restock);
            }
            return;
        }
        bulkAction = ChestAction.None;
        Status = "";
    }
    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        int index = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
        if (index < 0) index = layers.Count;
        layers.Insert(index, new LegacyGameInterfaceLayer("SmartSortStorage: Storage", () => { if (Visible && !Main.gameMenu) Draw(); return true; }, InterfaceScaleType.UI));
    }

    private static void Rect(Rectangle bounds, Color color) => Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, bounds, color);
    private static void Text(string text, int x, int y, Color? color = null, float scale = .85f) => Utils.DrawBorderString(Main.spriteBatch, text, new Vector2(x, y), color ?? Color.White, scale);
    private static bool Button(Rectangle box, string label, bool enabled = true, bool active = false, string hint = null)
    {
        bool hover = box.Contains(Mouse);
        Color color = !enabled ? Color.Gray : active || hover ? new Color(255, 240, 20) : Color.White;
        Utils.DrawBorderString(Main.spriteBatch, label, new Vector2(box.X, box.Y + 2), color, .8f);
        if (hover && hint != null) Main.instance.MouseText(hint);
        if (!enabled || !Click(box)) return false;
        UsedClick();
        SoundEngine.PlaySound(SoundID.MenuTick);
        return true;
    }
    private static void DrawItem(Item item, int x, int y, float scale = .85f)
    {
        float oldScale = Main.inventoryScale;
        Main.inventoryScale = scale;
        ItemSlot.Draw(Main.spriteBatch, ref item, ItemSlot.Context.ChestItem, new Vector2(x, y));
        Main.inventoryScale = oldScale;
    }
    private static void HoverItem(Item item)
    {
        if (item.IsAir) return;
        Main.HoverItem = item.Clone();
        Main.hoverItemName = item.Name;
    }

    private static void Draw()
    {
        Rectangle box = Bounds();
        string title = mode == Mode.Select ? Categories.Text("ChooseCategory") : mode == Mode.Transfer ? Categories.Text("TransferChest") : hasView ? Categories.Text("ChestTitle", Categories.Name(category)) : Categories.Text("SortingChest");
        Text(title, box.X, box.Y, Color.White, .9f);
        if (Button(new Rectangle(box.Right - 28, box.Y, 28, 26), "×")) { Close(); return; }

        if (mode == Mode.Select) DrawSelector(box);
        else if (mode == Mode.Transfer) DrawTransfer(box);
        else DrawChest(box);

        string message = bulkAction != ChestAction.None ? Categories.Text("Working") : State.Pending != null ? Categories.Text(State.Pending.World == StorageWorld.WorldKey ? "Pending" : "PendingWorld") : Status;
        if (State.Returns.Count > 0) {
            if (Button(new Rectangle(box.X, box.Bottom - 24, 230, 24), Categories.Text("CollectReturn"))) State.CollectReturn();
        }
        else if (message.Length > 0) Text(message, box.X, box.Bottom - 22, Accent, .7f);
    }

    private static void DrawSelector(Rectangle box)
    {
        for (int i = 0; i < Categories.Count; i++) {
            StorageCategory value = (StorageCategory)i;
            Rectangle button = new(box.X + 10 + i % 4 * 162, box.Y + 44 + i / 4 * 44, 150, 32);
            if (Button(button, Categories.Name(value), true, value == (selectingPlacedChest ? category : State.SelectedCategory))) {
                State.SelectedCategory = value;
                if (selectingPlacedChest) {
                    StorageNetwork.Configure(Position, value);
                    OpenChest(Position);
                }
                else Close();
                break;
            }
            Rect(new Rectangle(button.X - 9, button.Y + 7, 4, 10), Categories.Color(value));
        }
    }

    private static void DrawTransfer(Rectangle box)
    {
        Rectangle deposit = new(box.X, box.Y + 40, 52, 52);
        DrawItem(selected, deposit.X, deposit.Y, 1f);
        if (deposit.Contains(Mouse)) {
            HoverItem(selected);
            if (selected.IsAir) Main.instance.MouseText(Categories.Text("TransferHint"));
            if (Click(deposit)) { State.BeginDeposit(ref Main.mouseItem, true); UsedClick(); }
        }
        if (selected.IsAir) Text(Categories.Text("SelectHint"), box.X + 72, box.Y + 48, Color.LightGray, .8f);
        else {
            Text(selected.Name, box.X + 72, box.Y + 36, Color.White, .85f);
            Text(stockReady ? Categories.Text("StockCount", stock) : Categories.Text("Loading"), box.X + 72, box.Y + 64, Accent, .85f);
            Text(Categories.Text("ItemCategory", Categories.Name(Categories.Classify(selected))), box.X + 72, box.Y + 94, Color.LightGray, .75f);
            Text(Categories.Text("MatchingChests", matchingChests), box.X + 72, box.Y + 118, Color.LightGray, .75f);
        }
    }

    private static void DrawChest(Rectangle box)
    {
        if (!hasView) {
            Text(Categories.Text("Loading"), box.X + 16, box.Y + 60);
            // An interrupted placement can leave an empty unbound chest; claiming it is explicit.
            if (StorageWorld.TryChest(Position, out var chest) && chest.Owner.Length == 0 && Button(new Rectangle(box.X + 16, box.Y + 100, 220, 36), Categories.Text("Claim"))) {
                StorageNetwork.Configure(Position, State.SelectedCategory); Refresh();
            }
            return;
        }
        int occupied = items.Count(i => !i.IsAir);
        int pages = capacity > 40 || items.Skip(40).Any(i => !i.IsAir) ? 3 : 1;
        page = Math.Min(page, pages - 1);
        if (pages > 1) for (int p = 0; p < pages; p++) if (Button(PageBounds(box, p), (p + 1).ToString(), true, page == p)) page = p;
        Text(Categories.Text("Capacity", occupied, capacity), box.X + 150, box.Y + 224, Color.LightGray, .7f);
        bool available = State.Ready && !StorageCrafting.ExternalBusy && viewReady && State.Pending == null && State.Returns.Count == 0 && bulkAction == ChestAction.None && Main.mouseItem.IsAir;
        string[] labels = { "LootAll", "DepositAll", "QuickStack", "Restock", "SortItems", "ChangeCategory" };
        for (int action = 0; action < labels.Length; action++) {
            bool enabled = available && (action != 5 || occupied == 0);
            if (!Button(new Rectangle(box.X + 480, box.Y + 32 + action * 29, 166, 26), Categories.Text(labels[action]), enabled, false, Categories.Text(labels[action] + "Hint"))) continue;
            if (action < 4) StartAction((ChestAction)(action + 1));
            else if (action == 4) { viewReady = false; State.BeginSort(revision); }
            else { selectingPlacedChest = true; mode = Mode.Select; return; }
        }
        if (bulkAction != ChestAction.None && Button(new Rectangle(box.X + 480, box.Y + 208, 166, 26), Categories.Text("Cancel"))) bulkAction = ChestAction.None;

        for (int i = 0; i < 40; i++) {
            int slot = page * 40 + i;
            Rectangle bounds = SlotBounds(box, i);
            DrawItem(items[slot], bounds.X, bounds.Y);
            if (slot >= capacity) Rect(new Rectangle(bounds.X, bounds.Y + 41, 40, 3), Color.Orange);
            if (!bounds.Contains(Mouse)) continue;
            HoverItem(items[slot]);
            if (!Click(bounds) || !viewReady || bulkAction != ChestAction.None || State.Pending != null) continue;
            UsedClick();
            if (!Main.mouseItem.IsAir) State.BeginDeposit(ref Main.mouseItem, false);
            else if (!items[slot].IsAir) State.BeginWithdraw(slot, revision, toInventory: Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift));
        }
    }
}
