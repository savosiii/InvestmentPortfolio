// Назначение: Проверяет учётные данные и выполняет вход пользователя.
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.Services;

public class AuthenticationService(
    InvestmentDbContext context,
    UserSession session) : IAuthenticationService
{
    public ServiceResult Login(string username, string password)
    {
        var normalizedUsername = Normalize(username);
        if (string.IsNullOrEmpty(normalizedUsername) || string.IsNullOrEmpty(password))
        {
            return ServiceResult.Error("Введите имя пользователя и пароль.");
        }

        var user = context.Users.SingleOrDefault(item => item.NormalizedUsername == normalizedUsername);
        if (user is null || !PasswordHasher.Verify(password, user.PasswordHash, user.PasswordSalt))
        {
            return ServiceResult.Error("Неверное имя пользователя или пароль.");
        }

        if (user.IsBlocked)
        {
            return ServiceResult.Error("Аккаунт заблокирован администратором.");
        }

        session.SignIn(user);
        return ServiceResult.Ok($"Добро пожаловать, {user.Username}!");
    }

    public ServiceResult Register(string username, string password, string confirmation)
    {
        var trimmedUsername = username.Trim();
        var validationError = ValidateCredentials(trimmedUsername, password);
        if (validationError is not null)
        {
            return ServiceResult.Error(validationError);
        }

        if (password != confirmation)
        {
            return ServiceResult.Error("Пароли не совпадают.");
        }

        // Нормализованное имя позволяет считать разные регистры одним логином.
        var normalizedUsername = Normalize(trimmedUsername);
        if (context.Users.Any(user => user.NormalizedUsername == normalizedUsername))
        {
            return ServiceResult.Error("Пользователь с таким именем уже зарегистрирован.");
        }

        var (hash, salt) = PasswordHasher.HashPassword(password);
        var user = new User
        {
            Username = trimmedUsername,
            NormalizedUsername = normalizedUsername,
            PasswordHash = hash,
            PasswordSalt = salt,
            CreatedAt = DateTime.Now
        };

        context.Users.Add(user);
        try
        {
            context.SaveChanges();
        }
        catch (DbUpdateException)
        {
            context.Entry(user).State = EntityState.Detached;
            return ServiceResult.Error("Не удалось создать пользователя. Возможно, это имя уже занято.");
        }

        session.SignIn(user);
        return ServiceResult.Ok("Регистрация завершена.");
    }

    public ServiceResult ChangePassword(string currentPassword, string newPassword, string confirmation)
    {
        if (session.CurrentUser is null)
        {
            return ServiceResult.Error("Необходимо войти в аккаунт.");
        }

        var user = context.Users.SingleOrDefault(item => item.Id == session.CurrentUser.Id);
        if (user is null || !PasswordHasher.Verify(currentPassword, user.PasswordHash, user.PasswordSalt))
        {
            return ServiceResult.Error("Текущий пароль указан неверно.");
        }

        var validationError = ValidateCredentials(user.Username, newPassword);
        if (validationError is not null)
        {
            return ServiceResult.Error(validationError);
        }

        if (newPassword != confirmation)
        {
            return ServiceResult.Error("Новые пароли не совпадают.");
        }

        if (currentPassword == newPassword)
        {
            return ServiceResult.Error("Новый пароль должен отличаться от текущего.");
        }

        var (hash, salt) = PasswordHasher.HashPassword(newPassword);
        user.PasswordHash = hash;
        user.PasswordSalt = salt;
        try
        {
            context.SaveChanges();
            return ServiceResult.Ok("Пароль успешно изменён.");
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            return ServiceResult.Error("Не удалось изменить пароль. Повторите попытку.");
        }
    }

    public static string? ValidateCredentials(string username, string password)
    {
        if (username.Length < 3 || username.Length > 30)
        {
            return "Имя пользователя должно содержать от 3 до 30 символов.";
        }

        if (username.Any(character => !char.IsLetterOrDigit(character) && character != '_'))
        {
            return "В имени пользователя допустимы только буквы, цифры и знак подчёркивания.";
        }

        return ValidatePassword(password);
    }

    public static string? ValidatePassword(string password)
    {
        if (password.Length < 6)
        {
            return "Пароль должен содержать не менее 6 символов.";
        }

        if (password.Length > 128)
        {
            return "Пароль не должен превышать 128 символов.";
        }

        return null;
    }

    private static string Normalize(string username) => username.Trim().ToUpperInvariant();
}
