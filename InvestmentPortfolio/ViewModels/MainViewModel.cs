using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Services;

namespace InvestmentPortfolio.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IViewModelFactory _viewModelFactory;
    private readonly IThemeService _themeService;
    private ViewModelBase _currentViewModel = null!;

    public MainViewModel(IViewModelFactory viewModelFactory, IThemeService themeService)
    {
        _viewModelFactory = viewModelFactory;
        _themeService = themeService;

        ShowDashboardCommand = new RelayCommand(() => Navigate<DashboardViewModel>());
        ShowAssetsCommand = new RelayCommand(() => Navigate<AssetsViewModel>());
        ShowTransactionsCommand = new RelayCommand(() => Navigate<TransactionsViewModel>());
        ToggleThemeCommand = new RelayCommand(ToggleTheme);

        Navigate<DashboardViewModel>();
    }

    public ViewModelBase CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public bool IsDashboardActive => CurrentViewModel is DashboardViewModel;

    public bool IsAssetsActive => CurrentViewModel is AssetsViewModel;

    public bool IsTransactionsActive => CurrentViewModel is TransactionsViewModel;

    public string ThemeButtonText => _themeService.IsDarkTheme ? "Светлая тема" : "Тёмная тема";

    public ICommand ShowDashboardCommand { get; }

    public ICommand ShowAssetsCommand { get; }

    public ICommand ShowTransactionsCommand { get; }

    public ICommand ToggleThemeCommand { get; }

    private void Navigate<T>() where T : ViewModelBase
    {
        CurrentViewModel?.Dispose();
        CurrentViewModel = _viewModelFactory.Create<T>();
        OnPropertyChanged(nameof(IsDashboardActive));
        OnPropertyChanged(nameof(IsAssetsActive));
        OnPropertyChanged(nameof(IsTransactionsActive));
    }

    private void ToggleTheme()
    {
        _themeService.SetTheme(!_themeService.IsDarkTheme);
        OnPropertyChanged(nameof(ThemeButtonText));
    }

    public override void Dispose()
    {
        CurrentViewModel.Dispose();
        base.Dispose();
    }
}
