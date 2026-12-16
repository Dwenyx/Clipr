using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WpfApp = System.Windows.Application;

namespace Clipr.UI;

/// <summary>
/// Palette + styles. Every brush is created once and shared by the whole UI; changing the theme
/// only changes (and animates) their colors, so windows update live without being rebuilt.
/// </summary>
public static class Theme
{
    public sealed record AccentOption(string Name, string Hex);
    /// <summary>Tint = the hue the theme leans to; it also colors the soft glow behind the pages.</summary>
    public sealed record ThemeOption(string Name, string Bg, string Surface, string Surface2, string Surface3, string Line, string SubText, string Hint);

    public static readonly AccentOption[] Accents =
    {
        new("Rouge", "#EF4444"), new("Ambre", "#F59E0B"), new("Vert", "#22C55E"), new("Cyan", "#06B6D4"),
        new("Bleu", "#3B82F6"), new("Indigo", "#6366F1"), new("Violet", "#8B5CF6"), new("Rose", "#EC4899"),
        new("Blanc", "#EDEDF2"),
    };

    public static readonly ThemeOption[] Themes =
    {
        new("Noir",     "#060607", "#0F0F12", "#18181D", "#25252C", "#1C1C22", "#8D8D9B", "Noir profond, neutre."),
        new("Graphite", "#141519", "#1D1E24", "#272830", "#363741", "#2B2C34", "#9294A0", "Gris doux, moins contrasté."),
        new("Minuit",   "#060A16", "#0D1426", "#152039", "#213152", "#1A2643", "#8A94AE", "Bleu nuit."),
        new("Prune",    "#0D0715", "#170F25", "#221737", "#33244F", "#291C40", "#9A8EAE", "Violet sombre."),
        new("Forêt",    "#050F0B", "#0B1A14", "#13271F", "#1E3B2F", "#183026", "#88A094", "Vert profond."),
        new("Bordeaux", "#120609", "#1D0C12", "#2A131B", "#3E1E29", "#321720", "#A88E95", "Rouge sombre."),
    };

    public const string DefaultAccent = "#EF4444";
    public const string RecHex = "#FF3B4E";

    /// <summary>Raised after the palette changed (for colors that live in effects, not brushes).</summary>
    public static event Action? Changed;

    private static readonly Dictionary<string, SolidColorBrush> Shared = new();
    private static readonly Dictionary<object, ColorBox> Boxes = new();

    /// <summary>
    /// Application resources freeze what is put in them, and a frozen brush can't change color.
    /// A brush whose Color is data-bound can't be frozen, so each shared brush is bound to one of these.
    /// </summary>
    private sealed class ColorBox : System.ComponentModel.INotifyPropertyChanged
    {
        private Color _value;
        public Color Value { get => _value; set { _value = value; PropertyChanged?.Invoke(this, new(nameof(Value))); } }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    }

    private static void Bind(DependencyObject target, DependencyProperty prop, Color c)
    {
        var box = new ColorBox { Value = c };
        Boxes[target] = box;
        System.Windows.Data.BindingOperations.SetBinding(target, prop, new System.Windows.Data.Binding(nameof(ColorBox.Value)) { Source = box, Mode = System.Windows.Data.BindingMode.OneWay });
    }
    private static RadialGradientBrush? _glow;
    private static bool _stylesLoaded;

    public static ThemeOption Current { get; private set; } = Themes[0];
    public static Color AccentColor { get; private set; }

    /// <summary>Sets the palette. animate = colors glide to the new values (live theme change).</summary>
    public static void Apply(Settings s, bool animate = false)
    {
        var res = WpfApp.Current.Resources;
        var t = Themes.FirstOrDefault(x => x.Name == s.Theme) ?? Themes[0];
        Current = t;
        Color accent = Parse(s.AccentHex, DefaultAccent);
        AccentColor = accent;

        // surfaces get a hint of the accent so each combination feels a little more colored
        Color Tinted(string hex, double k) => Lerp(Parse(hex), accent, k);
        var palette = new Dictionary<string, Color>
        {
            ["Bg"] = Tinted(t.Bg, 0.015),
            ["Surface"] = Tinted(t.Surface, 0.03),
            ["Surface2"] = Tinted(t.Surface2, 0.04),
            ["Surface3"] = Tinted(t.Surface3, 0.05),
            ["Line"] = Tinted(t.Line, 0.04),
            ["Accent"] = accent,
            ["AccentHover"] = Lerp(accent, Colors.White, 0.18),
            ["AccentSoft"] = Color.FromArgb(0x30, accent.R, accent.G, accent.B),
            ["OnAccent"] = Luminance(accent) > 0.6 ? Parse("#0A0A0C") : Colors.White,
            ["Green"] = Parse("#34D399"),
            ["Rec"] = Parse(RecHex),
            ["Text"] = Parse("#F4F4F7"),
            ["SubText"] = Parse(t.SubText),
        };

        animate &= Ui.AnimationsEnabled;
        foreach (var (key, c) in palette)
        {
            res[key + "Color"] = c;
            if (!Shared.TryGetValue(key, out var brush))
            {
                brush = new SolidColorBrush(c);
                Bind(brush, SolidColorBrush.ColorProperty, c);
                Shared[key] = brush;
                res[key] = brush;
            }
            else if (brush.IsFrozen)
            {
                // something froze it anyway: swap in a fresh brush, DynamicResource users follow
                brush = new SolidColorBrush(c);
                Bind(brush, SolidColorBrush.ColorProperty, c);
                Shared[key] = brush;
                res[key] = brush;
            }
            else Glide(brush, c, animate);
        }

        // soft accent glow in the corner of the main window
        if (_glow == null)
        {
            _glow = new RadialGradientBrush { GradientOrigin = new Point(0.5, 0.5) };
            var a = new GradientStop(Colors.Transparent, 0);
            var b = new GradientStop(Colors.Transparent, 1);
            Bind(a, GradientStop.ColorProperty, Colors.Transparent);
            Bind(b, GradientStop.ColorProperty, Colors.Transparent);
            _glow.GradientStops.Add(a);
            _glow.GradientStops.Add(b);
            res["AccentGlow"] = _glow;
        }
        GlideStop(_glow.GradientStops[0], Color.FromArgb(0x2A, accent.R, accent.G, accent.B), animate);
        GlideStop(_glow.GradientStops[1], Color.FromArgb(0x00, accent.R, accent.G, accent.B), animate);

        if (!_stylesLoaded)
        {
            res["UiFont"] = new FontFamily("Segoe UI Variable Text, Segoe UI");
            res["DisplayFont"] = new FontFamily("Segoe UI Variable Display, Segoe UI");
            // Styles reference the shared brushes above, so they only need to be loaded once.
            res.MergedDictionaries.Add((ResourceDictionary)WpfApp.LoadComponent(new Uri("/Clipr;component/UI/Styles.xaml", UriKind.Relative)));
            _stylesLoaded = true;
        }
        Changed?.Invoke();
    }

    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseInOut };

    private static void Glide(SolidColorBrush b, Color to, bool animate) => GlideColor(b, SolidColorBrush.ColorProperty, to, animate);

    private static void GlideStop(GradientStop g, Color to, bool animate) => GlideColor(g, GradientStop.ColorProperty, to, animate);

    /// <summary>Sets the bound color; optionally animates from the old one. Never throws (worst case: no animation).</summary>
    private static void GlideColor(Animatable target, DependencyProperty prop, Color to, bool animate)
    {
        try
        {
            if (target.IsFrozen) return;
            var from = (Color)target.GetValue(prop);
            target.BeginAnimation(prop, null);
            if (Boxes.TryGetValue(target, out var box)) box.Value = to;
            else target.SetValue(prop, to);
            if (animate && from != to)
                target.BeginAnimation(prop, new ColorAnimation(from, to, TimeSpan.FromMilliseconds(420)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop });
        }
        catch (Exception ex) { Log.Write("Theme color: " + ex.Message); }
    }

    public static Color Parse(string? hex, string fallback = "#000000")
    {
        try { return (Color)ColorConverter.ConvertFromString(hex ?? fallback); }
        catch { return (Color)ColorConverter.ConvertFromString(fallback); }
    }

    public static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
}
