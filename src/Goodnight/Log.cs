using System.IO;
using Goodnight.Core;

namespace Goodnight;

public static class Log
{
    private static readonly Lock Gate = new();
    private static readonly string File = Path.Combine(Settings.Folder, "goodnight.log");

    public static void Write(string message)
    {
        lock (Gate)
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                if (new FileInfo(File) is { Exists: true, Length: > 1_000_000 }) System.IO.File.Move(File, File + ".old", true);
                System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
            }
            catch (IOException) { }
    }
}
