using System.Collections.Concurrent;
using System.IO;
using Goodnight.Core;
using Goodnight.Hardware;

namespace Goodnight;

public sealed record Reading(bool Connected, double? Coolant, int FanRpm, int FanDuty, int PumpRpm, int? Gpu, string? Problem, double? Cpu = null, string? Alert = null, bool HasCooler = true, SystemUsage? Usage = null, string? Heat = null)
{
    /// <summary>What is wrong with the cooling, or null. Heat is added, because it matters most when the cooler can't be reached.</summary>
    public string? Trouble => Alert ?? (Problem != null && Heat != null ? $"{Problem}\n{Heat}" : Problem);

    public static readonly Reading Starting = new(false, null, 0, 0, 0, null, "Connecting to the cooler");
}

/// <summary>Owns the cooler and the fan controller. All device work happens on its one thread.</summary>
public sealed class Engine : IDisposable
{
    private const int TickMs = 2000, MissesBeforeReconnect = 3, PictureMs = 4000, PictureFailures = 3;
    private const int Kraken = 0x3008, FanController = 0x2011;

    private readonly Settings _settings;
    private readonly Func<double?> _cpu;
    private readonly Func<bool> _coolerIsHere;
    private readonly BlockingCollection<Action> _jobs = [];
    private readonly Thread _thread;
    private NzxtDevice? _kraken, _fans;
    private volatile bool _stop;
    private volatile Reading _now = Reading.Starting;
    private int _misses, _duty;
    private byte _orientation;
    private Health _health = new();
    private readonly Health _chips = new(); // kept when the cooler reconnects, because the chips stay as hot as they were
    private readonly SystemMonitor _monitor = new();
    private PumpScreen? _screen;
    private int _screenFailures, _fanMisses;
    private long _nextPicture;
    private object? _shown;
    private byte[]? _pumpCurve, _krakenFanCurve;
    private int _krakenFanRpm, _krakenFanDuty;
    private (double Coolant, double Cpu, int Fans, DateTime Since)? _night;
    private string? _lastState;
    private volatile bool _looked;

    public Reading Now => _now;
    public event Action? Updated;

    /// <summary>False on a PC without the NZXT cooler and fan controller. Its fans are then left to the PC itself.</summary>
    public bool HasCooler => _settings.HasCooler;

    /// <param name="coolerIsHere">For tests.</param>
    public Engine(Settings settings, Func<double?> cpu, Func<bool>? coolerIsHere = null)
    {
        _coolerIsHere = coolerIsHere ?? (() => CoolerIsHere);
        _cpu = cpu;
        _settings = settings;
        if (!HasCooler) _now = _now with { HasCooler = false, Problem = null };
        _thread = new Thread(Loop) { IsBackground = true, Name = "Cooling" };
        _thread.SetApartmentState(ApartmentState.STA); // it also draws the pump screen
        _thread.Start();
    }

    private void Loop()
    {
        while (!_stop)
        {
            try
            {
                if (LookForCooler())
                {
                    Connect();
                    Tick();
                }
                else
                {
                    Screens.KeepAwake(_settings.Night);
                    var (gpu, usage) = _monitor.Read();
                    var cpu = _cpu();
                    _now = new(false, null, 0, 0, 0, gpu, null, cpu, HasCooler: false, Usage: usage, Heat: _chips.CheckHeat(cpu, gpu));
                }
            }
            catch (Exception e)
            {
                Disconnect();
                var (gpu, usage) = _monitor.Read();
                var cpu = _cpu();
                _now = _now with { Connected = false, Coolant = null, Gpu = gpu, Cpu = cpu, Alert = null, Heat = _chips.CheckHeat(cpu, gpu), Problem = e.Message, HasCooler = true, Usage = usage };
            }
            var state = _now.Alert?.Split('(')[0] ?? _now.Problem ?? (_now.HasCooler ? "in control" : "no NZXT cooler, so the PC runs its own fans"); // the temperature in an alert keeps changing
            if (state != _lastState) Log.Write((_lastState = state) + (_now.HasCooler ? $": coolant {_now.Coolant:0.0} C, fans {_now.FanDuty}%, pump {_now.PumpRpm} rpm" : ""));
            Updated?.Invoke();
            var until = Environment.TickCount64 + TickMs;
            while (!_stop && until - Environment.TickCount64 is > 0 and var left)
                if (_jobs.TryTake(out var job, (int)left)) { job(); until = Math.Min(until, Environment.TickCount64 + 150); }
        }
        try { if (_fans != null) SetFans(Curves.HandOver); } catch (Exception e) { Log.Write("hand-over failed: " + e.Message); }
        try { _kraken?.Send(Messages.PumpCurve(Curves.Pump(CurveMode.Day))); } catch (Exception e) { Log.Write("pump hand-over failed: " + e.Message); }
        try { _kraken?.Send(Messages.KrakenFanCurve(Curves.KrakenFan(CurveMode.Day))); } catch (Exception e) { Log.Write("cooler fan hand-over failed: " + e.Message); }
        try { _kraken?.Send(Messages.ScreenShowsCoolant); } catch (Exception) { /* closing anyway */ }
        Disconnect();
    }

    public static bool CoolerIsHere => NzxtDevice.IsHere(Kraken) && NzxtDevice.IsHere(FanController);

    /// <summary>Once one was found it counts as there, so a cooler that drops out is reported and never mistaken for a PC without one.</summary>
    private bool LookForCooler()
    {
        if (!HasCooler && _coolerIsHere())
        {
            _settings.HasCooler = true;
            _settings.Save();
        }
        _looked = true;
        return HasCooler;
    }

    private void Connect()
    {
        if (_kraken != null && _fans != null) return;
        if (Apps.CamRunning) throw new IOException("NZXT CAM is open and has the cooler");
        _kraken = new NzxtDevice(Kraken, "cooler");
        _fans = new NzxtDevice(FanController, "fan controller");
        foreach (var m in Messages.FansStart) _fans.Send(m);
        SetFans(_settings.Night ? 40 : Curves.HandOver);
        foreach (var m in Messages.KrakenStart) _kraken.Send(m);
        if (_kraken.Next(0x31, 0x01, 1500, Messages.ScreenInfo) is { } info) _orientation = info[0x1A];
        _kraken.Send(Messages.ScreenShowsCoolant);
        ApplyScreen();
        if (_settings.Night || _settings.LightsAreOurs) ApplyLights();
        Screens.KeepAwake(_settings.Night);
        (_misses, _fanMisses, _duty, _pumpCurve, _krakenFanCurve, _shown, _nextPicture) = (0, 0, 0, null, null, null, 0);
        (_krakenFanRpm, _krakenFanDuty) = (0, 0);
        _health = new();
    }

    private void Tick()
    {
        double? coolant = null;
        int? pump = null;
        if (_kraken!.Next(0x75, 0x01, 1000, Messages.KrakenStatus) is { } k)
        {
            (var t, var rpm, _) = Messages.ReadKraken(k);
            (_krakenFanRpm, _krakenFanDuty) = Messages.ReadKrakenFan(k);
            pump = rpm;
            coolant = t;
            _misses = 0;
        }
        else _misses++;

        var fanReport = _fans!.Next(0x67, 0x02, 1200);
        int? fan = fanReport is { } f ? Messages.ReadFan(f).Rpm : null;
        _fanMisses = fan == null ? _fanMisses + 1 : 0;
        var alert = _health.Check(coolant, pump, fan, _duty);
        var cpu = _cpu();
        var mode = _chips.TooHotForQuiet(cpu) ? CurveMode.Hot : _settings.Night ? CurveMode.Night : CurveMode.Day;
        var curve = alert != null ? Messages.PumpFlatOut : Messages.PumpCurve(Curves.Pump(mode));
        if (_pumpCurve == null || !curve.SequenceEqual(_pumpCurve)) _kraken.Send(_pumpCurve = curve);
        var fanCurve = alert != null ? Messages.KrakenFanFlatOut : Messages.KrakenFanCurve(Curves.KrakenFan(mode));
        if (_krakenFanCurve == null || !fanCurve.SequenceEqual(_krakenFanCurve))
        {
            _kraken.Send(_krakenFanCurve = fanCurve);
            var duties = fanReport is { } fr ? Messages.ReadFanDuties(fr) : (Fan1: 0, Fan2: 0, Fan3: 0);
            var which = alert != null ? "full speed" : mode switch { CurveMode.Night => "quiet", CurveMode.Hot => "hot", _ => "day" };
            Log.Write($"cooler fan curve: {which} (cooler fan {_krakenFanRpm} rpm/{_krakenFanDuty}%, controller duties {duties.Fan1}/{duties.Fan2}/{duties.Fan3}%)");
        }
        SetFans(alert != null ? 100 : Curves.Step(_duty, coolant, mode));
        if (_misses >= MissesBeforeReconnect) throw new IOException("the cooler stopped answering");
        if (_fanMisses >= MissesBeforeReconnect) throw new IOException("the fan controller stopped answering");

        var (gpu, usage) = _monitor.Read();
        _now = new(true, coolant, fan ?? _now.FanRpm, _duty, pump ?? _now.PumpRpm, gpu,
            coolant == null ? "Can't read the coolant, so the fans are at full speed" : null, cpu, alert, Usage: usage, Heat: _chips.CheckHeat(cpu, gpu));
        KeepScore();
        ShowPicture();
    }

    /// <summary>Notes how warm and how loud each night got, so the curves can be judged on real nights.</summary>
    private void KeepScore()
    {
        if (_settings.Night)
        {
            var n = _night ?? (0, 0, 0, DateTime.Now);
            _night = (Math.Max(n.Coolant, _now.Coolant ?? 0), Math.Max(n.Cpu, _now.Cpu ?? 0), Math.Max(n.Fans, _duty), n.Since);
        }
        else if (_night is { } n)
        {
            _night = null;
            Log.Write($"the night, {(DateTime.Now - n.Since).TotalHours:0.0} hours: hottest coolant {n.Coolant:0.0} C, hottest CPU {n.Cpu:0} C, fastest fans {n.Fans}%");
        }
    }

    /// <summary>Draws the dial when a number on it changed. If the screen won't take it, the cooler shows its own coolant view.</summary>
    private void ShowPicture()
    {
        if (_settings.Night || _settings.ScreenBrightness == 0 || _screenFailures >= PictureFailures || Environment.TickCount64 < _nextPicture) return;
        int? Whole(double? value) => value is { } v ? (int)Math.Round(v) : null;
        var (cpu, coolant, turn) = (Whole(_now.Cpu), Whole(_now.Coolant), (_orientation + _settings.ScreenTurn) % 4);
        var picture = (cpu, _now.Gpu, coolant, turn);
        if (picture.Equals(_shown)) return;
        _nextPicture = Environment.TickCount64 + PictureMs;
        try
        {
            _screen ??= new PumpScreen(_kraken!);
            _screen.Show(PumpPicture.ToBytes(PumpPicture.Draw(cpu, _now.Gpu, coolant, turn)));
            if (_shown == null) Log.Write($"pump screen shows the dial, turned {turn * 90} degrees");
            _shown = picture;
            _screenFailures = 0;
        }
        catch (Exception e)
        {
            _screenFailures++;
            Log.Write($"pump screen: {e.Message}{(_screenFailures == PictureFailures ? ", so it shows the coolant instead" : "")}");
            _screen?.Dispose();
            (_screen, _shown) = (null, null);
            _kraken!.Send(Messages.ScreenShowsCoolant);
        }
    }

    private void SetFans(int duty)
    {
        _duty = duty;
        _fans!.Send(Messages.FanDuty(duty));
    }

    private void ApplyScreen()
    {
        _nextPicture = 0;
        _kraken!.Send(Messages.ScreenBrightness(_settings.Night ? 0 : _settings.ScreenBrightness, _orientation));
    }

    private void ApplyLights()
    {
        var light = Light.From(_settings, !_settings.Night);
        for (var channel = 0; channel < 3; channel++)
            foreach (var m in light.Moving ? [Messages.FanRainbow(channel)] : Messages.FanLight(channel, light.R, light.G, light.B)) _fans!.Send(m);
    }

    private void Disconnect()
    {
        _screen?.Dispose();
        _screen = null;
        _kraken?.Dispose();
        _fans?.Dispose();
        _kraken = _fans = null;
    }

    /// <summary>Runs on the device thread, and throws here if it failed there.</summary>
    private void Do(Action work)
    {
        if (_stop) return;
        var done = new TaskCompletionSource();
        _jobs.Add(() =>
        {
            try
            {
                if (HasCooler && (_kraken == null || _fans == null)) throw new IOException(_now.Problem ?? "the cooler isn't connected");
                work();
                done.SetResult();
            }
            catch (Exception e) { done.SetException(e); }
        });
        if (!((IAsyncResult)done.Task).AsyncWaitHandle.WaitOne(10000)) throw new TimeoutException("the cooler didn't answer in time");
        done.Task.GetAwaiter().GetResult();
    }

    public void WaitUntilConnected(int milliseconds)
    {
        for (var end = Environment.TickCount64 + milliseconds; !(_looked && (!HasCooler || _now.Connected)); Thread.Sleep(200))
            if (Environment.TickCount64 > end) throw new IOException(_now.Problem ?? "the cooler isn't connected");
    }

    /// <summary>Changes the fan rule at once. Lights and screen follow through their own steps. The choice is saved before
    /// anything can fail, because the other steps go ahead anyway and the main button has to offer the way back.</summary>
    public void SetNight(bool night, int patience = 12000)
    {
        _settings.Night = night;
        _settings.Save();
        WaitUntilConnected(patience);
        Do(() =>
        {
            Screens.KeepAwake(night);
            if (!HasCooler) return;
            _duty = 0; // straight to the new speed, no gliding
            Tick();
        });
        if (HasCooler && _now.Coolant == null) throw new IOException("the coolant temperature can't be read");
    }

    public void UpdateScreen() { if (HasCooler) Do(ApplyScreen); }
    public void UpdateLights() { if (HasCooler) Do(ApplyLights); }

    public void Dispose()
    {
        _stop = true;
        _jobs.Add(() => { });
        _thread.Join(4000);
    }
}
