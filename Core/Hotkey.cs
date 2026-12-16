using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Clipr;

/// <summary>System-wide hotkey (works while a game has focus).</summary>
public sealed class Hotkey : NativeWindow, IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private readonly HashSet<int> _registered = new();

    /// <summary>Raised with the id given to Register.</summary>
    public event Action<int>? Pressed;

    public Hotkey() => CreateHandle(new CreateParams());

    public bool Register(int id, Keys keys)
    {
        Unregister(id);
        uint mods = 0x4000; // MOD_NOREPEAT
        if (keys.HasFlag(Keys.Alt)) mods |= 0x1;
        if (keys.HasFlag(Keys.Control)) mods |= 0x2;
        if (keys.HasFlag(Keys.Shift)) mods |= 0x4;
        uint vk = (uint)(keys & Keys.KeyCode);
        bool ok = vk != 0 && RegisterHotKey(Handle, id, mods, vk);
        if (ok) _registered.Add(id);
        return ok;
    }

    public void Unregister(int id)
    {
        if (_registered.Remove(id)) UnregisterHotKey(Handle, id);
    }

    public void UnregisterAll()
    {
        foreach (var id in _registered.ToList()) Unregister(id);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY) Pressed?.Invoke((int)m.WParam);
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        UnregisterAll();
        DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
