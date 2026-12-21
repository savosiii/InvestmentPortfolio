// Назначение: Описывает модель данных «InvestmentTransaction» приложения.
namespace InvestmentPortfolio.Models;

public class InvestmentTransaction
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    public Asset Asset { get; set; } = null!;

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public int? CounterpartyUserId { get; set; }

    public User? CounterpartyUser { get; set; }

    public Guid? TradeGroupId { get; set; }

    public int? OrderId { get; set; }

    public ExchangeOrder? Order { get; set; }

    public string CounterpartyName => CounterpartyUser?.Username ?? string.Empty;

    public TransactionType Type { get; set; }

    public DateTime Date { get; set; }

    public decimal Quantity { get; set; }

    public decimal Price { get; set; }

    public decimal Commission { get; set; }

    public string Comment { get; set; } = string.Empty;

    public string TypeName => Type.ToDisplayName();

    public decimal Volume => Quantity * Price;

    public decimal Total => Type == TransactionType.Buy
        ? Quantity * Price + Commission
        : Quantity * Price - Commission;
}
