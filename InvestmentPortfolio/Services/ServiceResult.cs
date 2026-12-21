// Назначение: Представляет результат выполнения операции сервиса.
namespace InvestmentPortfolio.Services;

public record ServiceResult(bool Success, string Message)
{
    public static ServiceResult Ok(string message) => new(true, message);

    public static ServiceResult Error(string message) => new(false, message);
}
