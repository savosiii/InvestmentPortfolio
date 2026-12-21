// Назначение: Подготавливает данные и команды для экрана «Main».
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Services;

namespace InvestmentPortfolio.ViewModels;

public class MainViewModel : ViewModelBase
{
    private readonly IViewModelFactory _viewModelFactory;
    private readonly UserSession _session;
    private ViewModelBase? _currentViewModel;
    private LoginViewModel? _loginViewModel;
    private bool _isAuthenticated;

    public MainViewModel(IViewModelFactory viewModelFactory, UserSession session)
    {
        _viewModelFactory = viewModelFactory;
        _session = session;

        ShowDashboardCommand = new RelayCommand(() => Navigate<DashboardViewModel>());
        ShowAssetsCommand = new RelayCommand(() => Navigate<AssetsViewModel>());
        ShowTransactionsCommand = new RelayCommand(() => Navigate<TransactionsViewModel>());
        ShowTradingCommand = new RelayCommand(() => Navigate<TradingViewModel>());
        ShowProfileCommand = new RelayCommand(() => Navigate<ProfileViewModel>());
        ShowAdministrationCommand = new RelayCommand(() =>
        {
            if (IsAdministrator)
            {
                Navigate<AdminViewModel>();
            }
        });
        LogoutCommand = new RelayCommand(ShowLogin);

        ShowLogin();
    }

    public ViewModelBase? CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public LoginViewModel? LoginViewModel
    {
        get => _loginViewModel;
        private set => SetProperty(ref _loginViewModel, value);
    }

    public bool IsAuthenticated
    {
        get => _isAuthenticated;
        private set => SetProperty(ref _isAuthenticated, value);
    }

    public bool IsDashboardActive => CurrentViewModel is DashboardViewModel;

    public bool IsAssetsActive => CurrentViewModel is AssetsViewModel;

    public bool IsTransactionsActive => CurrentViewModel is TransactionsViewModel;

    public bool IsTradingActive => CurrentViewModel is TradingViewModel;

    public bool IsProfileActive => CurrentViewModel is ProfileViewModel;

    public bool IsAdministrationActive => CurrentViewModel is AdminViewModel;

    public bool IsAdministrator => _session.CurrentUser?.IsAdministrator == true;

    public string CurrentUserCaption => _session.CurrentUser is null
        ? string.Empty
        : IsAdministrator
            ? $"{_session.CurrentUser.Username} · администратор"
            : _session.CurrentUser.Username;

    public ICommand ShowDashboardCommand { get; }

    public ICommand ShowAssetsCommand { get; }

    public ICommand ShowTransactionsCommand { get; }

    public ICommand ShowTradingCommand { get; }

    public ICommand ShowProfileCommand { get; }

    public ICommand ShowAdministrationCommand { get; }

    public ICommand LogoutCommand { get; }

    private void Navigate<T>() where T : ViewModelBase
    {
        if (!_session.IsAuthenticated)
        {
            return;
        }

        // При смене экрана освобождаем его контекст БД, прежде чем создавать следующий.
        CurrentViewModel?.Dispose();
        CurrentViewModel = _viewModelFactory.Create<T>();
        NotifyNavigationChanged();
    }

    private void ShowLogin()
    {
        CurrentViewModel?.Dispose();
        CurrentViewModel = null;
        LoginViewModel?.Dispose();
        _session.SignOut();
        IsAuthenticated = false;
        var loginViewModel = _viewModelFactory.Create<LoginViewModel>();
        loginViewModel.LoginSucceeded += OnLoginSucceeded;
        LoginViewModel = loginViewModel;
        NotifyNavigationChanged();
    }

    private void NotifyNavigationChanged()
    {
        OnPropertyChanged(nameof(IsDashboardActive));
        OnPropertyChanged(nameof(IsAssetsActive));
        OnPropertyChanged(nameof(IsTransactionsActive));
        OnPropertyChanged(nameof(IsTradingActive));
        OnPropertyChanged(nameof(IsProfileActive));
        OnPropertyChanged(nameof(IsAdministrationActive));
    }

    private void OnLoginSucceeded(object? sender, EventArgs e)
    {
        IsAuthenticated = true;
        OnPropertyChanged(nameof(IsAdministrator));
        OnPropertyChanged(nameof(CurrentUserCaption));
        LoginViewModel?.Dispose();
        LoginViewModel = null;
        Navigate<DashboardViewModel>();
    }

    public override void Dispose()
    {
        CurrentViewModel?.Dispose();
        LoginViewModel?.Dispose();
        base.Dispose();
    }
}
