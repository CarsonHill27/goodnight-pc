using System.IO;
using System.IO.Pipes;
using System.Runtime.Intrinsics.X86;
using System.Text;
using Goodnight.Core;
using Goodnight.Hardware;

/// <summary>
/// Measures how slow the real fans and pump can go. Only runs from calibrate.ps1, with the app closed.
/// Anything unexpected ends the load and leaves the fans at full speed.
/// </summary>
public class Calibration
{
    private const double StopCoolant = 46, StopCpu = 93;
    private NzxtDevice _cooler = null!, _fans = null!;
    private StreamWriter _log = null!;
    private volatile bool _working;
    private bool _night;
    private readonly long _start = Environment.TickCount64;
    private int _fan, _pump, _rpm, _late;

    [Fact]
    public void Measure()
    {
        if (Environment.GetEnvironmentVariable("GOODNIGHT_CALIBRATE") is not { } path) return;
        using var log = _log = new StreamWriter(path) { AutoFlush = true };
        using var cooler = _cooler = new NzxtDevice(0x3008, "cooler");
        using var fans = _fans = new NzxtDevice(0x2011, "fan controller");
        try
        {
            foreach (var m in Messages.FansStart) fans.Send(m);
            foreach (var m in Messages.KrakenStart) cooler.Send(m);
            Note(Ask("limit 200 noboost"));
            _night = true;
            Hold("idle", 20);
            _working = true;
            for (var i = 0; i < Environment.ProcessorCount; i++) new Thread(Work) { IsBackground = true, Priority = ThreadPriority.Lowest }.Start();
            Hold("load", int.TryParse(Environment.GetEnvironmentVariable("GOODNIGHT_CALIBRATE_SECONDS"), out var s) ? s : 1200);
            _working = false;
            Hold("after", 30);
            Note("finished");
        }
        catch (Exception e) { Note("STOPPED: " + e.Message); throw; }
        finally
        {
            _working = false;
            try { fans.Send(Messages.FanDuty(100)); cooler.Send(Messages.PumpFlatOut); Note(Ask("restore")); } catch (Exception e) { Note(e.Message); }
        }
    }

    /// <summary>The same rule the app uses at night.</summary>
    private void Follow(double coolant)
    {
        if (_pump != -1) { _cooler.Send(Messages.PumpCurve(Curves.Pump(CurveMode.Night))); _pump = -1; }
        _fans.Send(Messages.FanDuty(_fan = Curves.Step(_fan, coolant, CurveMode.Night)));
    }

    private void Set(int fan, int pump)
    {
        if (pump != _pump) _cooler.Send(Messages.PumpCurve([.. Enumerable.Range(20, 40).Select(t => (byte)(t >= 45 ? 100 : pump))]));
        (_fan, _pump) = (fan, pump);
        _fans.Send(Messages.FanDuty(fan));
    }

    private void Hold(string what, int seconds)
    {
        var (end, next) = (Environment.TickCount64 + seconds * 1000L, 0L);
        while (Environment.TickCount64 < end)
        {
            var k = _cooler.Next(0x75, 1, 1500, Messages.KrakenStatus) ?? throw new IOException("the cooler didn't answer");
            if (_fans.Next(0x67, 2, 1500) is { } f) (_rpm, _late) = (Messages.ReadFan(f).Rpm, 0);
            else if (++_late > 4) throw new IOException("the fan controller didn't answer");
            var (coolant, pump, _) = Messages.ReadKraken(k);
            if (_night) Follow(coolant);
            var reply = Ask("status").Split(' ');
            var cpu = reply is ["ok", var t, _] && double.TryParse(t, out var c) ? c : throw new IOException("no CPU temperature");
            if (Environment.TickCount64 >= next || Environment.TickCount64 + 2000 >= end)
            {
                Note($"{what,-14} fans {_fan,3}% {_rpm,5} rpm | pump {pump,5} rpm | coolant {coolant:0.0} | cpu {cpu:0.0} | gpu {Gpu.Temperature()} | {reply[2]}");
                next = Environment.TickCount64 + (seconds > 30 ? 15000 : 4000);
            }
            if (coolant >= StopCoolant) throw new InvalidOperationException($"coolant reached {coolant}");
            if (cpu >= StopCpu) throw new InvalidOperationException($"CPU reached {cpu}");
            Thread.Sleep(1000);
        }
    }

    private void Note(string text) => _log.WriteLine($"{(Environment.TickCount64 - _start) / 1000,5}s {text}");

    /// <summary>As much arithmetic as each core can do, which is hotter than real work gets.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    private void Work()
    {
        var (a, b) = (System.Runtime.Intrinsics.Vector256.Create(0.999), System.Runtime.Intrinsics.Vector256.Create(0.001));
        var (c, d, e, f, g, h, i, j) = (a, b, a, b, a, b, a, b);
        while (_working)
            for (var n = 0; n < 1_000_000; n++)
            {
                c = Fma.MultiplyAdd(c, a, b); d = Fma.MultiplyAdd(d, a, b); e = Fma.MultiplyAdd(e, a, b); f = Fma.MultiplyAdd(f, a, b);
                g = Fma.MultiplyAdd(g, a, b); h = Fma.MultiplyAdd(h, a, b); i = Fma.MultiplyAdd(i, a, b); j = Fma.MultiplyAdd(j, a, b);
            }
        GC.KeepAlive((c + d + e + f + g + h + i + j).ToString());
    }

    private static string Ask(string request)
    {
        using var pipe = new NamedPipeClientStream(".", HelperLink.PipeName, PipeDirection.InOut);
        pipe.Connect(3000);
        pipe.Write(Encoding.ASCII.GetBytes(request));
        var buffer = new byte[256];
        return Encoding.ASCII.GetString(buffer, 0, pipe.Read(buffer));
    }
}
