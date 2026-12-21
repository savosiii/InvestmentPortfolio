// Назначение: Подготавливает данные и команды для экрана «Profile».
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Services;

namespace InvestmentPortfolio.ViewModels;

public class ProfileViewModel : ViewModelBase
{
    private readonly IAuthenticationService _authenticationService;
    private string _currentPassword = string.Empty;
    private string _newPassword = string.Empty;
    private string _confirmation = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isStatusError;

    public ProfileViewModel(IAuthenticationService authenticationService, UserSession session)
    {
        _authenticationService = authenticationService;
        Username = session.CurrentUser?.Username ?? string.Empty;
        ChangePasswordCommand = new RelayCommand(ChangePassword);
    }

    public override string Title => "Профиль";

    public event EventHandler? PasswordsClearRequested;

    public string Username { get; }

    public ICommand ChangePasswordCommand { get; }

    public string CurrentPassword
    {
        get => _currentPassword;
        set => SetProperty(ref _currentPassword, value);
    }

    public string NewPassword
    {
        get => _newPassword;
        set => SetProperty(ref _newPassword, value);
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

    public bool IsStatusError
    {
        get => _isStatusError;
        private set => SetProperty(ref _isStatusError, value);
    }

    private void ChangePassword()
    {
        var result = _authenticationService.ChangePassword(CurrentPassword, NewPassword, Confirmation);
        StatusMessage = result.Message;
        IsStatusError = !result.Success;
        if (result.Success)
        {
            CurrentPassword = string.Empty;
            NewPassword = string.Empty;
            Confirmation = string.Empty;
            PasswordsClearRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
