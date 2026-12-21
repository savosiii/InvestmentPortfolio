// Назначение: Описывает модель данных «PortfolioTarget» приложения.
namespace InvestmentPortfolio.Models;

public class PortfolioTarget
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public int AssetId { get; set; }

    public Asset Asset { get; set; } = null!;

    public decimal TargetAllocationPercent { get; set; }
}
