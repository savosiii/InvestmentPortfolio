using System.Globalization;

namespace InvestmentPortfolio.Services;

public static class DecimalInput
{
    public static bool TryParse(string? value, out decimal result)
    {
        var normalized = value?.Trim()
            .Replace(" ", string.Empty)
            .Replace("\u00A0", string.Empty)
            .Replace("\u202F", string.Empty) ?? string.Empty;

        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.GetCultureInfo("ru-RU"), out result)
            || decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out result);
    }
}
