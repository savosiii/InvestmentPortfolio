// Назначение: Описывает модель данных «User» приложения.
namespace InvestmentPortfolio.Models;

public class User
{
    public int Id { get; set; }

    public string Username { get; set; } = string.Empty;

    public string NormalizedUsername { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public string PasswordSalt { get; set; } = string.Empty;

    public bool IsAdministrator { get; set; }

    public bool IsBlocked { get; set; }

    public DateTime CreatedAt { get; set; }

    public decimal CashBalance { get; set; } = 1_000_000m;

    public string RoleName => IsAdministrator ? "Администратор" : "Пользователь";

    public string StatusName => IsBlocked ? "Заблокирован" : "Активен";

    public List<InvestmentTransaction> Transactions { get; set; } = [];
}
