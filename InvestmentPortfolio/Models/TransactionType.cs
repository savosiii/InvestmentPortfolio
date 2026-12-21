// Назначение: Описывает модель данных «TransactionType» приложения.
namespace InvestmentPortfolio.Models;

public enum TransactionType
{
    Buy,
    Sell
}

public static class TransactionTypeExtensions
{
    public static string ToDisplayName(this TransactionType type) => type switch
    {
        TransactionType.Buy => "Покупка",
        TransactionType.Sell => "Продажа",
        _ => type.ToString()
    };
}
