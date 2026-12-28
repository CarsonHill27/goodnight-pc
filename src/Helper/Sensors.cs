namespace Goodnight.Helper;

public static class Sensors
{
    public const int Unusable = 9;

    /// <summary>Which reading best stands for the whole CPU, lowest first. AMD and Intel name theirs differently.</summary>
    public static int Rank(string name)
    {
        bool Has(string part) => name.Contains(part, StringComparison.OrdinalIgnoreCase);
        return Has("Distance") ? Unusable // degrees left until it is too hot, so it runs backwards
            : Has("Tctl") ? 0 : Has("Package") ? 1 : Has("Core Max") ? 2 : Has("Tdie") ? 3 : Has("Core") ? 4 : 5;
    }
}
