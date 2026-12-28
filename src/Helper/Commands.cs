namespace Goodnight.Helper;

/// <summary>The whole list of things the helper will do for anyone who asks.</summary>
public sealed class Commands(Limits limits, Func<double?> cpu, Func<Ram> ram)
{
    /// <summary>A sensor problem must never stop the limits from being put back.</summary>
    private double? Temperature() { try { return cpu(); } catch (Exception) { return null; } }

    private string Memory(Func<Ram, string> act) => ram() is { Present: true } memory ? "ok " + act(memory) : "ok none";
    private string Memory(Action<Ram> act) => Memory(r => { act(r); return ""; }).TrimEnd();

    public string Answer(string? request)
    {
        try
        {
            limits.Heard();
            switch (request?.Split(' '))
            {
                case ["status"]:
                    return $"ok {(Temperature() is { } t ? t.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "-")} {(limits.Active ? "limited" : "normal")}";
                case ["limit", var watts, "boost" or "noboost"] when int.TryParse(watts, out var w):
                    limits.Lower(w, request.EndsWith(" noboost"));
                    return "ok";
                case ["limit", "auto", "boost" or "noboost"]:
                    limits.Lower(null, request.EndsWith(" noboost"));
                    return "ok";
                case ["ram"]:
                    return Memory(r => r.Describe());
                case ["ram", "off"]:
                    return Memory(r => r.Paint(0, 0, 0));
                case ["ram", { Length: 6 } hex] when hex.All(char.IsAsciiHexDigit):
                    var colour = Convert.FromHexString(hex);
                    return Memory(r => r.Paint(colour[0], colour[1], colour[2]));
                case ["ram", "on"]:
                    return Memory(r => r.On());
                case ["restore"]:
                    limits.Restore();
                    return "ok";
                default:
                    return "error unknown request";
            }
        }
        catch (Exception e) { return "error " + e.Message.ReplaceLineEndings(" "); }
    }
}
