using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using Goodnight.Core;
using Goodnight.Hardware;
using Forms = System.Windows.Forms;

namespace Goodnight;

public sealed class App : Application, IHost
{
    private const int MorningKey = 1, HotKeyMessage = 0x0312;

    private readonly Engine _engine;
    private readonly World _world;
    private readonly Sound _sound;
    private readonly OtherLights _others;
    private volatile string? _otherProblem;
    private int _openRgb;
    private readonly MainWindow _window;
    private readonly HelperLink _helper;
    private readonly QuickPanel _panel;
    private readonly ClockIcon _clock;
    private readonly Forms.ToolStripItem _nightItem, _camItem, _quitItem;
    private readonly HwndSource _keys;
    private bool _keyOn;

    public Settings Settings { get; }
    public Reading Now => _engine.Now;
    public bool Quitting { get; private set; }
    public bool CanLimit => HelperLink.Installed;
    public bool StartsWithWindows { get => Apps.StartsWithWindows; set => Apps.TakeOverStartup(Settings, value); }

    [STAThread]
    public static void Main(string[] args)
    {
        if (args is ["--guard", var id] && int.TryParse(id, out var process)) { Guard.Watch(process); return; }
        // Pressed from the taskbar button's right-click menu, or started normally.
        var wanted = args.FirstOrDefault(a => a is "--goodnight" or "--morning" or "--quit") ?? "--show";
        using var only = new Mutex(true, "GoodnightPC.app", out var first);
        var calls = new[] { "--show", "--goodnight", "--morning", "--quit" }
            .ToDictionary(c => c, c => new EventWaitHandle(false, EventResetMode.AutoReset, "GoodnightPC." + c[2..]));
        if (!first)
        {
            AllowSetForegroundWindow(-1);
            calls[wanted].Set();
            return;
        }
        if (wanted == "--quit") return;
        var app = new App(args.Contains("--background"), args.Contains("--take-over"));
        foreach (var (call, signal) in calls)
            ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => app.Dispatcher.BeginInvoke(() => app.Answer(call)), null, -1, false);
        if (wanted != "--show") calls[wanted].Set();
        app.Run();
    }

    private void Answer(string call)
    {
        if (call == "--morning") _window.Morning();
        else if (call == "--quit") Quit(); // from setup, so the fans are handed over properly
        else if (call == "--goodnight") StartNight();
        else Open();
    }

    private void StartNight()
    {
        Open();
        _window.Goodnight();
    }

    /// <summary>From the panel. The window opens, because it shows what was closed.</summary>
    private void ToggleVr()
    {
        Open();
        _window.ToggleVr();
    }

    private App(bool background, bool takeOver)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, e) => Log.Write("unexpected: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("crash: " + e.ExceptionObject);
        Settings = Settings.Load();
        Guard.Start();
        if ((takeOver || StartsWithWindows) && (Settings.HasCooler || Engine.CoolerIsHere)) Apps.CloseCam(); // CAM may still have started by itself
        if (takeOver) StartsWithWindows = true;
        _helper = new HelperLink(() => Settings is { Night: true, NightLimits: true } ? $"limit {(Settings.NightGpuWatts == 0 ? "auto" : Settings.NightGpuWatts)} noboost" : null);
        _engine = new Engine(Settings, () => _helper.Cpu);
        _keys = new HwndSource(new HwndSourceParameters("Goodnight PC keys") { ParentWindow = -3 });
        _keys.AddHook(OnMessage);
        _sound = new Sound(new Speakers(), Settings);
        _others = new OtherLights(Settings, () => new OpenRgb(Settings.OpenRgbPort), device => World.DoneHere(device, Settings));
        _world = new World(_engine, _helper, Settings, _sound, _others, on => Dispatcher.Invoke(() => SetMorningKey(on)),
            areas => Dispatcher.Invoke(() => Cover.Show(areas)));
        _window = new MainWindow(this);
        _panel = new QuickPanel(this, Open, StartNight, _window.Morning, ToggleVr);
        if (Settings.Night) SetMorningKey(true);

        var menu = new Forms.ContextMenuStrip();
        _nightItem = menu.Items.Add("Goodnight", null, (_, _) => { if (Settings.Night) _window.Morning(); else StartNight(); });
        menu.Items.Add("Open Goodnight PC", null, (_, _) => Open());
        menu.Items.Add(new Forms.ToolStripSeparator());
        _camItem = menu.Items.Add("Give the cooler back to NZXT CAM", null, (_, _) => { StartsWithWindows = false; Quit(); Apps.OpenCam(); });
        _quitItem = menu.Items.Add("Quit (fans stay at 70%)", null, (_, _) => Quit());
        _clock = new ClockIcon(_panel.Toggle, menu);
        _engine.Updated += () => Dispatcher.BeginInvoke(ShowNow);
        ShowNow();
        if (!Settings.ShownByClock) _ = ShowByClock();
        Task.Run(_world.LightsAfterStart);
        _ = KeepSoundRight();
        _ = KeepOthersRight();

        var jobs = new JumpList();
        foreach (var (title, call) in new[] { ("Goodnight", "--goodnight"), ("Good morning", "--morning") })
            jobs.JumpItems.Add(new JumpTask { Title = title, Arguments = call, ApplicationPath = Environment.ProcessPath, IconResourcePath = Environment.ProcessPath });
        JumpList.SetJumpList(this, jobs);
        SessionEnding += (_, _) => Guard.MarkClean();
        if (!background) Open(takeFocus: !takeOver);
    }

    private void ShowNow()
    {
        if (Quitting) return;
        _window.Refresh();
        if (_panel.IsVisible) _panel.Refresh();
        _clock.Update(Now, Settings.Night, Settings.HeatPopups);
        _nightItem.Text = Settings.Night ? "Good morning" : "Goodnight";
        _camItem.Visible = Now.HasCooler && HasCam;
        _quitItem.Text = Now.HasCooler ? $"Quit (fans stay at {Curves.HandOver}%)" : "Quit";
    }

    /// <summary>On its own, so slow sound software can never hold up the cooling.</summary>
    private async Task KeepSoundRight()
    {
        string? last = null;
        while (!Quitting)
        {
            string? problem = null;
            try { await Task.Run(_sound.KeepUp); } catch (Exception e) { problem = e.Message; }
            if (problem != null && problem != last) Log.Write("sound: " + problem);
            last = problem;
            await Task.Delay(3000);
        }
    }

    /// <summary>Lights plugged in later, or found late by OpenRGB, join in here.</summary>
    private async Task KeepOthersRight()
    {
        string? last = null;
        if (Settings.UseOpenRgb) await Task.Run(StartOpenRgb);
        while (!Quitting)
        {
            if (Settings.UseOpenRgb)
            {
                await Task.Run(CheckOthers);
                if (_otherProblem is { } problem && problem != last) Log.Write("other lights: " + problem);
                last = _otherProblem;
            }
            await Task.Delay(_others.Names.Count == 0 ? 5000 : 30000);
        }
    }

    private void StartOpenRgb()
    {
        try { if (OpenRgbApp.Start(World.DoneHere(Settings))) Log.Write("started OpenRGB"); }
        catch (Exception e) { Log.Write("OpenRGB didn't start: " + e.Message); }
    }

    private void CheckOthers()
    {
        var id = OpenRgbApp.ProcessId;
        try
        {
            _others.KeepUp(id != Interlocked.Exchange(ref _openRgb, id));
            _otherProblem = null;
        }
        catch (Exception e) { _otherProblem = id == 0 ? "OpenRGB isn't open" : e.Message; }
    }

    private async Task ShowByClock()
    {
        for (var i = 0; i < 10 && !Settings.ShownByClock; i++)
        {
            await Task.Delay(1000); // Windows lists the icon a moment after it first appears
            if (!ClockIcon.KeepInView()) continue;
            Settings.ShownByClock = true;
            Settings.Save();
        }
    }

    private void Open() => Open(true);

    private void Open(bool takeFocus)
    {
        if (!_window.IsLoaded) PlaceWindow();
        _window.ShowActivated = takeFocus;
        _window.Show();
        _window.WindowState = WindowState.Normal;
        if (takeFocus) _window.Activate();
    }

    /// <summary>First time, open on the second screen so it isn't on top of a game.</summary>
    private void PlaceWindow()
    {
        var screen = Forms.Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Forms.Screen.PrimaryScreen!;
        var handle = new WindowInteropHelper(_window).EnsureHandle();
        var scale = GetDpiForWindow(handle) / 96.0;
        var (w, h) = ((int)(_window.Width * scale), (int)(_window.Height * scale));
        var area = screen.WorkingArea;
        if (_window.TallestHeight * scale > area.Height)
        {
            _window.FitInto(area.Height / scale);
            (w, h) = ((int)(_window.Width * scale), (int)(_window.Height * scale));
        }
        SetWindowPos(handle, 0, area.Left + (area.Width - w) / 2, area.Top + Math.Max(0, (area.Height - h) / 2), 0, 0, 0x0001 | 0x0004 | 0x0010);
    }

    private bool SetMorningKey(bool on)
    {
        if (on && !_keyOn) _keyOn = RegisterHotKey(_keys.Handle, MorningKey, 0x4000 | 0x0002 | 0x0001, 'M');
        else if (!on && _keyOn) { UnregisterHotKey(_keys.Handle, MorningKey); _keyOn = false; }
        return _keyOn;
    }

    private nint OnMessage(nint window, int message, nint id, nint keys, ref bool handled)
    {
        if (message == HotKeyMessage && id == MorningKey) { handled = true; _window.Morning(); }
        return 0;
    }

    private void Quit()
    {
        if (Quitting) return;
        Quitting = true;
        Guard.MarkClean();
        _clock.Dispose();
        _helper.Dispose();
        _engine.Dispose();
        Shutdown();
    }

    // ---- For the window
    public IReadOnlyList<StepResult> BeginNight(Func<string, bool> mayDarken, Action<string> tell) => Logged("night", Night.Begin(_world, mayDarken, tell));
    public IReadOnlyList<StepResult> EndNight() => Logged("morning", Night.End(_world));
    public IReadOnlyList<StepResult> EnterVr(Action<string> tell) => Logged("VR mode", Night.EnterVr(_world, tell));
    public IReadOnlyList<StepResult> LeaveVr() => Logged("left VR mode", Night.LeaveVr(_world));
    public void LimitsChanged() { Settings.Save(); _helper.Apply(); }
    public void ThemeChanged() { Settings.Save(); _window.Refresh(); if (_panel.IsVisible) _panel.Refresh(); }
    public void LightsChanged()
    {
        Settings.Save();
        if (!Settings.Night) { _world.Repaint(); return; }
        Settings.OtherChanged = true; // at night they stay dark until morning
        Settings.Save();
    }

    public bool HasCam => Apps.CamInstalled;

    public OtherState Other
    {
        get
        {
            var here = Settings.UseOpenRgb || OpenRgbApp.IsHere;
            if (!Settings.UseOpenRgb) return new(here, false, "");
            var names = _others.Names;
            return _otherProblem is { } problem ? new(here, true, names.Count > 0 ? "Partly" : "Not working", problem)
                : new(here, true, names.Count switch { 0 => "Looking", 1 => "1 found", var n => n + " found" }, names.Count == 0 ? null : string.Join("\n", names));
        }
    }

    public string? UseOther(bool on)
    {
        if (!on)
        {
            try { if (Settings.Night) _others.Morning(); }
            finally { Settings.UseOpenRgb = false; Settings.Save(); _others.Forget(); _otherProblem = null; }
            return null;
        }
        Settings.UseOpenRgb = true;
        Settings.Save();
        var wasOpen = OpenRgbApp.ProcessId != 0;
        if (!wasOpen) StartOpenRgb();
        Interlocked.Exchange(ref _openRgb, 0);
        for (var end = Environment.TickCount64 + (wasOpen ? 6000 : 45000); _others.Names.Count == 0 && Environment.TickCount64 < end; Thread.Sleep(1500)) CheckOthers();
        if (_others.Names.Count == 0)
            return _otherProblem == null ? "OpenRGB is on but hasn't found any lights. Open it beside the clock to see what it says."
                : wasOpen ? "OpenRGB is open but its server is off. In OpenRGB, open SDK Server and press Start Server."
                : _otherProblem + ". Try opening it once yourself.";
        var rivals = OpenRgbApp.OpenRivals();
        return rivals.Count == 0 ? null : $"Also open: {string.Join(", ", rivals)}. If lights come back on by themselves, close {(rivals.Count == 1 ? "it" : "those")}.";
    }

    public void InstallOther() => OpenRgbApp.Install();

    public void ScreenChanged() { Settings.Save(); _engine.UpdateScreen(); }

    public void TakeOverFromCam()
    {
        Apps.CloseCam();
        _engine.WaitUntilConnected(12000);
        StartsWithWindows = true;
    }

    private static IReadOnlyList<StepResult> Logged(string what, IReadOnlyList<StepResult> results)
    {
        Log.Write(what + ": " + string.Join(", ", results.Select(r => $"{r.Name}={(r.Ok ? r.Detail : "FAILED " + r.Detail)}")));
        return results;
    }

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
}
