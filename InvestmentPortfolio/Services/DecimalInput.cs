// Назначение: Разбирает и проверяет денежные значения, введённые пользователем.
using System.Globalization;

namespace InvestmentPortfolio.Services;

public static class DecimalInput
{
    public const int MaxScale = 6;
    public const decimal MaxAmount = 999_999_999_999.999999m;

    public static bool TryParse(string? value, out decimal result)
    {
        // Пользователь может вставить число с пробелами-разделителями и вводить запятую или точку.
        var normalized = value?.Trim()
            .Replace(" ", string.Empty)
            .Replace("\u00A0", string.Empty)
            .Replace("\u202F", string.Empty) ?? string.Empty;

        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.GetCultureInfo("ru-RU"), out result)
            || decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out result);
    }

    public static bool TryParsePositive(string? value, out decimal result)
    {
        if (!TryParse(value, out result) || !IsValidPositiveAmount(result))
        {
            result = 0;
            return false;
        }

        return true;
    }

    public static bool TryParseNonNegative(string? value, out decimal result)
    {
        if (!TryParse(value, out result) || !IsValidAmount(result))
        {
            result = 0;
            return false;
        }

        return true;
    }

    public static bool IsValidPositiveAmount(decimal value) => value > 0 && IsValidAmount(value);

    private static bool IsValidAmount(decimal value) =>
        value >= 0
        && value <= MaxAmount
        && decimal.Round(value, MaxScale) == value;
}
