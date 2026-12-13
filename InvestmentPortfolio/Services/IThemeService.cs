namespace InvestmentPortfolio.Services;

public interface IThemeService
{
    bool IsDarkTheme { get; }

    event EventHandler? ThemeChanged;

    void SetTheme(bool isDarkTheme);
}
