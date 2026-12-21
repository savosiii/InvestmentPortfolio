// Назначение: Определяет комиссию биржи и правила резерва средств по заявкам.
namespace InvestmentPortfolio.Models;

public static class ExchangeRules
{
    public const decimal CommissionRate = 0.0005m;

    public static decimal CalculateCommission(decimal value) =>
        decimal.Round(value * CommissionRate, 2, MidpointRounding.AwayFromZero);

    public static decimal GetReservedCash(ExchangeOrder order)
    {
        if (order.Side != OrderSide.Buy || order.Type != OrderType.Limit || !order.IsActive)
        {
            return 0;
        }

        var remainingValue = order.RemainingQuantity * order.LimitPrice!.Value;
        // Комиссия заявки округляется от всего оборота, поэтому резервируем только ещё не оплаченную часть.
        var remainingCommission = CalculateCommission(order.ExecutedValue + remainingValue) - order.CommissionPaid;
        return remainingValue + remainingCommission;
    }
}
