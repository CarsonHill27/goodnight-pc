using System.Runtime.InteropServices;

namespace Goodnight.Helper;

/// <summary>AMD's memory bus through the PawnIO driver. Shares it politely with other hardware tools.</summary>
public sealed class Smbus : ISmbus, IDisposable
{
    private const int ByteData = 2, BlockData = 5, WriteIt = 0, ReadIt = 1;
    private readonly nint _library, _driver;
    private readonly Execute _execute;
    private readonly Close _close;
    private readonly Mutex _turn = new(false, @"Global\Access_SMBUS.HTP.Method");

    public Smbus()
    {
        // Both files are in folders only admins can change.
        _library = NativeLibrary.Load(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PawnIO", "PawnIOLib.dll"));
        T Get<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_library, name));
        _execute = Get<Execute>("pawnio_execute");
        _close = Get<Close>("pawnio_close");
        Check(Get<Open>("pawnio_open")(out _driver), "open the driver");
        var module = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "SmbusPIIX4.bin"));
        Check(Get<Load>("pawnio_load")(_driver, module, module.Length), "load the memory bus module");
        InTurn(() => { Check(_execute(_driver, "ioctl_piix4_port_sel", [0], 1, new ulong[1], 1, out _), "choose the memory bus"); return true; });
    }

    public byte? Read(byte address, byte register)
    {
        var data = new byte[40];
        return Transfer(address, ReadIt, register, ByteData, data) == 0 ? data[0] : null;
    }

    public void Write(byte address, byte register, byte value)
    {
        var data = new byte[40];
        data[0] = value;
        Check(Transfer(address, WriteIt, register, ByteData, data), "write to the memory lights");
    }

    public void WriteBlock(byte address, byte register, byte[] block)
    {
        if (block.Length is 0 or > 32) throw new ArgumentException("a block is 1 to 32 bytes");
        var data = new byte[40];
        data[0] = (byte)block.Length;
        block.CopyTo(data, 1);
        Check(Transfer(address, WriteIt, register, BlockData, data), "write to the memory lights");
    }

    private int Transfer(byte address, int direction, byte register, int kind, byte[] data)
    {
        // Checked again here, so no mistake elsewhere can reach the memory's settings or power chips.
        if (address is < Ram.First or > Ram.Last) throw new ArgumentException("that address is off limits");
        var input = new ulong[9];
        (input[0], input[1], input[2], input[3]) = (address, (ulong)direction, register, (ulong)kind);
        Buffer.BlockCopy(data, 0, input, 32, 40);
        var output = new ulong[5];
        var result = InTurn(() => _execute(_driver, "ioctl_smbus_xfer", input, input.Length, output, output.Length, out _));
        if (result == 0 && direction == ReadIt) Buffer.BlockCopy(output, 0, data, 0, 40);
        return result;
    }

    private T InTurn<T>(Func<T> work)
    {
        try { if (!_turn.WaitOne(2000)) throw new TimeoutException("another program is busy with the memory bus"); }
        catch (AbandonedMutexException) { /* it is ours now */ }
        try { return work(); } finally { _turn.ReleaseMutex(); }
    }

    private static void Check(int result, string what) { if (result != 0) throw new InvalidOperationException($"couldn't {what} (0x{result:X8})"); }

    public void Dispose() { _close(_driver); _turn.Dispose(); NativeLibrary.Free(_library); }

    private delegate int Open(out nint driver);
    private delegate int Load(nint driver, byte[] module, nint size);
    private delegate int Execute(nint driver, [MarshalAs(UnmanagedType.LPStr)] string name, ulong[] input, nint inputs, ulong[] output, nint outputs, out nint returned);
    private delegate int Close(nint driver);
}

/// <summary>Stands in on a PC whose memory bus can't be used.</summary>
public sealed class NoBus(string why) : ISmbus
{
    public bool Usable => false;
    public byte? Read(byte address, byte register) => throw new InvalidOperationException(why);
    public void Write(byte address, byte register, byte value) => throw new InvalidOperationException(why);
    public void WriteBlock(byte address, byte register, byte[] data) => throw new InvalidOperationException(why);
}
