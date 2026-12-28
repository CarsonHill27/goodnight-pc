using System.Diagnostics;
using System.IO;
using HidSharp;

namespace Goodnight.Hardware;

/// <summary>One NZXT device. A reader thread keeps the newest report of each kind.</summary>
public sealed class NzxtDevice : IDisposable
{
    private readonly HidStream _stream;
    private readonly Dictionary<int, (byte[] Data, long At)> _latest = [];
    private volatile bool _closed;

    public static bool IsHere(int productId) => DeviceList.Local.GetHidDevices(0x1E71, productId).Any();

    public NzxtDevice(int productId, string name)
    {
        var device = DeviceList.Local.GetHidDevices(0x1E71, productId).FirstOrDefault()
            ?? throw new IOException($"{name} not found");
        if (!device.TryOpen(out _stream)) throw new IOException($"another app is using the {name}");
        _stream.WriteTimeout = 1000;
        _stream.ReadTimeout = Timeout.Infinite;
        new Thread(ReadLoop) { IsBackground = true, Name = name }.Start();
    }

    private void ReadLoop()
    {
        try
        {
            while (!_closed)
            {
                var data = _stream.Read();
                if (data.Length < 2) continue;
                lock (_latest)
                {
                    _latest[data[0] << 8 | data[1]] = (data, Stopwatch.GetTimestamp());
                    Monitor.PulseAll(_latest);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or TimeoutException) { _closed = true; }
    }

    public void Send(byte[] message)
    {
        if (_closed) throw new IOException("the device disconnected");
        _stream.Write(message);
        Thread.Sleep(20); // sent back to back, the fan controller drops some messages
    }

    /// <summary>A report of this kind that arrived after the call, or null if none comes in time.</summary>
    public byte[]? Next(byte first, byte second, int milliseconds, byte[]? ask = null)
    {
        var since = Stopwatch.GetTimestamp();
        if (ask != null) Send(ask);
        var watch = Stopwatch.StartNew();
        lock (_latest)
        {
            while (true)
            {
                if (_latest.TryGetValue(first << 8 | second, out var r) && r.At >= since) return r.Data;
                var left = milliseconds - (int)watch.ElapsedMilliseconds;
                if (left <= 0 || _closed) return null;
                Monitor.Wait(_latest, left);
            }
        }
    }

    public void Dispose()
    {
        _closed = true;
        _stream.Dispose();
    }
}
