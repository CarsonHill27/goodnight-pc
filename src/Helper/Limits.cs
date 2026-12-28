namespace Goodnight.Helper;

/// <summary>The machine settings this helper may change. Faked in tests.</summary>
public interface IMachine
{
    /// <summary>These three are 0 when the graphics card's limit can't be changed.</summary>
    int GpuWatts { get; set; }
    int GpuDefaultWatts { get; }
    int GpuLeastWatts { get; }
    int BoostMode { get; set; }
    /// <summary>What to put back, kept on disk so a crash or power cut can't lose it.</summary>
    string? Saved { get; set; }
}

/// <summary>
/// Lowers power limits, never raises them past what was there. They only last while the app keeps in touch:
/// if it goes quiet the daytime settings come back by themselves.
/// </summary>
public sealed class Limits(IMachine machine, TimeProvider clock)
{
    /// <summary>What "auto" means, as a share of what the card normally may use.</summary>
    public const double Share = 0.7;
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(90);

    private DateTimeOffset _heard = clock.GetUtcNow();
    private readonly Lock _gate = new();

    public bool Active => machine.Saved != null;

    /// <summary>After a crash or restart, limits may still be in place with nobody asking for them.</summary>
    public void Recover() { lock (_gate) Restore(); }

    public void Heard() { lock (_gate) _heard = clock.GetUtcNow(); }

    public void ExpireIfQuiet()
    {
        lock (_gate) if (Active && clock.GetUtcNow() - _heard > Lease) Restore();
    }

    /// <summary>Never under half of normal, whatever the card itself would accept.</summary>
    private int Lowest => Math.Max(machine.GpuLeastWatts, machine.GpuDefaultWatts / 2);

    /// <param name="asked">0 leaves the graphics card alone, null picks a limit that suits it.</param>
    public void Lower(int? asked, bool boostOff)
    {
        lock (_gate)
        {
            var normal = machine.GpuDefaultWatts;
            var gpuWatts = normal == 0 ? 0 : asked ?? Math.Max(Lowest, (int)(normal * Share));
            if (gpuWatts != 0 && (gpuWatts < Lowest || gpuWatts > normal))
                throw new ArgumentException($"the graphics card limit must be {Lowest} to {normal} W");
            Restore(); // start from the daytime settings, so changing a choice never stacks
            _heard = clock.GetUtcNow();
            var (watts, boost) = (machine.GpuWatts, machine.BoostMode);
            machine.Saved = $"{watts} {boost}";
            if (gpuWatts != 0 && gpuWatts < watts) machine.GpuWatts = gpuWatts;
            if (boostOff) machine.BoostMode = 0;
        }
    }

    public void Restore()
    {
        lock (_gate)
        {
            if (machine.Saved is not { } saved) return;
            var parts = saved.Split(' ');
            if (parts.Length == 2 && int.TryParse(parts[0], out var watts) && int.TryParse(parts[1], out var boost))
            {
                if (watts > 0 && watts >= machine.GpuLeastWatts && machine.GpuWatts != watts) machine.GpuWatts = watts;
                if (boost is >= 0 and <= 6 && machine.BoostMode != boost) machine.BoostMode = boost;
            }
            machine.Saved = null;
        }
    }
}
