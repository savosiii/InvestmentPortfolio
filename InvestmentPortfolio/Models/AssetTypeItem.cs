namespace InvestmentPortfolio.Models;

public record AssetTypeItem(AssetType Value, string Name)
{
    public override string ToString() => Name;
}

public record TransactionTypeItem(TransactionType Value, string Name)
{
    public override string ToString() => Name;
}
