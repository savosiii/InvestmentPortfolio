// Назначение: Определяет операции управления учётными записями.
namespace InvestmentPortfolio.Services;

public interface IUserManagementService
{
    ServiceResult CreateUser(string username, string password);

    ServiceResult SetBlocked(int userId, bool isBlocked);

    ServiceResult ResetPassword(int userId, string newPassword);

    ServiceResult DeleteUser(int userId);
}
