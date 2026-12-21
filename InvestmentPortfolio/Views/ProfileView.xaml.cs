// Назначение: Содержит логику взаимодействия экрана «ProfileView.xaml» с интерфейсом.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using InvestmentPortfolio.ViewModels;

namespace InvestmentPortfolio.Views;

public partial class ProfileView : UserControl
{
    public ProfileView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ProfileViewModel oldViewModel)
        {
            oldViewModel.PasswordsClearRequested -= OnPasswordsClearRequested;
        }

        if (e.NewValue is ProfileViewModel viewModel)
        {
            viewModel.PasswordsClearRequested += OnPasswordsClearRequested;
        }
    }

    private void OnPasswordsClearRequested(object? sender, System.EventArgs e)
    {
        CurrentPasswordBox.Clear();
        NewPasswordBox.Clear();
        ConfirmationBox.Clear();
    }

    private void OnCurrentPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is ProfileViewModel viewModel)
        {
            viewModel.CurrentPassword = CurrentPasswordBox.Password;
        }
    }

    private void OnNewPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is ProfileViewModel viewModel)
        {
            viewModel.NewPassword = NewPasswordBox.Password;
        }
    }

    private void OnConfirmationChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is ProfileViewModel viewModel)
        {
            viewModel.Confirmation = ConfirmationBox.Password;
        }
    }

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is ProfileViewModel viewModel
            && viewModel.ChangePasswordCommand.CanExecute(null))
        {
            viewModel.ChangePasswordCommand.Execute(null);
            e.Handled = true;
        }
    }
}
