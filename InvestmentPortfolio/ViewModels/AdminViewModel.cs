// Назначение: Подготавливает данные и команды для экрана «Admin».
using System.Collections.ObjectModel;
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.ViewModels;

public class AdminViewModel : ViewModelBase
{
    private readonly InvestmentDbContext _context;
    private readonly IDialogService _dialogService;
    private readonly IUserManagementService _userManagementService;
    private User? _selectedUser;
    private string _newUsername = string.Empty;
    private string _newPassword = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isStatusError;

    public AdminViewModel(
        InvestmentDbContext context,
        IDialogService dialogService,
        IUserManagementService userManagementService)
    {
        _context = context;
        _dialogService = dialogService;
        _userManagementService = userManagementService;
        CreateUserCommand = new RelayCommand(CreateUser);
        ToggleBlockCommand = new RelayCommand(ToggleBlock, () => SelectedUser is not null && !SelectedUser.IsAdministrator);
        ResetPasswordCommand = new RelayCommand(ResetPassword, () => SelectedUser is not null);
        DeleteUserCommand = new RelayCommand(DeleteUser, () => SelectedUser is not null && !SelectedUser.IsAdministrator);
        RefreshCommand = new RelayCommand(LoadUsers);
        LoadUsers();
    }

    public override string Title => "Управление пользователями";

    public event EventHandler? PasswordClearRequested;

    public ObservableCollection<User> Users { get; } = [];

    public ICommand CreateUserCommand { get; }

    public ICommand ToggleBlockCommand { get; }

    public ICommand ResetPasswordCommand { get; }

    public ICommand DeleteUserCommand { get; }

    public ICommand RefreshCommand { get; }

    public User? SelectedUser
    {
        get => _selectedUser;
        set
        {
            if (SetProperty(ref _selectedUser, value))
            {
                OnPropertyChanged(nameof(SelectedUserName));
                OnPropertyChanged(nameof(BlockButtonText));
            }
        }
    }

    public string SelectedUserName => SelectedUser?.Username ?? "Пользователь не выбран";

    public string BlockButtonText => SelectedUser?.IsBlocked == true ? "Разблокировать" : "Заблокировать";

    public string NewUsername
    {
        get => _newUsername;
        set => SetProperty(ref _newUsername, value);
    }

    public string NewPassword
    {
        get => _newPassword;
        set => SetProperty(ref _newPassword, value);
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

    private void LoadUsers()
    {
        var selectedUserId = SelectedUser?.Id;
        _context.ChangeTracker.Clear();
        Users.Clear();
        foreach (var user in _context.Users.AsNoTracking()
                     .OrderByDescending(user => user.IsAdministrator)
                     .ThenBy(user => user.Username)
                     .ToList())
        {
            Users.Add(user);
        }

        SelectedUser = Users.FirstOrDefault(user => user.Id == selectedUserId);
    }

    private void CreateUser()
    {
        var result = _userManagementService.CreateUser(NewUsername, NewPassword);
        ShowResult(result);
        if (result.Success)
        {
            NewUsername = string.Empty;
            ClearPassword();
            LoadUsers();
        }
    }

    private void ToggleBlock()
    {
        if (SelectedUser is null)
        {
            _dialogService.ShowError("Выберите пользователя в списке.");
            return;
        }

        var result = _userManagementService.SetBlocked(SelectedUser.Id, !SelectedUser.IsBlocked);
        ShowResult(result);
        if (result.Success)
        {
            LoadUsers();
        }
    }

    private void ResetPassword()
    {
        if (SelectedUser is null)
        {
            _dialogService.ShowError("Выберите пользователя в списке.");
            return;
        }

        var result = _userManagementService.ResetPassword(SelectedUser.Id, NewPassword);
        ShowResult(result);
        if (result.Success)
        {
            ClearPassword();
        }
    }

    private void DeleteUser()
    {
        if (SelectedUser is null)
        {
            _dialogService.ShowError("Выберите пользователя в списке.");
            return;
        }

        if (SelectedUser.IsAdministrator)
        {
            _dialogService.ShowError("Встроенного администратора нельзя удалить.");
            return;
        }

        if (!_dialogService.Confirm($"Удалить пользователя {SelectedUser.Username}?", "Удаление пользователя"))
        {
            return;
        }

        var result = _userManagementService.DeleteUser(SelectedUser.Id);
        ShowResult(result);
        if (result.Success)
        {
            SelectedUser = null;
            LoadUsers();
        }
    }

    private void ShowResult(ServiceResult result)
    {
        StatusMessage = result.Message;
        IsStatusError = !result.Success;
        if (!result.Success)
        {
            _dialogService.ShowError(result.Message);
        }
    }

    private void ClearPassword()
    {
        NewPassword = string.Empty;
        PasswordClearRequested?.Invoke(this, EventArgs.Empty);
    }

    public override void Dispose()
    {
        _context.Dispose();
        base.Dispose();
    }
}
