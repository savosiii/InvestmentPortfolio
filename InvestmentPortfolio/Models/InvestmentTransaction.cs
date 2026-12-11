namespace InvestmentPortfolio.Models;

public class InvestmentTransaction
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    public Asset Asset { get; set; } = null!;

    public TransactionType Type { get; set; }

    public DateTime Date { get; set; }

    public decimal Quantity { get; set; }

    public decimal Price { get; set; }

    public decimal Commission { get; set; }

    public string TypeName => Type.ToDisplayName();

    public decimal Total => Type == TransactionType.Buy
        ? Quantity * Price + Commission
        : Quantity * Price - Commission;
}
