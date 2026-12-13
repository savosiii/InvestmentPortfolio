using System.Collections.ObjectModel;
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace InvestmentPortfolio.ViewModels;

public class DashboardViewModel : ViewModelBase
{
    private static readonly SKColor[] AllocationColors =
    [
        new SKColor(53, 103, 91),
        new SKColor(78, 125, 150),
        new SKColor(118, 145, 111),
        new SKColor(91, 111, 137),
        new SKColor(157, 132, 89),
        new SKColor(128, 128, 128)
    ];

    private static readonly SKColor[] DarkAllocationColors =
    [
        new SKColor(101, 163, 141),
        new SKColor(99, 151, 177),
        new SKColor(139, 165, 128),
        new SKColor(124, 144, 168),
        new SKColor(183, 157, 108),
        new SKColor(160, 160, 160)
    ];

    private readonly InvestmentDbContext _context;
    private readonly IThemeService _themeService;
    private decimal _totalInvested;
    private decimal _currentValue;
    private decimal _totalProfit;
    private decimal _returnPercent;
    private int _openPositionsCount;
    private ISeries[] _allocationSeries = [];
    private ISeries[] _investedSeries = [];
    private Axis[] _dateAxes = [];
    private Axis[] _valueAxes = [];
    private SolidColorPaint _chartTextPaint = new(new SKColor(75, 85, 80));
    private SolidColorPaint _tooltipBackgroundPaint = new(new SKColor(255, 255, 255, 245));
    private bool _hasPositions;
    private bool _hasOperations;
    private DateTime _lastUpdated;

    public DashboardViewModel(InvestmentDbContext context, IThemeService themeService)
    {
        _context = context;
        _themeService = themeService;
        _themeService.ThemeChanged += OnThemeChanged;
        RefreshCommand = new RelayCommand(LoadData);
        LoadData();
    }

    public override string Title => "Обзор портфеля";

    public ObservableCollection<PortfolioPosition> Positions { get; } = [];

    public ICommand RefreshCommand { get; }

    public ISeries[] AllocationSeries
    {
        get => _allocationSeries;
        private set => SetProperty(ref _allocationSeries, value);
    }

    public ISeries[] InvestedSeries
    {
        get => _investedSeries;
        private set => SetProperty(ref _investedSeries, value);
    }

    public Axis[] DateAxes
    {
        get => _dateAxes;
        private set => SetProperty(ref _dateAxes, value);
    }

    public Axis[] ValueAxes
    {
        get => _valueAxes;
        private set => SetProperty(ref _valueAxes, value);
    }

    public SolidColorPaint ChartTextPaint
    {
        get => _chartTextPaint;
        private set => SetProperty(ref _chartTextPaint, value);
    }

    public SolidColorPaint TooltipBackgroundPaint
    {
        get => _tooltipBackgroundPaint;
        private set => SetProperty(ref _tooltipBackgroundPaint, value);
    }

    public bool HasPositions
    {
        get => _hasPositions;
        private set => SetProperty(ref _hasPositions, value);
    }

    public bool HasOperations
    {
        get => _hasOperations;
        private set => SetProperty(ref _hasOperations, value);
    }

    public DateTime LastUpdated
    {
        get => _lastUpdated;
        private set => SetProperty(ref _lastUpdated, value);
    }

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

        var operations = assets
            .SelectMany(asset => asset.Transactions)
            .OrderBy(transaction => transaction.Date)
            .ThenBy(transaction => transaction.Id)
            .ToList();

        TotalInvested = operations
            .Where(transaction => transaction.Type == TransactionType.Buy)
            .Sum(transaction => transaction.Quantity * transaction.Price + transaction.Commission);
        CurrentValue = positions.Sum(position => position.MarketValue);
        TotalProfit = positions.Sum(position => position.FinancialResult);
        ReturnPercent = TotalInvested == 0 ? 0 : TotalProfit / TotalInvested * 100;
        OpenPositionsCount = positions.Count(position => position.Quantity > 0);
        HasPositions = positions.Count > 0;
        HasOperations = operations.Count > 0;

        var allocationColors = _themeService.IsDarkTheme ? DarkAllocationColors : AllocationColors;
        AllocationSeries = positions
            .Where(position => position.MarketValue > 0)
            .Select((position, index) => new PieSeries<decimal>
            {
                Values = [position.MarketValue],
                Name = position.Ticker,
                InnerRadius = 45,
                Fill = new SolidColorPaint(allocationColors[index % allocationColors.Length])
            })
            .ToArray();

        var cumulativeValues = new List<decimal>();
        var dateLabels = new List<string>();
        var runningTotal = 0m;

        foreach (var operation in operations)
        {
            runningTotal += operation.Type == TransactionType.Buy
                ? operation.Quantity * operation.Price + operation.Commission
                : -(operation.Quantity * operation.Price - operation.Commission);
            cumulativeValues.Add(runningTotal);
            dateLabels.Add(operation.Date.ToString("dd.MM.yyyy"));
        }

        var lineColor = _themeService.IsDarkTheme
            ? new SKColor(143, 196, 176)
            : new SKColor(53, 103, 91);
        ChartTextPaint = new SolidColorPaint(_themeService.IsDarkTheme
            ? new SKColor(220, 230, 225)
            : new SKColor(75, 85, 80));
        TooltipBackgroundPaint = new SolidColorPaint(_themeService.IsDarkTheme
            ? new SKColor(42, 50, 47, 250)
            : new SKColor(255, 255, 255, 245));
        InvestedSeries =
        [
            new LineSeries<decimal>
            {
                Values = cumulativeValues,
                Name = "Вложено",
                LineSmoothness = 0.25,
                GeometrySize = 8,
                Stroke = new SolidColorPaint(lineColor, 2),
                Fill = new SolidColorPaint(lineColor.WithAlpha(24))
            }
        ];
        DateAxes =
        [
            new Axis
            {
                Labels = dateLabels,
                LabelsPaint = ChartTextPaint,
                TextSize = 11
            }
        ];
        ValueAxes =
        [
            new Axis
            {
                LabelsPaint = ChartTextPaint,
                TextSize = 11
            }
        ];
        LastUpdated = DateTime.Now;
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        LoadData();
        OnPropertyChanged(nameof(TotalProfit));
    }

    public override void Dispose()
    {
        _themeService.ThemeChanged -= OnThemeChanged;
        _context.Dispose();
        base.Dispose();
    }
}
