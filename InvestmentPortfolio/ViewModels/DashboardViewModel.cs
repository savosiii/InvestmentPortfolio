// Назначение: Подготавливает данные и команды для экрана «Dashboard».
using System.Collections.ObjectModel;
using System.ComponentModel;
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
        new SKColor(61, 139, 255),
        new SKColor(22, 199, 132),
        new SKColor(247, 183, 49),
        new SKColor(155, 107, 255),
        new SKColor(43, 217, 199),
        new SKColor(255, 138, 61)
    ];

    private readonly InvestmentDbContext _context;
    private readonly IDialogService _dialogService;
    private readonly UserSession _session;
    private Dictionary<int, decimal> _savedTargets = new();
    private decimal _totalInvested;
    private decimal _currentValue;
    private decimal _totalProfit;
    private decimal _returnPercent;
    private int _openPositionsCount;
    private ISeries[] _allocationSeries = [];
    private ISeries[] _investedSeries = [];
    private Axis[] _dateAxes = [];
    private Axis[] _valueAxes = [];
    private bool _hasOperations;
    private decimal _totalTargetPercent;
    private string _targetStatusMessage = string.Empty;

    public DashboardViewModel(
        InvestmentDbContext context,
        IDialogService dialogService,
        UserSession session)
    {
        _context = context;
        _dialogService = dialogService;
        _session = session;
        RefreshCommand = new RelayCommand(RefreshData);
        SaveTargetsCommand = new RelayCommand(SaveTargets);
        LoadData();
    }

    public override string Title => "Обзор портфеля";

    public ObservableCollection<PortfolioPosition> Positions { get; } = [];

    public ICommand RefreshCommand { get; }

    public ICommand SaveTargetsCommand { get; }

    public decimal TotalTargetPercent
    {
        get => _totalTargetPercent;
        private set => SetProperty(ref _totalTargetPercent, value);
    }

    public string TargetStatusMessage
    {
        get => _targetStatusMessage;
        private set => SetProperty(ref _targetStatusMessage, value);
    }

    public bool HasUnsavedTargetChanges
    {
        get
        {
            var currentTargets = Positions
                .Where(position => position.TargetAllocationPercent > 0)
                .ToDictionary(position => position.AssetId, position => position.TargetAllocationPercent);
            return currentTargets.Count != _savedTargets.Count
                || currentTargets.Any(item => !_savedTargets.TryGetValue(item.Key, out var savedValue)
                    || savedValue != item.Value);
        }
    }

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

    public SolidColorPaint ChartTextPaint { get; } = new(new SKColor(138, 149, 167));

    public SolidColorPaint TooltipBackgroundPaint { get; } = new(new SKColor(28, 37, 51, 245));

    public bool HasOperations
    {
        get => _hasOperations;
        private set => SetProperty(ref _hasOperations, value);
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

    private void LoadData(bool preserveTargetEdits = false)
    {
        var editedTargets = preserveTargetEdits
            ? Positions.ToDictionary(position => position.AssetId, position => position.TargetAllocationPercent)
            : null;
        _context.ChangeTracker.Clear();
        var userId = _session.CurrentUser!.Id;
        var assets = _context.Assets
            .AsNoTracking()
            .Include(asset => asset.Transactions.Where(transaction => transaction.UserId == userId))
            .ToList();

        var positions = PortfolioCalculator.Calculate(assets);
        var portfolioValue = positions.Sum(position => position.MarketValue);
        var targets = _context.PortfolioTargets.AsNoTracking()
            .Where(target => target.UserId == userId)
            .ToDictionary(target => target.AssetId, target => target.TargetAllocationPercent);
        _savedTargets = new Dictionary<int, decimal>(targets);
        Positions.Clear();
        foreach (var position in positions)
        {
            position.PortfolioValue = portfolioValue;
            position.TargetAllocationPercent = editedTargets is not null
                && editedTargets.TryGetValue(position.AssetId, out var editedTarget)
                    ? editedTarget
                    : targets.GetValueOrDefault(position.AssetId);
            position.PropertyChanged += OnPositionPropertyChanged;
            Positions.Add(position);
        }
        UpdateTargets();

        var operations = assets
            .SelectMany(asset => asset.Transactions)
            .OrderBy(transaction => transaction.Date)
            .ThenBy(transaction => transaction.Id)
            .ToList();

        TotalInvested = operations
            .Where(transaction => transaction.Type == TransactionType.Buy)
            .Sum(transaction => transaction.Quantity * transaction.Price + transaction.Commission);
        CurrentValue = portfolioValue;
        TotalProfit = positions.Sum(position => position.FinancialResult);
        ReturnPercent = TotalInvested == 0 ? 0 : TotalProfit / TotalInvested * 100;
        OpenPositionsCount = positions.Count(position => position.Quantity > 0);
        HasOperations = operations.Count > 0;

        AllocationSeries = positions
            .Where(position => position.MarketValue > 0)
            .Select((position, index) => new PieSeries<decimal>
            {
                Values = [position.MarketValue],
                Name = position.Ticker,
                InnerRadius = 45,
                Fill = new SolidColorPaint(AllocationColors[index % AllocationColors.Length])
            })
            .ToArray();

        var cumulativeValues = new List<decimal>();
        var dateLabels = new List<string>();
        var runningTotal = 0m;

        // График отражает чистый вложенный капитал: покупки увеличивают его, продажи уменьшают на чистую выручку.
        foreach (var operation in operations)
        {
            runningTotal += operation.Type == TransactionType.Buy
                ? operation.Quantity * operation.Price + operation.Commission
                : -(operation.Quantity * operation.Price - operation.Commission);
            cumulativeValues.Add(runningTotal);
            dateLabels.Add(operation.Date.ToString("dd.MM.yyyy"));
        }

        var lineColor = new SKColor(61, 139, 255);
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
                TextSize = 11,
                SeparatorsPaint = new SolidColorPaint(new SKColor(42, 52, 66))
            }
        ];
    }

    private void RefreshData()
    {
        if (HasUnsavedTargetChanges && !_dialogService.Confirm(
                "Обновление сбросит несохранённые целевые веса. Продолжить?", "Обновление портфеля"))
        {
            return;
        }

        LoadData();
        TargetStatusMessage = "Данные портфеля обновлены.";
    }

    private void SaveTargets()
    {
        if (Positions.Any(position => position.TargetAllocationPercent < 0 || position.TargetAllocationPercent > 100))
        {
            _dialogService.ShowError("Целевой вес каждого актива должен быть от 0 до 100%.");
            return;
        }

        var total = Positions.Sum(position => position.TargetAllocationPercent);
        // Разрешаем пустой план; если веса заданы, их сумма должна составлять 100% с допуском на округление.
        if (total > 0 && Math.Abs(total - 100) > 0.001m)
        {
            _dialogService.ShowError($"Сумма целевых весов должна быть равна 100%. Сейчас: {total:0.##}%.");
            return;
        }

        var userId = _session.CurrentUser!.Id;
        var positionsByAsset = Positions.ToDictionary(position => position.AssetId);
        var existingTargets = _context.PortfolioTargets.Where(target => target.UserId == userId).ToList();
        var existingByAsset = existingTargets.ToDictionary(target => target.AssetId);
        foreach (var target in existingTargets)
        {
            if (!positionsByAsset.TryGetValue(target.AssetId, out var position)
                || position.TargetAllocationPercent <= 0)
            {
                _context.PortfolioTargets.Remove(target);
            }
            else if (target.TargetAllocationPercent != position.TargetAllocationPercent)
            {
                target.TargetAllocationPercent = position.TargetAllocationPercent;
            }
        }

        foreach (var position in Positions.Where(position => position.TargetAllocationPercent > 0
                     && !existingByAsset.ContainsKey(position.AssetId)))
        {
            _context.PortfolioTargets.Add(new PortfolioTarget
            {
                UserId = userId,
                AssetId = position.AssetId,
                TargetAllocationPercent = position.TargetAllocationPercent
            });
        }

        try
        {
            _context.SaveChanges();
            LoadData();
            TargetStatusMessage = "Целевые веса сохранены.";
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
            LoadData(preserveTargetEdits: true);
            TargetStatusMessage = "Не удалось сохранить целевые веса. Изменения оставлены в форме.";
            _dialogService.ShowError("Не удалось сохранить целевые веса. Повторите попытку.");
        }
    }

    private void OnPositionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PortfolioPosition.TargetAllocationPercent))
        {
            UpdateTargets();
            TargetStatusMessage = HasUnsavedTargetChanges
                ? "Есть несохранённые изменения."
                : string.Empty;
        }
    }

    private void UpdateTargets()
    {
        var targetsConfigured = Positions.Any(position => position.TargetAllocationPercent > 0);
        foreach (var position in Positions)
        {
            position.TargetsConfigured = targetsConfigured;
        }

        TotalTargetPercent = Positions.Sum(position => position.TargetAllocationPercent);
        OnPropertyChanged(nameof(HasUnsavedTargetChanges));
    }

    public override void Dispose()
    {
        _context.Dispose();
        base.Dispose();
    }
}
