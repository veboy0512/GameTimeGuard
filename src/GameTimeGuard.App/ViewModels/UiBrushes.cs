using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace GameTimeGuard.App.ViewModels;

internal static class UiBrushes
{
    public static readonly Brush Accent = Freeze("#5B5BD6");
    public static readonly Brush AccentSoft = Freeze("#EEEEFF");
    public static readonly Brush Green = Freeze("#10B981");
    public static readonly Brush GreenSoft = Freeze("#E8F9F2");
    public static readonly Brush Amber = Freeze("#F59E0B");
    public static readonly Brush AmberSoft = Freeze("#FFF7E6");
    public static readonly Brush Red = Freeze("#EF4444");
    public static readonly Brush RedSoft = Freeze("#FEECEC");
    public static readonly Brush Gray = Freeze("#94A3B8");
    public static readonly Brush LightIndigo = Freeze("#C7D2FE");
    public static readonly Brush Transparent = Brushes.Transparent;

    private static Brush Freeze(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
