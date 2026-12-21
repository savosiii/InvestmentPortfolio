// Назначение: Подготавливает данные и команды для экрана «Trading».
using System.Collections.ObjectModel;
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.ViewModels;

public class TradingViewModel : ViewModelBase
{
    private readonly InvestmentDbContext _context;
    private readonly IDialogService _dialogService;
    private readonly UserSession _session;
    private readonly ITradingService _tradingService;
    private TradingAssetItem? _selectedAsset;
    private ExchangeOrder? _selectedOrder;
    private OrderSideItem _selectedSide;
    private OrderTypeItem _selectedOrderType;
    private string _quantityText = "1";
    private string _priceText = string.Empty;
    private string _statusMessage = string.Empty;
    private decimal _cashBalance;
    private decimal _availableCash;
    private decimal? _bestBid;
    private decimal? _bestAsk;

    private sealed record OrderBookEntry(OrderSide Side, decimal Price, decimal RemainingQuantity);

    public TradingViewModel(
        InvestmentDbContext context,
        IDialogService dialogService,
        UserSession session,
        ITradingService tradingService)
    {
        _context = context;
        _dialogService = dialogService;
        _session = session;
        _tradingService = tradingService;
        Sides =
        [
            new OrderSideItem(OrderSide.Buy, "Покупка"),
            new OrderSideItem(OrderSide.Sell, "Продажа")
        ];
        OrderTypes =
        [
            new OrderTypeItem(OrderType.Limit, "Лимитная"),
            new OrderTypeItem(OrderType.Market, "Рыночная")
        ];
        _selectedSide = Sides[0];
        _selectedOrderType = OrderTypes[0];

        PlaceOrderCommand = new RelayCommand(PlaceOrder);
        CancelOrderCommand = new RelayCommand(CancelOrder, () => SelectedOrder?.IsActive == true);
        RefreshCommand = new RelayCommand(Refresh);

        Reload();
    }

    public override string Title => "Биржа";

    public ObservableCollection<TradingAssetItem> Assets { get; } = [];

    public ObservableCollection<OrderBookLevel> Bids { get; } = [];

    public ObservableCollection<OrderBookLevel> Asks { get; } = [];

    public ObservableCollection<ExchangeOrder> Orders { get; } = [];

    public ObservableCollection<InvestmentTransaction> RecentTrades { get; } = [];

    public IReadOnlyList<OrderSideItem> Sides { get; }

    public IReadOnlyList<OrderTypeItem> OrderTypes { get; }

    public ICommand PlaceOrderCommand { get; }

    public ICommand CancelOrderCommand { get; }

    public ICommand RefreshCommand { get; }

    public TradingAssetItem? SelectedAsset
    {
        get => _selectedAsset;
        set
        {
            if (SetProperty(ref _selectedAsset, value))
            {
                if (value is not null)
                {
                    PriceText = value.CurrentPrice.ToString("0.######");
                }
                LoadOrderBook();
                LoadRecentTrades();
                NotifyEstimateChanged();
            }
        }
    }

    public ExchangeOrder? SelectedOrder
    {
        get => _selectedOrder;
        set => SetProperty(ref _selectedOrder, value);
    }

    public OrderSideItem SelectedSide
    {
        get => _selectedSide;
        set
        {
            if (SetProperty(ref _selectedSide, value))
            {
                NotifyEstimateChanged();
            }
        }
    }

    public OrderTypeItem SelectedOrderType
    {
        get => _selectedOrderType;
        set
        {
            if (SetProperty(ref _selectedOrderType, value))
            {
                OnPropertyChanged(nameof(IsLimitOrder));
                NotifyEstimateChanged();
            }
        }
    }

    public bool IsLimitOrder => SelectedOrderType.Value == OrderType.Limit;

    public string QuantityText
    {
        get => _quantityText;
        set
        {
            if (SetProperty(ref _quantityText, value))
            {
                NotifyEstimateChanged();
            }
        }
    }

    public string PriceText
    {
        get => _priceText;
        set
        {
            if (SetProperty(ref _priceText, value))
            {
                NotifyEstimateChanged();
            }
        }
    }

    public decimal CashBalance
    {
        get => _cashBalance;
        private set
        {
            if (SetProperty(ref _cashBalance, value))
            {
                OnPropertyChanged(nameof(ReservedCash));
            }
        }
    }

    public decimal AvailableCash
    {
        get => _availableCash;
        private set
        {
            if (SetProperty(ref _availableCash, value))
            {
                OnPropertyChanged(nameof(ReservedCash));
            }
        }
    }

    public decimal ReservedCash => CashBalance - AvailableCash;

    public decimal? BestBid
    {
        get => _bestBid;
        private set => SetProperty(ref _bestBid, value);
    }

    public decimal? BestAsk
    {
        get => _bestAsk;
        private set => SetProperty(ref _bestAsk, value);
    }

    public decimal? Spread => BestBid.HasValue && BestAsk.HasValue ? BestAsk - BestBid : null;

    public decimal EstimatedValue => GetEstimatedPrice() is decimal price
        && DecimalInput.TryParsePositive(QuantityText, out var quantity)
            ? quantity * price
            : 0;

    public decimal EstimatedCommission => ExchangeRules.CalculateCommission(EstimatedValue);

    public decimal EstimatedTotal => SelectedSide.Value == OrderSide.Buy
        ? EstimatedValue + EstimatedCommission
        : EstimatedValue - EstimatedCommission;

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    private void PlaceOrder()
    {
        if (SelectedAsset is null)
        {
            _dialogService.ShowError("Выберите актив для торговли.");
            return;
        }

        if (!DecimalInput.TryParsePositive(QuantityText, out var quantity))
        {
            _dialogService.ShowError(
                "Количество должно быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
            return;
        }

        decimal? limitPrice = null;
        if (IsLimitOrder)
        {
            if (!DecimalInput.TryParsePositive(PriceText, out var price))
            {
                _dialogService.ShowError(
                    "Цена лимитной заявки должна быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
                return;
            }
            limitPrice = price;
        }

        var result = _tradingService.PlaceOrder(
            SelectedAsset.AssetId,
            SelectedSide.Value,
            SelectedOrderType.Value,
            quantity,
            limitPrice);
        if (!result.Success)
        {
            StatusMessage = string.Empty;
            _dialogService.ShowError(result.Message);
            Reload();
            return;
        }

        StatusMessage = result.Message;
        QuantityText = "1";
        Reload();
    }

    private void CancelOrder()
    {
        if (SelectedOrder is null)
        {
            return;
        }

        var result = _tradingService.CancelOrder(SelectedOrder.Id);
        if (!result.Success)
        {
            StatusMessage = string.Empty;
            _dialogService.ShowError(result.Message);
            Reload();
            return;
        }

        StatusMessage = result.Message;
        Reload();
    }

    private void Refresh()
    {
        Reload();
        StatusMessage = "Стакан, баланс и заявки обновлены.";
    }

    private void Reload()
    {
        _context.ChangeTracker.Clear();
        LoadAssets();
        LoadAccount();
        LoadOrderBook();
        LoadOrders();
        LoadRecentTrades();
        NotifyEstimateChanged();
    }

    private void LoadAssets()
    {
        var currentUserId = _session.CurrentUser!.Id;
        var selectedAssetId = SelectedAsset?.AssetId;
        var assets = _context.Assets.AsNoTracking().OrderBy(asset => asset.Ticker).ToList();
        Assets.Clear();
        foreach (var asset in assets)
        {
            Assets.Add(new TradingAssetItem
            {
                AssetId = asset.Id,
                Ticker = asset.Ticker,
                Name = asset.Name,
                AvailableQuantity = _context.GetTradableQuantity(currentUserId, asset.Id),
                CurrentPrice = asset.CurrentPrice
            });
        }

        SelectedAsset = Assets.FirstOrDefault(asset => asset.AssetId == selectedAssetId)
            ?? Assets.FirstOrDefault();
    }

    private void LoadAccount()
    {
        var userId = _session.CurrentUser!.Id;
        CashBalance = _context.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.CashBalance)
            .Single();
        AvailableCash = _context.GetAvailableCash(userId);
    }

    private void LoadOrderBook()
    {
        Bids.Clear();
        Asks.Clear();
        BestBid = null;
        BestAsk = null;
        if (SelectedAsset is null)
        {
            return;
        }

        var orders = _context.ExchangeOrders.AsNoTracking()
            .Where(order => order.AssetId == SelectedAsset.AssetId
                && order.Type == OrderType.Limit
                && order.RemainingQuantity > 0
                && (order.Status == OrderStatus.Open || order.Status == OrderStatus.PartiallyFilled)
                && !order.User.IsBlocked)
            .Select(order => new OrderBookEntry(order.Side, order.LimitPrice!.Value, order.RemainingQuantity))
            .ToList();

        // Стакан показывает агрегированные уровни цены, а не отдельные заявки пользователей.
        foreach (var level in GetLevels(orders, OrderSide.Buy).Take(8))
        {
            Bids.Add(level);
        }
        foreach (var level in GetLevels(orders, OrderSide.Sell).Take(8))
        {
            Asks.Add(level);
        }

        BestBid = Bids.FirstOrDefault()?.Price;
        BestAsk = Asks.FirstOrDefault()?.Price;
        OnPropertyChanged(nameof(Spread));
    }

    private static IEnumerable<OrderBookLevel> GetLevels(
        IEnumerable<OrderBookEntry> orders,
        OrderSide side)
    {
        return orders
            .Where(order => order.Side == side)
            // Объединяем остатки всех заявок с одной ценой в один уровень стакана.
            .GroupBy(order => order.Price)
            .Select(group => new OrderBookLevel
            {
                Price = group.Key,
                Quantity = group.Sum(order => order.RemainingQuantity),
                OrderCount = group.Count()
            })
            .OrderBy(level => side == OrderSide.Buy ? -level.Price : level.Price);
    }

    private void LoadOrders()
    {
        var selectedOrderId = SelectedOrder?.Id;
        Orders.Clear();
        foreach (var order in _context.ExchangeOrders.AsNoTracking()
                     .Include(order => order.Asset)
                     .Where(order => order.UserId == _session.CurrentUser!.Id)
                     .OrderByDescending(order => order.CreatedAt)
                     .ThenByDescending(order => order.Id)
                     .Take(50)
                     .ToList())
        {
            Orders.Add(order);
        }
        SelectedOrder = Orders.FirstOrDefault(order => order.Id == selectedOrderId);
    }

    private void LoadRecentTrades()
    {
        RecentTrades.Clear();
        if (SelectedAsset is null)
        {
            return;
        }

        foreach (var trade in _context.Transactions.AsNoTracking()
                     .Where(transaction => transaction.AssetId == SelectedAsset.AssetId
                         && transaction.TradeGroupId != null
                         && transaction.Type == TransactionType.Sell)
                     .OrderByDescending(transaction => transaction.Date)
                     .ThenByDescending(transaction => transaction.Id)
                     .Take(12)
                     .ToList())
        {
            RecentTrades.Add(trade);
        }
    }

    private decimal? GetEstimatedPrice()
    {
        if (IsLimitOrder)
        {
            return DecimalInput.TryParsePositive(PriceText, out var price) ? price : null;
        }

        return SelectedSide.Value == OrderSide.Buy ? BestAsk : BestBid;
    }

    private void NotifyEstimateChanged()
    {
        OnPropertyChanged(nameof(EstimatedValue));
        OnPropertyChanged(nameof(EstimatedCommission));
        OnPropertyChanged(nameof(EstimatedTotal));
    }

    public override void Dispose()
    {
        _context.Dispose();
        base.Dispose();
    }
}
