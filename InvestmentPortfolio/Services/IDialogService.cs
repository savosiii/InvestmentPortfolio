// Назначение: Определяет операции показа диалоговых окон.
namespace InvestmentPortfolio.Services;

public interface IDialogService
{
    void ShowError(string message);

    void ShowInformation(string message);

    bool Confirm(string message, string title);
}
