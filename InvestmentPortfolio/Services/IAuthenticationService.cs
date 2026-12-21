// Назначение: Определяет операции аутентификации пользователя.
namespace InvestmentPortfolio.Services;

public interface IAuthenticationService
{
    ServiceResult Login(string username, string password);

    ServiceResult Register(string username, string password, string confirmation);

    ServiceResult ChangePassword(string currentPassword, string newPassword, string confirmation);
}
