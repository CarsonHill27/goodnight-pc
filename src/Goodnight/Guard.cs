using System.Diagnostics;
using System.IO;
using Goodnight.Core;

namespace Goodnight;

/// <summary>
/// A second, tiny copy of this app that waits for the main one to end. If it didn't end on purpose, it starts it
/// again, because nothing else is looking after the fans.
/// </summary>
public static class Guard
{
    private static readonly string Clean = Path.Combine(Settings.Folder, "closed-on-purpose");

    public static void Start()
    {
        Unmark(Clean);
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--guard {Environment.ProcessId}") { UseShellExecute = false })?.Dispose();
    }

    /// <summary>On a new PC the folder isn't there yet, and deleting from a missing folder is an error.</summary>
    public static void Unmark(string mark)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(mark)!);
        System.IO.File.Delete(mark);
    }

    public static void MarkClean()
    {
        try { System.IO.File.WriteAllText(Clean, ""); } catch (IOException) { }
    }

    public static void Watch(int processId)
    {
        try { using var app = Process.GetProcessById(processId); app.WaitForExit(); }
        catch (ArgumentException) { /* already gone */ }
        if (System.IO.File.Exists(Clean)) return;
        Log.Write("the app ended unexpectedly, starting it again");
        Thread.Sleep(1500); // don't spin if it keeps failing
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--background") { UseShellExecute = false })?.Dispose();
    }
}
