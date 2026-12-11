using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Services;

namespace InvestmentPortfolio.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IViewModelFactory _viewModelFactory;
    private ViewModelBase _currentViewModel = null!;

    public MainViewModel(IViewModelFactory viewModelFactory)
    {
        _viewModelFactory = viewModelFactory;

        ShowDashboardCommand = new RelayCommand(() => Navigate<DashboardViewModel>());
        ShowAssetsCommand = new RelayCommand(() => Navigate<AssetsViewModel>());
        ShowTransactionsCommand = new RelayCommand(() => Navigate<TransactionsViewModel>());

        Navigate<DashboardViewModel>();
    }

    public ViewModelBase CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public ICommand ShowDashboardCommand { get; }

    public ICommand ShowAssetsCommand { get; }

    public ICommand ShowTransactionsCommand { get; }

    private void Navigate<T>() where T : ViewModelBase
    {
        CurrentViewModel?.Dispose();
        CurrentViewModel = _viewModelFactory.Create<T>();
    }

    public override void Dispose()
    {
        CurrentViewModel.Dispose();
        base.Dispose();
    }
}
