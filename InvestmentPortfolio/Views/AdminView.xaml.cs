// Назначение: Содержит логику взаимодействия экрана «AdminView.xaml» с интерфейсом.
using System.Windows;
using System.Windows.Controls;
using InvestmentPortfolio.ViewModels;

namespace InvestmentPortfolio.Views;

public partial class AdminView : UserControl
{
    public AdminView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is AdminViewModel oldViewModel)
        {
            oldViewModel.PasswordClearRequested -= OnPasswordClearRequested;
        }

        if (e.NewValue is AdminViewModel viewModel)
        {
            viewModel.PasswordClearRequested += OnPasswordClearRequested;
        }
    }

    private void OnPasswordClearRequested(object? sender, System.EventArgs e)
    {
        PasswordBox.Clear();
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AdminViewModel viewModel)
        {
            viewModel.NewPassword = PasswordBox.Password;
        }
    }
}
