// Назначение: Содержит настройки и метаданные «OperationsEnhancementTests».
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using InvestmentPortfolio.ViewModels;
using Xunit;

namespace InvestmentPortfolio.Tests;

public class OperationsEnhancementTests
{
    [Fact]
    public void SearchText_FiltersByComment()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var user = AuthenticationServiceTests.CreateUser("alice");
        var asset = new Asset { Ticker = "SBER", Name = "Сбербанк", CurrentPrice = 100 };
        context.Users.Add(user);
        context.Assets.Add(asset);
        context.Transactions.AddRange(
            CreateTransaction(user, asset, TransactionType.Buy, 5, "через брокера"),
            CreateTransaction(user, asset, TransactionType.Buy, 2, "другая покупка"));
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(user);
        using var viewModel = new TransactionsViewModel(context, new DialogServiceStub(), session);

        viewModel.SearchText = "брокера";

        var transaction = Assert.Single(viewModel.Transactions);
        Assert.Equal("через брокера", transaction.Comment);
        Assert.Equal("Показано 1 из 2", viewModel.VisibleOperationsSummary);
    }

    [Fact]
    public void DeletePurchase_ThatWouldMakeBalanceNegative_IsRejected()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var user = AuthenticationServiceTests.CreateUser("alice");
        var asset = new Asset { Ticker = "SBER", Name = "Сбербанк", CurrentPrice = 100 };
        context.Users.Add(user);
        context.Assets.Add(asset);
        context.Transactions.AddRange(
            CreateTransaction(user, asset, TransactionType.Buy, 2),
            CreateTransaction(user, asset, TransactionType.Sell, 1));
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(user);
        var dialog = new DialogServiceStub();
        using var viewModel = new TransactionsViewModel(context, dialog, session);
        viewModel.SelectedTransaction = viewModel.Transactions.Single(
            transaction => transaction.Type == TransactionType.Buy);

        viewModel.DeleteTransactionCommand.Execute(null);

        Assert.Equal(2, context.Transactions.Count());
        Assert.Single(dialog.Errors);
    }

    [Fact]
    public void DeleteSale_RecalculatesBalanceAndRemovesOperation()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var user = AuthenticationServiceTests.CreateUser("alice");
        var asset = new Asset { Ticker = "SBER", Name = "Сбербанк", CurrentPrice = 100 };
        context.Users.Add(user);
        context.Assets.Add(asset);
        context.Transactions.AddRange(
            CreateTransaction(user, asset, TransactionType.Buy, 2),
            CreateTransaction(user, asset, TransactionType.Sell, 1));
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(user);
        var dialog = new DialogServiceStub { Confirmation = true };
        using var viewModel = new TransactionsViewModel(context, dialog, session);
        viewModel.SelectedTransaction = viewModel.Transactions.Single(
            transaction => transaction.Type == TransactionType.Sell);

        viewModel.DeleteTransactionCommand.Execute(null);

        Assert.Single(context.Transactions);
        Assert.Single(viewModel.Transactions);
    }

    [Fact]
    public void CsvExporter_EscapesSpecialCharactersAndIncludesOperationData()
    {
        var transaction = new InvestmentTransaction
        {
            Asset = new Asset { Ticker = "SBER", Name = "Сбербанк" },
            Type = TransactionType.Buy,
            Quantity = 2,
            Price = 100,
            Commission = 1,
            Date = new DateTime(2026, 12, 15),
            Comment = "note;\"line\"\nnext"
        };

        var csv = TransactionCsvExporter.BuildCsv([transaction]);

        Assert.StartsWith("Дата;Тикер;Актив;Операция", csv);
        Assert.Contains("15.12.2026;SBER;Сбербанк;Покупка", csv);
        Assert.Contains("201", csv);
        Assert.Contains("\"note;\"\"line\"\"\nnext\"", csv);
    }

    [Fact]
    public void PortfolioPosition_TargetWeight_ComputesDeviationAndRebalanceAmount()
    {
        var position = new PortfolioPosition
        {
            AssetId = 1,
            Ticker = "SBER",
            Name = "Сбербанк",
            MarketValue = 600,
            AllocationPercent = 60,
            PortfolioValue = 1000,
            TargetAllocationPercent = 50
        };

        Assert.Equal(10, position.DeviationPercent);
        Assert.Equal(500, position.TargetMarketValue);
        Assert.Equal(-100, position.RebalanceAmount);
        Assert.Equal("—", position.RebalanceDisplay);
        position.TargetsConfigured = true;
        Assert.NotEqual("—", position.RebalanceDisplay);
        Assert.NotEqual("—", position.DeviationDisplay);
    }

    [Fact]
    public void EditPurchase_ThatWouldMakeBalanceNegative_IsRejected()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var user = AuthenticationServiceTests.CreateUser("alice");
        var asset = new Asset { Ticker = "SBER", Name = "Сбербанк", CurrentPrice = 100 };
        context.Users.Add(user);
        context.Assets.Add(asset);
        context.Transactions.AddRange(
            CreateTransaction(user, asset, TransactionType.Buy, 2),
            CreateTransaction(user, asset, TransactionType.Sell, 1));
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(user);
        var dialog = new DialogServiceStub();
        using var viewModel = new TransactionsViewModel(context, dialog, session);
        viewModel.SelectedTransaction = viewModel.Transactions.Single(
            transaction => transaction.Type == TransactionType.Buy);
        viewModel.QuantityText = "0.5";

        viewModel.SaveTransactionCommand.Execute(null);

        Assert.Equal(2, context.Transactions.Single(
            transaction => transaction.Type == TransactionType.Buy).Quantity);
        Assert.Single(dialog.Errors);
    }

    [Fact]
    public void MovePurchase_ToAnotherAsset_ProtectsBalanceOfOriginalAsset()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var user = AuthenticationServiceTests.CreateUser("alice");
        var firstAsset = new Asset { Ticker = "AAA", Name = "Первый", CurrentPrice = 100 };
        var secondAsset = new Asset { Ticker = "BBB", Name = "Второй", CurrentPrice = 100 };
        context.Users.Add(user);
        context.Assets.AddRange(firstAsset, secondAsset);
        context.Transactions.AddRange(
            CreateTransaction(user, firstAsset, TransactionType.Buy, 2),
            CreateTransaction(user, firstAsset, TransactionType.Sell, 1));
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(user);
        var dialog = new DialogServiceStub();
        using var viewModel = new TransactionsViewModel(context, dialog, session);
        viewModel.SelectedTransaction = viewModel.Transactions.Single(
            transaction => transaction.Type == TransactionType.Buy);
        viewModel.SelectedAsset = viewModel.Assets.Single(asset => asset.Id == secondAsset.Id);

        viewModel.SaveTransactionCommand.Execute(null);

        Assert.Equal(firstAsset.Id, context.Transactions.Single(
            transaction => transaction.Type == TransactionType.Buy).AssetId);
        Assert.Single(dialog.Errors);
    }

    [Fact]
    public void InvalidDateRange_ShowsMessageAndCanBeReset()
    {
        using var connection = AuthenticationServiceTests.CreateOpenConnection();
        var context = AuthenticationServiceTests.CreateContext(connection);
        context.Database.EnsureCreated();
        var user = AuthenticationServiceTests.CreateUser("alice");
        var asset = new Asset { Ticker = "SBER", Name = "Сбербанк", CurrentPrice = 100 };
        context.Users.Add(user);
        context.Assets.Add(asset);
        context.Transactions.AddRange(
            CreateTransaction(user, asset, TransactionType.Buy, 2),
            CreateTransaction(user, asset, TransactionType.Sell, 1));
        context.SaveChanges();
        var session = new UserSession();
        session.SignIn(user);
        using var viewModel = new TransactionsViewModel(context, new DialogServiceStub(), session);

        viewModel.DateFrom = DateTime.Today;
        viewModel.DateTo = DateTime.Today.AddDays(-1);

        Assert.Empty(viewModel.Transactions);
        Assert.NotEmpty(viewModel.FilterStatusMessage);
        viewModel.ResetFiltersCommand.Execute(null);
        Assert.Equal(2, viewModel.Transactions.Count);
        Assert.Empty(viewModel.FilterStatusMessage);
    }

    [Fact]
    public void CsvExporter_PrefixesFormulaLikeText()
    {
        var transaction = new InvestmentTransaction
        {
            Asset = new Asset { Ticker = "+TICKER", Name = "=2+2" },
            Type = TransactionType.Buy,
            Quantity = 1,
            Price = 100,
            Date = DateTime.Today,
            Comment = "@command"
        };

        var csv = TransactionCsvExporter.BuildCsv([transaction]);

        Assert.Contains("'+TICKER;'=2+2", csv);
        Assert.Contains("'@command", csv);
    }

    [Fact]
    public void DecimalInput_AcceptsNonBreakingSpaces()
    {
        Assert.True(DecimalInput.TryParse("1\u00A0234,5", out var result));
        Assert.Equal(1234.5m, result);
    }

    [Theory]
    [InlineData("0.000001", true)]
    [InlineData("42", true)]
    [InlineData("999999999999.999999", true)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("1.0000001", false)]
    [InlineData("1000000000000", false)]
    public void DecimalInput_TryParsePositive_ValidatesRangeAndScale(string raw, bool expected)
    {
        Assert.Equal(expected, DecimalInput.TryParsePositive(raw, out _));
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("10.25", true)]
    [InlineData("-0.01", false)]
    [InlineData("10.1234567", false)]
    public void DecimalInput_TryParseNonNegative_ValidatesRangeAndScale(string raw, bool expected)
    {
        Assert.Equal(expected, DecimalInput.TryParseNonNegative(raw, out _));
    }

    private static InvestmentTransaction CreateTransaction(
        User user,
        Asset asset,
        TransactionType type,
        decimal quantity,
        string comment = "") => new()
    {
        User = user,
        Asset = asset,
        Type = type,
        Quantity = quantity,
        Price = 100,
        Date = DateTime.Today,
        Comment = comment
    };

    private sealed class DialogServiceStub : IDialogService
    {
        public bool Confirmation { get; set; }

        public List<string> Errors { get; } = [];

        public void ShowError(string message) => Errors.Add(message);

        public void ShowInformation(string message)
        {
        }

        public bool Confirm(string message, string title) => Confirmation;
    }
}
