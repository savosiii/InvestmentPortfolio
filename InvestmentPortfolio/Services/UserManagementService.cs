// Назначение: Управляет пользователями и их учётными записями.
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.Services;

public class UserManagementService(InvestmentDbContext context, UserSession session) : IUserManagementService
{
    public ServiceResult CreateUser(string username, string password)
    {
        if (!IsAdministrator())
        {
            return ServiceResult.Error("Управление пользователями доступно только администратору.");
        }

        var trimmedUsername = username.Trim();
        var validationError = AuthenticationService.ValidateCredentials(trimmedUsername, password);
        if (validationError is not null)
        {
            return ServiceResult.Error(validationError);
        }

        var normalizedUsername = trimmedUsername.ToUpperInvariant();
        if (context.Users.Any(user => user.NormalizedUsername == normalizedUsername))
        {
            return ServiceResult.Error("Пользователь с таким именем уже существует.");
        }

        var (hash, salt) = PasswordHasher.HashPassword(password);
        context.Users.Add(new User
        {
            Username = trimmedUsername,
            NormalizedUsername = normalizedUsername,
            PasswordHash = hash,
            PasswordSalt = salt,
            CreatedAt = DateTime.Now
        });
        return SaveChanges(
            $"Пользователь {trimmedUsername} создан.",
            "Не удалось создать пользователя. Проверьте данные и повторите попытку.");
    }

    public ServiceResult SetBlocked(int userId, bool isBlocked)
    {
        if (!IsAdministrator())
        {
            return ServiceResult.Error("Управление пользователями доступно только администратору.");
        }

        var user = context.Users.SingleOrDefault(item => item.Id == userId);
        if (user is null)
        {
            return ServiceResult.Error("Пользователь не найден.");
        }

        if (user.IsAdministrator)
        {
            return ServiceResult.Error("Встроенного администратора нельзя заблокировать.");
        }

        if (user.IsBlocked == isBlocked)
        {
            return ServiceResult.Ok(isBlocked
                ? $"Пользователь {user.Username} уже заблокирован."
                : $"Пользователь {user.Username} уже активен.");
        }

        user.IsBlocked = isBlocked;
        if (isBlocked)
        {
            var activeOrders = context.ExchangeOrders.Where(order => order.UserId == userId
                && (order.Status == OrderStatus.Open || order.Status == OrderStatus.PartiallyFilled)).ToList();
            foreach (var order in activeOrders)
            {
                order.Status = OrderStatus.Cancelled;
            }
        }
        return SaveChanges(
            isBlocked
                ? $"Пользователь {user.Username} заблокирован."
                : $"Пользователь {user.Username} разблокирован.",
            "Не удалось изменить статус пользователя. Повторите попытку.");
    }

    public ServiceResult ResetPassword(int userId, string newPassword)
    {
        if (!IsAdministrator())
        {
            return ServiceResult.Error("Управление пользователями доступно только администратору.");
        }

        var validationError = AuthenticationService.ValidatePassword(newPassword);
        if (validationError is not null)
        {
            return ServiceResult.Error(validationError);
        }

        var user = context.Users.SingleOrDefault(item => item.Id == userId);
        if (user is null)
        {
            return ServiceResult.Error("Пользователь не найден.");
        }

        var (hash, salt) = PasswordHasher.HashPassword(newPassword);
        user.PasswordHash = hash;
        user.PasswordSalt = salt;
        return SaveChanges(
            $"Пароль пользователя {user.Username} изменён.",
            "Не удалось изменить пароль. Повторите попытку.");
    }

    public ServiceResult DeleteUser(int userId)
    {
        if (!IsAdministrator())
        {
            return ServiceResult.Error("Управление пользователями доступно только администратору.");
        }

        var user = context.Users.SingleOrDefault(item => item.Id == userId);
        if (user is null)
        {
            return ServiceResult.Error("Пользователь не найден.");
        }

        if (user.IsAdministrator)
        {
            return ServiceResult.Error("Встроенного администратора нельзя удалить.");
        }

        if (context.Transactions.Any(transaction => transaction.UserId == userId)
            || context.ExchangeOrders.Any(order => order.UserId == userId))
        {
            return ServiceResult.Error("Нельзя удалить пользователя с операциями или заявками. Заблокируйте его, чтобы сохранить историю портфелей и сделок.");
        }

        context.Users.Remove(user);
        return SaveChanges(
            $"Пользователь {user.Username} удалён.",
            "Не удалось удалить пользователя. Обновите список и повторите попытку.");
    }

    private ServiceResult SaveChanges(string successMessage, string errorMessage)
    {
        try
        {
            context.SaveChanges();
            return ServiceResult.Ok(successMessage);
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            return ServiceResult.Error(errorMessage);
        }
    }

    private bool IsAdministrator() => session.CurrentUser?.IsAdministrator == true;
}
