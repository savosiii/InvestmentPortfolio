// Назначение: Содержит настройки и метаданные «DashboardViewModelTests».
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using InvestmentPortfolio.ViewModels;
using Xunit;

namespace InvestmentPortfolio.Tests;

public class DashboardViewModelTests
{
    [Fact]
    public void TargetEdits_CanBeSaved()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var user = AuthenticationServiceTests.CreateUser("alice");
        var asset = new Asset { Ticker = "SBER", Name = "Сбербанк", CurrentPrice = 100 };
        context.Users.Add(user);
        context.Assets.Add(asset);
        context.Transactions.Add(new InvestmentTransaction
        {
            User = user,
            Asset = asset,
            Type = TransactionType.Buy,
            Quantity = 10,
            Price = 90,
            Date = DateTime.Today
        });
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(user);
        using var viewModel = new DashboardViewModel(context, new DashboardDialogStub(), session);
        viewModel.Positions.Single().TargetAllocationPercent = 100;

        Assert.Equal(100, viewModel.Positions.Single().TargetAllocationPercent);
        Assert.True(viewModel.HasUnsavedTargetChanges);
        viewModel.SaveTargetsCommand.Execute(null);
        Assert.Equal(100, context.PortfolioTargets.Single().TargetAllocationPercent);
        Assert.False(viewModel.HasUnsavedTargetChanges);
    }

    [Fact]
    public void Refresh_WithUnsavedTargets_AsksForConfirmation()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var user = AuthenticationServiceTests.CreateUser("alice");
        var asset = new Asset { Ticker = "SBER", Name = "Сбербанк", CurrentPrice = 100 };
        context.Users.Add(user);
        context.Assets.Add(asset);
        context.Transactions.Add(new InvestmentTransaction
        {
            User = user,
            Asset = asset,
            Type = TransactionType.Buy,
            Quantity = 1,
            Price = 100,
            Date = DateTime.Today
        });
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(user);
        var dialog = new DashboardDialogStub();
        using var viewModel = new DashboardViewModel(context, dialog, session);
        viewModel.Positions.Single().TargetAllocationPercent = 100;

        viewModel.RefreshCommand.Execute(null);
        Assert.Equal(100, viewModel.Positions.Single().TargetAllocationPercent);
        Assert.Equal(1, dialog.Confirmations);

        dialog.Confirmation = true;
        viewModel.RefreshCommand.Execute(null);
        Assert.Equal(0, viewModel.Positions.Single().TargetAllocationPercent);
        Assert.False(viewModel.HasUnsavedTargetChanges);
    }

    private sealed class DashboardDialogStub : IDialogService
    {
        public bool Confirmation { get; set; }

        public int Confirmations { get; private set; }

        public void ShowError(string message)
        {
        }

        public void ShowInformation(string message)
        {
        }

        public bool Confirm(string message, string title)
        {
            Confirmations++;
            return Confirmation;
        }
    }
}
