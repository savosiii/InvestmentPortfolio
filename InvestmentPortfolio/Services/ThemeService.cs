using System.Windows;
using System.Windows.Media;

namespace InvestmentPortfolio.Services;

public class ThemeService : IThemeService
{
    private static readonly IReadOnlyDictionary<string, string> LightPalette = new Dictionary<string, string>
    {
        ["AccentBrush"] = "#35675B",
        ["TextBrush"] = "#252A28",
        ["MutedBrush"] = "#68716D",
        ["BorderBrush"] = "#D5DAD7",
        ["WindowBackgroundBrush"] = "#F3F5F4",
        ["PanelBackgroundBrush"] = "#FFFFFF",
        ["ControlBorderBrush"] = "#C5CDC8",
        ["SecondaryBackgroundBrush"] = "#F5F6F5",
        ["ButtonBackgroundBrush"] = "#35675B",
        ["DangerBrush"] = "#9B3D3D",
        ["DangerBorderBrush"] = "#D8BCBC",
        ["GridLineBrush"] = "#E8EBE9",
        ["AlternateRowBrush"] = "#F8F9F8",
        ["HeaderBackgroundBrush"] = "#F0F2F1",
        ["SelectionBrush"] = "#DDE8E3",
        ["ProfitBrush"] = "#2F7D50",
        ["LossBrush"] = "#B54A4A"
    };

    private static readonly IReadOnlyDictionary<string, string> DarkPalette = new Dictionary<string, string>
    {
        ["AccentBrush"] = "#8FC4B0",
        ["TextBrush"] = "#E3E8E5",
        ["MutedBrush"] = "#A0AAA5",
        ["BorderBrush"] = "#3B4541",
        ["WindowBackgroundBrush"] = "#161B19",
        ["PanelBackgroundBrush"] = "#202724",
        ["ControlBorderBrush"] = "#4A5651",
        ["SecondaryBackgroundBrush"] = "#2A322F",
        ["ButtonBackgroundBrush"] = "#497765",
        ["DangerBrush"] = "#E09A9A",
        ["DangerBorderBrush"] = "#704B4B",
        ["GridLineBrush"] = "#323B37",
        ["AlternateRowBrush"] = "#242C29",
        ["HeaderBackgroundBrush"] = "#29312E",
        ["SelectionBrush"] = "#354D44",
        ["ProfitBrush"] = "#78C89B",
        ["LossBrush"] = "#E08A8A"
    };

    public bool IsDarkTheme { get; private set; }

    public event EventHandler? ThemeChanged;

    public void SetTheme(bool isDarkTheme)
    {
        if (IsDarkTheme == isDarkTheme)
        {
            return;
        }

        var palette = isDarkTheme ? DarkPalette : LightPalette;
        foreach (var item in palette)
        {
            var color = (Color)ColorConverter.ConvertFromString(item.Value)!;
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            Application.Current.Resources[item.Key] = brush;
        }

        IsDarkTheme = isDarkTheme;
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }
}
