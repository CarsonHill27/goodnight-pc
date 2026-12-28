using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using Goodnight.Core;
using Microsoft.Win32;

namespace Goodnight.Hardware;

/// <summary>
/// Talks to the small admin helper: CPU temperature, and the overnight limits. It checks in every few seconds,
/// which is also what keeps the limits in place. If this app goes away, the helper puts them back by itself.
/// </summary>
public sealed class HelperLink : IDisposable
{
    public const string PipeName = "GoodnightPC.Helper";

    private readonly Func<string?> _wanted;
    private readonly Lock _gate = new();
    private readonly ManualResetEventSlim _stop = new();
    private string? _asked, _lastProblem;

    public double? Cpu { get; private set; }
    public static bool Installed
    {
        get { using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + PipeName); return key != null; }
    }

    /// <param name="wanted">The limits that should be in place now, or null for daytime settings.</param>
    public HelperLink(Func<string?> wanted)
    {
        _wanted = wanted;
        new Thread(() => { do CheckIn(); while (!_stop.Wait(3000)); }) { IsBackground = true, Name = "Helper" }.Start();
    }

    private void CheckIn()
    {
        try
        {
            if (!Installed) { Cpu = null; return; }
            Apply();
            _lastProblem = null;
        }
        catch (Exception e)
        {
            Cpu = null;
            if (_lastProblem != e.Message) Log.Write("helper: " + (_lastProblem = e.Message));
        }
    }

    /// <summary>Makes the helper's limits match what is wanted. Also used by the two buttons, which want to know if it failed.</summary>
    public void Apply()
    {
        lock (_gate)
        {
            var (cpu, limited) = ReadStatus(Ask("status"));
            Cpu = cpu;
            var want = _wanted();
            if (want == null) { if (limited) Ask("restore"); }
            else if (!limited || want != _asked) Ask(want);
            _asked = want;
        }
    }

    /// <returns>False when this PC has no memory lights the helper knows.</returns>
    public bool Ram(Light light) { lock (_gate) return Ask(light.Moving ? "ram on" : light.IsDark ? "ram off" : "ram " + light.Hex) != "ok none"; }

    public static (double? Cpu, bool Limited) ReadStatus(string reply)
    {
        var parts = reply.Split(' ');
        if (parts is not ["ok", _, "normal" or "limited"]) throw new IOException("the helper gave a strange answer");
        return (double.TryParse(parts[1], CultureInfo.InvariantCulture, out var t) ? t : null, parts[2] == "limited");
    }

    private static string Ask(string request)
    {
        using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var slow = new CancellationTokenSource(4000);
        try
        {
            pipe.Connect(1500);
            pipe.WriteAsync(Encoding.ASCII.GetBytes(request), slow.Token).AsTask().GetAwaiter().GetResult();
            var buffer = new byte[256];
            var read = pipe.ReadAsync(buffer, slow.Token).AsTask().GetAwaiter().GetResult();
            var reply = Encoding.ASCII.GetString(buffer, 0, read);
            return reply.StartsWith("ok") ? reply : throw new IOException(reply.Length > 6 ? reply[6..] : "the helper didn't answer");
        }
        catch (Exception e) when (e is TimeoutException or OperationCanceledException) { throw new IOException("the helper didn't answer"); }
    }

    public void Dispose()
    {
        _stop.Set();
        try { if (Installed) lock (_gate) Ask("restore"); } catch (IOException) { /* it restores by itself after 90 seconds */ }
    }
}
