using System.Windows;
using System.Windows.Media;
using WpfApp = System.Windows.Application;

namespace Clipr.UI;

/// <summary>Palette + styles. Applied before any window is built, and again when the user changes colors.</summary>
public static class Theme
{
    public sealed record AccentOption(string Name, string Hex);
    public sealed record ThemeOption(string Name, string Bg, string Surface, string Surface2, string Surface3, string Line);

    public static readonly AccentOption[] Accents =
    {
        new("Violet", "#8B5CF6"), new("Indigo", "#6366F1"), new("Bleu", "#3B82F6"), new("Cyan", "#06B6D4"),
        new("Vert", "#22C55E"), new("Ambre", "#F59E0B"), new("Rose", "#EC4899"), new("Rouge", "#EF4444"),
        new("Blanc", "#EDEDF2"),
    };

    public static readonly ThemeOption[] Themes =
    {
        new("Noir", "#050507", "#0E0E12", "#17171D", "#24242C", "#1A1A21"),
        new("Graphite", "#121216", "#1A1A20", "#23232B", "#31313B", "#26262E"),
        new("Minuit", "#080A12", "#10131D", "#181C2A", "#252A3C", "#1B2030"),
    };

    public const string DefaultAccent = "#8B5CF6";
    public const string RecHex = "#FF3B4E";

    private static ResourceDictionary? _styles;

    public static void Apply(Settings s)
    {
        var res = WpfApp.Current.Resources;
        var t = Themes.FirstOrDefault(x => x.Name == s.Theme) ?? Themes[0];
        Color accent = Parse(s.AccentHex, DefaultAccent);

        Set(res, "Bg", Parse(t.Bg));
        Set(res, "Surface", Parse(t.Surface));
        Set(res, "Surface2", Parse(t.Surface2));
        Set(res, "Surface3", Parse(t.Surface3));
        Set(res, "Accent", accent);
        Set(res, "AccentHover", Lerp(accent, Colors.White, 0.18));
        Set(res, "Green", Parse("#34D399"));
        Set(res, "Rec", Parse(RecHex));
        res["Line"] = Frozen(Parse(t.Line));
        res["Text"] = Frozen(Parse("#F4F4F7"));
        res["SubText"] = Frozen(Parse("#8D8D9B"));
        res["AccentSoft"] = Frozen(Color.FromArgb(0x30, accent.R, accent.G, accent.B));
        res["OnAccent"] = Frozen(Luminance(accent) > 0.6 ? Parse("#0A0A0C") : Colors.White);
        res["UiFont"] = new FontFamily("Segoe UI Variable Text, Segoe UI");
        res["DisplayFont"] = new FontFamily("Segoe UI Variable Display, Segoe UI");

        // Styles resolve StaticResource at load time: reload them so they pick the new palette.
        if (_styles != null) res.MergedDictionaries.Remove(_styles);
        _styles = (ResourceDictionary)WpfApp.LoadComponent(new Uri("/Clipr;component/UI/Styles.xaml", UriKind.Relative));
        res.MergedDictionaries.Add(_styles);
    }

    private static void Set(ResourceDictionary res, string name, Color c)
    {
        res[name + "Color"] = c;
        res[name] = Frozen(c);
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Color Parse(string? hex, string fallback = "#000000")
    {
        try { return (Color)ColorConverter.ConvertFromString(hex ?? fallback); }
        catch { return (Color)ColorConverter.ConvertFromString(fallback); }
    }

    private static Color Lerp(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
}
