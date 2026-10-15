using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;
using Terraria.DataStructures;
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
    public static bool AcceptsDeposits => mode == Mode.Transfer || (mode == Mode.Chest && viewReady);
    public static Point16 Position;
    public static string Status = "";
    private static int page, viewToken, revision, capacity = 120, refreshTimer;
    private static bool viewReady;
    private static StorageCategory category;
    private static Item[] items = EmptyItems(), incoming;
    private static int incomingToken, incomingRevision, incomingCapacity;
    private static StorageCategory incomingCategory;
    private static Item selected = new();
    private static long stock;
    private static int matchingChests;
    private static bool stockReady;
    private static readonly Color Background = new(21, 31, 47, 245);
    private static readonly Color Accent = new(103, 222, 194);

    private static Item[] EmptyItems() => Enumerable.Range(0, 120).Select(_ => new Item()).ToArray();
    private static StoragePlayer State => Main.LocalPlayer.GetModPlayer<StoragePlayer>();

    public static void Close()
    {
        mode = Mode.Closed;
        viewToken++;
        incoming = null;
        viewReady = false;
        selected = new Item();
        items = EmptyItems();
    }
    private static void Open(Mode value)
    {
        mode = value;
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
        if (mode == Mode.Chest) StorageNetwork.View(Position, ++viewToken);
        if (!selected.IsAir) StorageNetwork.Stock(selected.type);
    }
    public static void SetView(int token, StorageCategory value, int version, int limit, Item[] contents)
    {
        if (token != viewToken || mode != Mode.Chest) return;
        category = value; revision = version; capacity = limit; items = contents; viewReady = true;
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
        int width = Main.screenWidth;
        int height = Main.screenHeight;
        int x = width >= 1280 ? 590 : Math.Max(8, (width - 680) / 2);
        int y = width >= 1280 ? 90 : Math.Max(8, Math.Min(282, height - 390));
        return new Rectangle(x, y, 680, 380);
    }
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
        if (refreshTimer-- <= 0) { refreshTimer = 60; Refresh(); }
    }
    public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
    {
        int index = layers.FindIndex(layer => layer.Name == "Vanilla: Mouse Text");
        if (index < 0) index = layers.Count;
        layers.Insert(index, new LegacyGameInterfaceLayer("SmartSortStorage: Storage", () => { if (Visible && !Main.gameMenu) Draw(); return true; }, InterfaceScaleType.UI));
    }

    private static void Rect(Rectangle bounds, Color color) => Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, bounds, color);
    private static void Text(string text, int x, int y, Color? color = null, float scale = .85f) => Utils.DrawBorderString(Main.spriteBatch, text, new Vector2(x, y), color ?? Color.White, scale);
    private static bool Button(Rectangle box, string label, bool enabled = true, bool active = false)
    {
        bool hover = box.Contains(Mouse);
        Rect(box, !enabled ? new Color(38, 44, 56) : active ? new Color(37, 102, 92) : hover ? new Color(63, 85, 108) : new Color(40, 56, 76));
        Utils.DrawBorderString(Main.spriteBatch, label, new Vector2(box.Center.X, box.Center.Y), enabled ? Color.White : Color.Gray, .8f, .5f, .5f);
        if (!enabled || !Click(box)) return false;
        UsedClick();
        return true;
    }
    private static void DrawItem(Item item, int x, int y, float scale = .78f)
    {
        float oldScale = Main.inventoryScale;
        Main.inventoryScale = scale;
        ItemSlot.Draw(Main.spriteBatch, ref item, ItemSlot.Context.BankItem, new Vector2(x, y));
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
        Rect(box, Background);
        Rect(new Rectangle(box.X, box.Y, box.Width, 3), Accent);
        string title = mode == Mode.Select ? Categories.Text("ChooseCategory") : mode == Mode.Transfer ? Categories.Text("TransferChest") : viewReady ? Categories.Text("ChestTitle", Categories.Name(category)) : Categories.Text("SortingChest");
        Text(title, box.X + 16, box.Y + 12, Accent, 1f);
        if (Button(new Rectangle(box.Right - 42, box.Y + 9, 30, 28), "×")) { Close(); return; }

        if (mode == Mode.Select) DrawSelector(box);
        else if (mode == Mode.Transfer) DrawTransfer(box);
        else DrawChest(box);

        string status = State.Pending != null ? Categories.Text(State.Pending.World == StorageWorld.WorldKey ? "Pending" : "PendingWorld") : Status;
        Text(status, box.X + 16, box.Bottom - 43, new Color(240, 213, 149), .72f);
        if (State.Returns.Count > 0 && Button(new Rectangle(box.Right - 188, box.Bottom - 42, 172, 30), Categories.Text("CollectReturn"))) State.CollectReturn();
        Text(Categories.Text("CloseHint"), box.X + 16, box.Bottom - 21, Color.SlateGray, .67f);
    }

    private static void DrawSelector(Rectangle box)
    {
        Text(Categories.Text("ChooseHint"), box.X + 16, box.Y + 49, Color.LightGray, .78f);
        for (int i = 0; i < Categories.Count; i++) {
            StorageCategory value = (StorageCategory)i;
            Rectangle button = new(box.X + 16 + i % 4 * 163, box.Y + 82 + i / 4 * 50, 151, 40);
            if (Button(button, Categories.Name(value), true, value == State.SelectedCategory)) {
                State.SelectedCategory = value;
                if (selectingPlacedChest) {
                    StorageNetwork.Configure(Position, value);
                    OpenChest(Position);
                }
                else Close();
                break;
            }
            Rect(new Rectangle(button.X, button.Y, 4, button.Height), Categories.Color(value));
        }
        Text(Categories.Text("Selected", Categories.Name(State.SelectedCategory)), box.X + 16, box.Y + 296, Accent);
    }

    private static void DrawTransfer(Rectangle box)
    {
        Text(Categories.Text("TransferHint"), box.X + 16, box.Y + 50, Color.LightGray, .8f);
        Rectangle deposit = new(box.X + 24, box.Y + 103, 102, 102);
        Rect(deposit, deposit.Contains(Mouse) ? new Color(40, 109, 98) : new Color(32, 67, 70));
        DrawItem(selected, deposit.X + 24, deposit.Y + 20, 1f);
        Text(Categories.Text("Deposit"), deposit.X + 19, deposit.Bottom - 23, Accent, .78f);
        if (deposit.Contains(Mouse)) {
            HoverItem(selected);
            if (Click(deposit)) { State.BeginDeposit(ref Main.mouseItem, true); UsedClick(); }
        }
        if (selected.IsAir) Text(Categories.Text("SelectHint"), box.X + 151, box.Y + 112, Color.LightGray);
        else {
            Text(selected.Name, box.X + 151, box.Y + 101, Color.White, .95f);
            Text(Categories.Text("ItemCategory", Categories.Name(Categories.Classify(selected))), box.X + 151, box.Y + 136, Categories.Color(Categories.Classify(selected)));
            Text(stockReady ? Categories.Text("StockCount", stock) : Categories.Text("Loading"), box.X + 151, box.Y + 172, Accent, 1f);
            Text(Categories.Text("MatchingChests", matchingChests), box.X + 151, box.Y + 211, Color.LightGray);
        }
        Text(Categories.Text("TransferHelp1"), box.X + 24, box.Y + 267, Color.LightGray, .78f);
        Text(Categories.Text("TransferHelp2"), box.X + 24, box.Y + 292, Color.LightGray, .78f);
    }

    private static void DrawChest(Rectangle box)
    {
        if (!viewReady) {
            Text(Categories.Text("Loading"), box.X + 16, box.Y + 60);
            // An interrupted placement can leave an empty unbound chest; claiming it is explicit.
            if (StorageWorld.TryChest(Position, out var chest) && chest.Owner.Length == 0 && Button(new Rectangle(box.X + 16, box.Y + 100, 220, 36), Categories.Text("Claim"))) {
                StorageNetwork.Configure(Position, State.SelectedCategory); Refresh();
            }
            return;
        }
        int occupied = items.Count(i => !i.IsAir);
        Text(Categories.Text("Capacity", occupied, capacity), box.X + 16, box.Y + 48, Color.LightGray, .78f);
        for (int p = 0; p < 3; p++) if (Button(new Rectangle(box.X + 277 + p * 68, box.Y + 43, 60, 29), (p + 1).ToString(), true, page == p)) page = p;
        bool empty = occupied == 0 && State.Pending == null;
        if (Button(new Rectangle(box.Right - 172, box.Y + 43, 156, 29), Categories.Text("ChangeCategory"), empty)) { selectingPlacedChest = true; mode = Mode.Select; return; }

        for (int i = 0; i < 40; i++) {
            int slot = page * 40 + i;
            int x = box.X + 16 + i % 10 * 48;
            int y = box.Y + 88 + i / 10 * 49;
            var bounds = new Rectangle(x, y, 44, 44);
            DrawItem(items[slot], x, y);
            if (slot >= capacity) Rect(new Rectangle(x, y + 41, 40, 3), Color.Orange);
            if (!bounds.Contains(Mouse)) continue;
            HoverItem(items[slot]);
            if (!Click(bounds)) continue;
            UsedClick();
            if (!Main.mouseItem.IsAir) State.BeginDeposit(ref Main.mouseItem, false);
            else if (!items[slot].IsAir) State.BeginWithdraw(slot, revision);
        }
        Text(Categories.Text("ChestHelp1"), box.Right - 172, box.Y + 99, Color.LightGray, .73f);
        Text(Categories.Text("ChestHelp2"), box.Right - 172, box.Y + 128, Color.LightGray, .73f);
        Text(Categories.Text("ChestHelp3"), box.Right - 172, box.Y + 157, Color.LightGray, .73f);
        if (capacity == 40) Text(Categories.Text("OverflowHint"), box.X + 16, box.Y + 290, Color.Orange, .73f);
        else Text(Categories.Text("ShiftHint"), box.X + 16, box.Y + 290, Color.LightGray, .73f);
    }
}
