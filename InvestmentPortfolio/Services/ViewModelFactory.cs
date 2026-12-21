// Назначение: Создаёт ViewModel с необходимыми зависимостями.
using InvestmentPortfolio.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace InvestmentPortfolio.Services;

public class ViewModelFactory(IServiceProvider serviceProvider) : IViewModelFactory
{
    public T Create<T>() where T : ViewModelBase
    {
        return serviceProvider.GetRequiredService<T>();
    }
}
