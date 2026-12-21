// Назначение: Хранит сведения о текущем вошедшем пользователе.
using InvestmentPortfolio.Models;

namespace InvestmentPortfolio.Services;

public class UserSession
{
    public User? CurrentUser { get; private set; }

    public bool IsAuthenticated => CurrentUser is not null;

    public void SignIn(User user)
    {
        CurrentUser = new User
        {
            Id = user.Id,
            Username = user.Username,
            NormalizedUsername = user.NormalizedUsername,
            IsAdministrator = user.IsAdministrator,
            IsBlocked = user.IsBlocked,
            CreatedAt = user.CreatedAt
        };
    }

    public void SignOut()
    {
        CurrentUser = null;
    }
}
