// Назначение: Показывает диалоговые окна приложения.
using System.Windows;

namespace InvestmentPortfolio.Services;

public class DialogService : IDialogService
{
    public void ShowError(string message)
    {
        MessageBox.Show(message, "Проверьте данные", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    public void ShowInformation(string message)
    {
        MessageBox.Show(message, "Учёт инвестиций", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public bool Confirm(string message, string title)
    {
        return MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question)
            == MessageBoxResult.Yes;
    }
}
