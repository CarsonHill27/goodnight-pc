using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Goodnight.Hardware;

namespace Goodnight;

/// <summary>
/// Plain black over screens that can't be switched off, like laptop screens and many TVs. Clicks go straight through it,
/// so programs that work the mouse carry on underneath. Use it on the window's thread.
/// </summary>
public static class Cover
{
    private static readonly List<Window> Open = [];

    public static void Show(IEnumerable<ScreenArea> areas)
    {
        Remove();
        foreach (var area in areas)
        {
            var window = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
                AllowsTransparency = true, Background = Brushes.Black, Title = "Goodnight PC screen cover", IsHitTestVisible = false,
            };
            var handle = new WindowInteropHelper(window).EnsureHandle();
            // See-through to the mouse, never in front of the keyboard, and not in Alt+Tab.
            SetWindowLongPtr(handle, -20, GetWindowLongPtr(handle, -20) | 0x20 | 0x08000000 | 0x80);
            window.Show();
            for (var i = 0; i < 2; i++) // the first move can change its scale
                SetWindowPos(handle, -1, area.Left, area.Top, area.Right - area.Left, area.Bottom - area.Top, 0x0010);
            Open.Add(window);
        }
    }

    public static void Remove()
    {
        foreach (var window in Open) window.Close();
        Open.Clear();
    }

    [DllImport("user32.dll")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
}
