using System.Collections.ObjectModel;
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Services;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.ViewModels;

public class DashboardViewModel : ViewModelBase
{
    private readonly InvestmentDbContext _context;
    private decimal _totalInvested;
    private decimal _currentValue;
    private decimal _totalProfit;
    private decimal _returnPercent;
    private int _openPositionsCount;

    public DashboardViewModel(InvestmentDbContext context)
    {
        _context = context;
        RefreshCommand = new RelayCommand(LoadData);
        LoadData();
    }

    public override string Title => "Обзор портфеля";

    public ObservableCollection<PortfolioPosition> Positions { get; } = [];

    public ICommand RefreshCommand { get; }

    public decimal TotalInvested
    {
        get => _totalInvested;
        private set => SetProperty(ref _totalInvested, value);
    }

    public decimal CurrentValue
    {
        get => _currentValue;
        private set => SetProperty(ref _currentValue, value);
    }

    public decimal TotalProfit
    {
        get => _totalProfit;
        private set => SetProperty(ref _totalProfit, value);
    }

    public decimal ReturnPercent
    {
        get => _returnPercent;
        private set => SetProperty(ref _returnPercent, value);
    }

    public int OpenPositionsCount
    {
        get => _openPositionsCount;
        private set => SetProperty(ref _openPositionsCount, value);
    }

    private void LoadData()
    {
        _context.ChangeTracker.Clear();
        var assets = _context.Assets
            .AsNoTracking()
            .Include(asset => asset.Transactions)
            .ToList();

        var positions = PortfolioCalculator.Calculate(assets);
        Positions.Clear();
        foreach (var position in positions)
        {
            Positions.Add(position);
        }

        TotalInvested = assets
            .SelectMany(asset => asset.Transactions)
            .Where(transaction => transaction.Type == Models.TransactionType.Buy)
            .Sum(transaction => transaction.Quantity * transaction.Price + transaction.Commission);
        CurrentValue = positions.Sum(position => position.MarketValue);
        TotalProfit = positions.Sum(position => position.FinancialResult);
        ReturnPercent = TotalInvested == 0 ? 0 : TotalProfit / TotalInvested * 100;
        OpenPositionsCount = positions.Count(position => position.Quantity > 0);
    }

    public override void Dispose()
    {
        _context.Dispose();
        base.Dispose();
    }
}
