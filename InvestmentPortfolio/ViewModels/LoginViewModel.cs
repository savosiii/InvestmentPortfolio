// Назначение: Подготавливает данные и команды для экрана «Login».
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Services;

namespace InvestmentPortfolio.ViewModels;

public class LoginViewModel : ViewModelBase
{
    private readonly IAuthenticationService _authenticationService;
    private string _username = string.Empty;
    private string _password = string.Empty;
    private string _confirmation = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isRegistrationMode;

    public LoginViewModel(IAuthenticationService authenticationService)
    {
        _authenticationService = authenticationService;
        SubmitCommand = new RelayCommand(Submit);
        SwitchModeCommand = new RelayCommand(SwitchMode);
    }

    public event EventHandler? LoginSucceeded;

    public event EventHandler? PasswordsClearRequested;

    public override string Title => IsRegistrationMode ? "Регистрация" : "Вход в систему";

    public ICommand SubmitCommand { get; }

    public ICommand SwitchModeCommand { get; }

    public string Username
    {
        get => _username;
        set => SetProperty(ref _username, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public string Confirmation
    {
        get => _confirmation;
        set => SetProperty(ref _confirmation, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsRegistrationMode
    {
        get => _isRegistrationMode;
        private set
        {
            if (SetProperty(ref _isRegistrationMode, value))
            {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(SubmitButtonText));
                OnPropertyChanged(nameof(SwitchModeButtonText));
                OnPropertyChanged(nameof(ModeDescription));
            }
        }
    }

    public string SubmitButtonText => IsRegistrationMode ? "Зарегистрироваться" : "Войти";

    public string SwitchModeButtonText => IsRegistrationMode ? "У меня уже есть аккаунт" : "Создать аккаунт";

    public string ModeDescription => IsRegistrationMode
        ? "Придумайте имя пользователя и пароль."
        : "Введите данные своего аккаунта.";

    private void Submit()
    {
        var result = IsRegistrationMode
            ? _authenticationService.Register(Username, Password, Confirmation)
            : _authenticationService.Login(Username, Password);
        StatusMessage = result.Message;
        if (result.Success)
        {
            LoginSucceeded?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            ClearPasswords();
        }
    }

    private void SwitchMode()
    {
        IsRegistrationMode = !IsRegistrationMode;
        StatusMessage = string.Empty;
        ClearPasswords();
    }

    private void ClearPasswords()
    {
        Password = string.Empty;
        Confirmation = string.Empty;
        PasswordsClearRequested?.Invoke(this, EventArgs.Empty);
    }
}
