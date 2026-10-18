using System.IO;
using Terraria;
using Terraria.DataStructures;
using Terraria.ModLoader.IO;

namespace SmartSortStorage.Common;

public enum TransferKind : byte { RemoteDeposit, ChestDeposit, Withdraw, Sort, CraftingWithdraw }

public sealed class TransferRequest
{
    public string Operation = System.Guid.NewGuid().ToString("N");
    public long Sequence;
    public string World = "";
    public TransferKind Kind;
    public Point16 Position;
    public int Slot;
    public int Revision;
    public int Amount;
    public bool ToInventory;
    public bool ExistingOnly;
    public Item Item = new();
    public TagCompound Save() => new() {
        ["operation"] = Operation, ["seq"] = Sequence, ["world"] = World, ["kind"] = (int)Kind,
        ["x"] = (int)Position.X, ["y"] = (int)Position.Y,
        ["slot"] = Slot, ["revision"] = Revision, ["item"] = ItemIO.Save(Item),
        ["amount"] = Amount, ["inventory"] = ToInventory, ["existing"] = ExistingOnly
    };
    public static TransferRequest Load(TagCompound tag) => new() {
        Operation = tag.GetString("operation"),
        Sequence = tag.GetLong("seq"), World = tag.GetString("world"), Kind = (TransferKind)tag.GetInt("kind"),
        Position = new Point16(tag.GetInt("x"), tag.GetInt("y")), Slot = tag.GetInt("slot"),
        Revision = tag.GetInt("revision"), Item = ItemIO.Load(tag.GetCompound("item")),
        Amount = tag.GetInt("amount"), ToInventory = tag.GetBool("inventory"), ExistingOnly = tag.GetBool("existing")
    };
    public void Write(BinaryWriter writer)
    {
        writer.Write(Operation); writer.Write(Sequence); writer.Write(World); writer.Write((byte)Kind);
        writer.Write(Position.X); writer.Write(Position.Y); writer.Write(Slot); writer.Write(Revision);
        ItemIO.Send(Item, writer, true, true);
        writer.Write(Amount); writer.Write(ToInventory); writer.Write(ExistingOnly);
    }
    public static TransferRequest Read(BinaryReader reader) => new() {
        Operation = reader.ReadString(),
        Sequence = reader.ReadInt64(), World = reader.ReadString(), Kind = (TransferKind)reader.ReadByte(),
        Position = new Point16(reader.ReadInt16(), reader.ReadInt16()), Slot = reader.ReadInt32(), Revision = reader.ReadInt32(),
        Item = ItemIO.Receive(reader, true, true),
        Amount = reader.ReadInt32(), ToInventory = reader.ReadBoolean(), ExistingOnly = reader.ReadBoolean()
    };
}

public sealed class TransferReceipt
{
    public string Operation = "";
    public long Sequence;
    public Item Returned = new();
    public string Status = "";
    public int Moved;
    public TagCompound Save() => new() { ["operation"] = Operation, ["seq"] = Sequence, ["item"] = ItemIO.Save(Returned), ["status"] = Status, ["moved"] = Moved };
    public static TransferReceipt Load(TagCompound tag) => new() {
        Operation = tag.GetString("operation"),
        Sequence = tag.GetLong("seq"), Returned = ItemIO.Load(tag.GetCompound("item")), Status = tag.GetString("status"), Moved = tag.GetInt("moved")
    };
    public void Write(BinaryWriter writer)
    {
        writer.Write(Operation); writer.Write(Sequence); writer.Write(Status); writer.Write(Moved); ItemIO.Send(Returned, writer, true, true);
    }
    public static TransferReceipt Read(BinaryReader reader) => new() {
        Operation = reader.ReadString(),
        Sequence = reader.ReadInt64(), Status = reader.ReadString(), Moved = reader.ReadInt32(), Returned = ItemIO.Receive(reader, true, true)
    };
}
