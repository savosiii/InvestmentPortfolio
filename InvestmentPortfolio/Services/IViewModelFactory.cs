// Назначение: Определяет создание ViewModel приложения.
using InvestmentPortfolio.ViewModels;

namespace InvestmentPortfolio.Services;

public interface IViewModelFactory
{
    T Create<T>() where T : ViewModelBase;
}
