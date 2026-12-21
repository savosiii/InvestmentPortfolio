// Назначение: Экспортирует историю операций в CSV-файл.
using System.Globalization;
using System.Text;
using InvestmentPortfolio.Models;

namespace InvestmentPortfolio.Services;

public static class TransactionCsvExporter
{
    public static string BuildCsv(IEnumerable<InvestmentTransaction> transactions)
    {
        var csv = new StringBuilder();
        csv.AppendLine("Дата;Тикер;Актив;Операция;Контрагент;Количество;Цена;Комиссия;Итого;Комментарий");
        foreach (var transaction in transactions)
        {
            var values = new[]
            {
                Escape(transaction.Date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)),
                EscapeText(transaction.Asset.Ticker),
                EscapeText(transaction.Asset.Name),
                EscapeText(transaction.TypeName),
                EscapeText(transaction.CounterpartyName),
                Escape(transaction.Quantity.ToString("0.######", CultureInfo.InvariantCulture)),
                Escape(transaction.Price.ToString("0.######", CultureInfo.InvariantCulture)),
                Escape(transaction.Commission.ToString("0.######", CultureInfo.InvariantCulture)),
                Escape(transaction.Total.ToString("0.######", CultureInfo.InvariantCulture)),
                EscapeText(transaction.Comment)
            };
            csv.AppendLine(string.Join(';', values));
        }

        return csv.ToString();
    }

    private static string EscapeText(string value)
    {
        var trimmed = value.TrimStart();
        // Экранируем формульные префиксы, чтобы текст из БД не запускался как формула в Excel.
        if (trimmed.Length > 0 && (trimmed[0] == '=' || trimmed[0] == '+' || trimmed[0] == '-' || trimmed[0] == '@'))
        {
            return Escape($"'{value}");
        }

        return Escape(value);
    }

    private static string Escape(string value)
    {
        // В CSV кавычки внутри поля удваиваются, а поле целиком заключается в кавычки.
        if (value.Contains(';') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }

        return value;
    }
}
