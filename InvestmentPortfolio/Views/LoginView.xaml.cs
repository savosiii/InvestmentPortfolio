// Назначение: Содержит логику взаимодействия экрана «LoginView.xaml» с интерфейсом.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using InvestmentPortfolio.ViewModels;

namespace InvestmentPortfolio.Views;

public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is LoginViewModel oldViewModel)
        {
            oldViewModel.PasswordsClearRequested -= OnPasswordsClearRequested;
        }

        if (e.NewValue is LoginViewModel viewModel)
        {
            viewModel.PasswordsClearRequested += OnPasswordsClearRequested;
        }
    }

    private void OnPasswordsClearRequested(object? sender, System.EventArgs e)
    {
        PasswordBox.Clear();
        ConfirmationBox.Clear();
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.Password = PasswordBox.Password;
        }
    }

    private void OnConfirmationChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.Confirmation = ConfirmationBox.Password;
        }
    }

    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is LoginViewModel viewModel && viewModel.SubmitCommand.CanExecute(null))
        {
            viewModel.SubmitCommand.Execute(null);
            e.Handled = true;
        }
    }
}
