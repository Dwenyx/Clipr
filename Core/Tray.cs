using System.Drawing;
using System.Windows.Forms;

namespace Clipr;

/// <summary>Notification-area icon with a small dark menu.</summary>
public sealed class Tray : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _save, _pause, _record;
    private readonly ClipService _svc;
    private readonly Icon _on, _off, _rec;

    public event Action? OpenRequested;
    public event Action? QuitRequested;

    public Tray(ClipService svc)
    {
        _svc = svc;
        _on = DrawLogo(Color.White, Color.White);
        _off = DrawLogo(Color.FromArgb(110, 110, 120), Color.FromArgb(110, 110, 120));
        _rec = DrawLogo(Color.White, Color.FromArgb(255, 59, 78));

        _save = new ToolStripMenuItem(Lang.T("Sauver un clip"), null, (_, _) => _svc.SaveClip());
        _record = new ToolStripMenuItem(Lang.T("Démarrer un enregistrement"), null, (_, _) => _svc.ToggleRecording());
        _pause = new ToolStripMenuItem(Lang.T("Mettre en pause"), null, (_, _) => _svc.SetPaused(_svc.State != CaptureState.Paused));
        var menu = new ContextMenuStrip
        {
            Renderer = new DarkRenderer(),
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 9.5f),
            Padding = new Padding(4),
        };
        menu.Items.Add(_save);
        menu.Items.Add(_record);
        _shot = (ToolStripMenuItem)menu.Items.Add(Lang.T("Capture d'écran"), null, (_, _) => _svc.TakeScreenshot());
        _open = (ToolStripMenuItem)menu.Items.Add(Lang.T("Ouvrir Clipr"), null, (_, _) => OpenRequested?.Invoke());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_pause);
        _quit = (ToolStripMenuItem)menu.Items.Add(Lang.T("Quitter"), null, (_, _) => QuitRequested?.Invoke());
        foreach (ToolStripItem i in menu.Items) { i.ForeColor = Color.FromArgb(235, 235, 240); i.Padding = new Padding(6, 4, 6, 4); }

        _icon = new NotifyIcon { Icon = _off, Text = "Clipr", ContextMenuStrip = menu, Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenRequested?.Invoke(); };
        _svc.StateChanged += Update;
        _svc.RecordingChanged += Update;
        Update();
    }

    private ToolStripMenuItem _shot = null!, _open = null!, _quit = null!;

    /// <summary>Texts again (language changed).</summary>
    public void Refresh()
    {
        _shot.Text = Lang.T("Capture d'écran");
        _open.Text = Lang.T("Ouvrir Clipr");
        _quit.Text = Lang.T("Quitter");
        Update();
    }

    private void Update()
    {
        bool rec = _svc.State == CaptureState.Recording;
        bool free = _svc.IsRecording;
        _icon.Icon = free ? _rec : rec ? _on : _off;
        string hk = Settings.HotkeyToText(_svc.Settings.Hotkey);
        string rk = Settings.HotkeyToText(_svc.Settings.RecordHotkey);
        string text = free ? Lang.F("Clipr · enregistrement en cours ({0} pour arrêter)", rk) : _svc.State switch
        {
            CaptureState.Recording => Lang.F("Clipr · {0} pour sauver", hk),
            CaptureState.Paused => Lang.T("Clipr · en pause"),
            CaptureState.Error => Lang.T("Clipr · problème de capture"),
            _ => "Clipr · " + _svc.StatusDetail,
        };
        _icon.Text = text.Length > 63 ? text[..63] : text;
        _save.Text = Lang.F("Sauver un clip    {0}", hk);
        _save.Enabled = rec && !free;
        _record.Text = (free ? Lang.T("Arrêter l'enregistrement") : Lang.T("Démarrer un enregistrement")) + $"    {rk}";
        _record.Enabled = rec && !_svc.IsFinishingRecording;
        _pause.Text = _svc.State == CaptureState.Paused ? Lang.T("Reprendre") : Lang.T("Mettre en pause");
    }

    /// <summary>The Clipr mark drawn live: black tile, open "C", center dot.</summary>
    private static Icon DrawLogo(Color arc, Color dot)
    {
        const int S = 64;
        using var bmp = new Bitmap(S, S);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                const int r = 14;
                path.AddArc(0, 0, r * 2, r * 2, 180, 90);
                path.AddArc(S - r * 2 - 1, 0, r * 2, r * 2, 270, 90);
                path.AddArc(S - r * 2 - 1, S - r * 2 - 1, r * 2, r * 2, 0, 90);
                path.AddArc(0, S - r * 2 - 1, r * 2, r * 2, 90, 90);
                path.CloseFigure();
                g.FillPath(Brushes.Black, path);
            }
            float c = S / 2f, R = S * 0.2475f, w = S * 0.105f;
            using (var pen = new Pen(arc, w) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                g.DrawArc(pen, c - R, c - R, R * 2, R * 2, 10, 290);
            float d = S * 0.095f;
            using var dotBrush = new SolidBrush(dot);
            g.FillEllipse(dotBrush, c - d, c - d, d * 2, d * 2);
        }
        using var small = new Bitmap(bmp, SystemInformation.SmallIconSize);
        return Icon.FromHandle(small.GetHicon());
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }

    private sealed class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = true; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Color.FromArgb(235, 235, 240) : Color.FromArgb(110, 110, 120);
            base.OnRenderItemText(e);
        }
    }

    private sealed class DarkColors : ProfessionalColorTable
    {
        private static readonly Color Bg = Color.FromArgb(23, 23, 28);
        private static readonly Color Hover = Color.FromArgb(42, 42, 52);
        public override Color ToolStripDropDownBackground => Bg;
        public override Color MenuBorder => Color.FromArgb(48, 48, 58);
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color SeparatorDark => Color.FromArgb(48, 48, 58);
        public override Color SeparatorLight => Bg;
        public override Color ImageMarginGradientBegin => Bg;
        public override Color ImageMarginGradientMiddle => Bg;
        public override Color ImageMarginGradientEnd => Bg;
    }
}
