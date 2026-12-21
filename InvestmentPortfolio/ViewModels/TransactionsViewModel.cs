// Назначение: Подготавливает данные и команды для экрана «Transactions».
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;

namespace InvestmentPortfolio.ViewModels;

public class TransactionsViewModel : ViewModelBase
{
    private readonly InvestmentDbContext _context;
    private readonly IDialogService _dialogService;
    private readonly UserSession _session;
    private readonly List<InvestmentTransaction> _allTransactions = [];
    private InvestmentTransaction? _selectedTransaction;
    private Asset? _selectedAsset;
    private TransactionTypeItem _selectedTransactionType;
    private TransactionTypeFilterItem _selectedTransactionTypeFilter;
    private AssetFilterItem _selectedAssetFilter;
    private DateTime _date = DateTime.Today;
    private DateTime? _dateFrom;
    private DateTime? _dateTo;
    private string _quantityText = "1";
    private string _priceText = string.Empty;
    private string _commissionText = "0";
    private string _comment = string.Empty;
    private string _searchText = string.Empty;
    private string _statusMessage = string.Empty;
    private string _filterStatusMessage = string.Empty;

    public TransactionsViewModel(InvestmentDbContext context, IDialogService dialogService, UserSession session)
    {
        _context = context;
        _dialogService = dialogService;
        _session = session;
        TransactionTypes = Enum.GetValues<TransactionType>()
            .Select(type => new TransactionTypeItem(type, type.ToDisplayName()))
            .ToList();
        _selectedTransactionType = TransactionTypes[0];
        TransactionTypeFilters = [new TransactionTypeFilterItem(null, "Все операции")];
        foreach (var item in TransactionTypes)
        {
            TransactionTypeFilters.Add(new TransactionTypeFilterItem(item.Value, item.Name));
        }
        _selectedTransactionTypeFilter = TransactionTypeFilters[0];
        _selectedAssetFilter = new AssetFilterItem(null, "Все активы");

        SaveTransactionCommand = new RelayCommand(SaveTransaction);
        NewTransactionCommand = new RelayCommand(ClearForm);
        DeleteTransactionCommand = new RelayCommand(DeleteTransaction, () => SelectedTransaction is not null);
        ResetFiltersCommand = new RelayCommand(ResetFilters);
        ExportCsvCommand = new RelayCommand(ExportCsv);

        LoadAssets();
        LoadTransactions();
    }

    public override string Title => "Операции";

    public ObservableCollection<InvestmentTransaction> Transactions { get; } = [];

    public ObservableCollection<Asset> Assets { get; } = [];

    public ObservableCollection<AssetFilterItem> FilterAssets { get; } = [];

    public IReadOnlyList<TransactionTypeItem> TransactionTypes { get; }

    public List<TransactionTypeFilterItem> TransactionTypeFilters { get; }

    public ICommand SaveTransactionCommand { get; }

    public ICommand NewTransactionCommand { get; }

    public ICommand DeleteTransactionCommand { get; }

    public ICommand ResetFiltersCommand { get; }

    public ICommand ExportCsvCommand { get; }

    public InvestmentTransaction? SelectedTransaction
    {
        get => _selectedTransaction;
        set
        {
            if (SetProperty(ref _selectedTransaction, value))
            {
                FillForm(value);
            }
        }
    }

    public Asset? SelectedAsset
    {
        get => _selectedAsset;
        set
        {
            if (SetProperty(ref _selectedAsset, value) && value is not null && string.IsNullOrWhiteSpace(PriceText))
            {
                PriceText = value.CurrentPrice.ToString("0.######");
            }
        }
    }

    public TransactionTypeItem SelectedTransactionType
    {
        get => _selectedTransactionType;
        set => SetProperty(ref _selectedTransactionType, value);
    }

    public TransactionTypeFilterItem SelectedTransactionTypeFilter
    {
        get => _selectedTransactionTypeFilter;
        set
        {
            if (SetProperty(ref _selectedTransactionTypeFilter, value))
            {
                ApplyFilters();
            }
        }
    }

    public AssetFilterItem SelectedAssetFilter
    {
        get => _selectedAssetFilter;
        set
        {
            if (SetProperty(ref _selectedAssetFilter, value))
            {
                ApplyFilters();
            }
        }
    }

    public DateTime Date
    {
        get => _date;
        set => SetProperty(ref _date, value);
    }

    public DateTime? DateFrom
    {
        get => _dateFrom;
        set
        {
            if (SetProperty(ref _dateFrom, value))
            {
                ApplyFilters();
            }
        }
    }

    public DateTime? DateTo
    {
        get => _dateTo;
        set
        {
            if (SetProperty(ref _dateTo, value))
            {
                ApplyFilters();
            }
        }
    }

    public string QuantityText
    {
        get => _quantityText;
        set => SetProperty(ref _quantityText, value);
    }

    public string PriceText
    {
        get => _priceText;
        set => SetProperty(ref _priceText, value);
    }

    public string CommissionText
    {
        get => _commissionText;
        set => SetProperty(ref _commissionText, value);
    }

    public string Comment
    {
        get => _comment;
        set => SetProperty(ref _comment, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilters();
            }
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string VisibleOperationsSummary => $"Показано {Transactions.Count} из {_allTransactions.Count}";

    public string FilterStatusMessage
    {
        get => _filterStatusMessage;
        private set => SetProperty(ref _filterStatusMessage, value);
    }

    private void LoadAssets()
    {
        _context.ChangeTracker.Clear();
        Assets.Clear();
        FilterAssets.Clear();
        FilterAssets.Add(new AssetFilterItem(null, "Все активы"));
        foreach (var asset in _context.Assets.AsNoTracking().OrderBy(asset => asset.Ticker).ToList())
        {
            Assets.Add(asset);
            FilterAssets.Add(new AssetFilterItem(asset.Id, asset.Ticker));
        }

        SelectedAsset ??= Assets.FirstOrDefault();
        SelectedAssetFilter = FilterAssets[0];
    }

    private void LoadTransactions()
    {
        _context.ChangeTracker.Clear();
        _allTransactions.Clear();
        _allTransactions.AddRange(_context.Transactions
            .AsNoTracking()
            .Where(transaction => transaction.UserId == _session.CurrentUser!.Id)
            .Include(transaction => transaction.Asset)
            .Include(transaction => transaction.CounterpartyUser)
            .OrderByDescending(transaction => transaction.Date)
            .ThenByDescending(transaction => transaction.Id)
            .ToList());
        ApplyFilters();
    }

    private void ApplyFilters()
    {
        if (SelectedAssetFilter is null || SelectedTransactionTypeFilter is null)
        {
            return;
        }

        if (DateFrom is not null && DateTo is not null && DateFrom > DateTo)
        {
            FilterStatusMessage = "Дата начала периода позже даты окончания. Измените диапазон дат.";
            Transactions.Clear();
            OnPropertyChanged(nameof(VisibleOperationsSummary));
            return;
        }
        FilterStatusMessage = string.Empty;

        IEnumerable<InvestmentTransaction> filtered = _allTransactions;
        if (SelectedTransactionTypeFilter.Value is not null)
        {
            filtered = filtered.Where(transaction => transaction.Type == SelectedTransactionTypeFilter.Value);
        }

        if (SelectedAssetFilter.Id is not null)
        {
            filtered = filtered.Where(transaction => transaction.AssetId == SelectedAssetFilter.Id);
        }

        if (DateFrom is not null)
        {
            filtered = filtered.Where(transaction => transaction.Date.Date >= DateFrom.Value.Date);
        }

        if (DateTo is not null)
        {
            filtered = filtered.Where(transaction => transaction.Date.Date <= DateTo.Value.Date);
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var search = SearchText.Trim();
            filtered = filtered.Where(transaction =>
                Contains(transaction.Asset.Ticker, search)
                || Contains(transaction.Asset.Name, search)
                || Contains(transaction.CounterpartyName, search)
                || Contains(transaction.Comment, search));
        }

        Transactions.Clear();
        foreach (var transaction in filtered)
        {
            Transactions.Add(transaction);
        }
        OnPropertyChanged(nameof(VisibleOperationsSummary));
    }

    private void SaveTransaction()
    {
        if (SelectedTransaction?.TradeGroupId is not null)
        {
            _dialogService.ShowError("Сделку между пользователями нельзя изменить отдельно от связанной операции.");
            return;
        }

        if (SelectedAsset is null)
        {
            _dialogService.ShowError("Сначала добавьте актив и выберите его для операции.");
            return;
        }

        if (Date.Date > DateTime.Today)
        {
            _dialogService.ShowError("Дата операции не может быть в будущем.");
            return;
        }

        if (!DecimalInput.TryParsePositive(QuantityText, out var quantity))
        {
            _dialogService.ShowError(
                "Количество должно быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
            return;
        }

        if (!DecimalInput.TryParsePositive(PriceText, out var price))
        {
            _dialogService.ShowError(
                "Цена операции должна быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
            return;
        }

        if (!DecimalInput.TryParseNonNegative(CommissionText, out var commission))
        {
            _dialogService.ShowError(
                "Комиссия должна быть неотрицательным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
            return;
        }

        var selectedId = SelectedTransaction?.Id ?? 0;
        if (Comment.Trim().Length > 1000)
        {
            _dialogService.ShowError("Комментарий не должен превышать 1000 символов.");
            return;
        }

        if (!ValidateBalanceAfterSave(selectedId, SelectedAsset.Id, SelectedTransactionType.Value, quantity))
        {
            return;
        }

        InvestmentTransaction transaction;
        if (selectedId == 0)
        {
            transaction = new InvestmentTransaction();
            _context.Transactions.Add(transaction);
        }
        else
        {
            transaction = _context.Transactions.Single(item => item.Id == selectedId);
        }

        transaction.AssetId = SelectedAsset.Id;
        transaction.UserId = _session.CurrentUser!.Id;
        transaction.Type = SelectedTransactionType.Value;
        transaction.Date = Date.Date;
        transaction.Quantity = quantity;
        transaction.Price = price;
        transaction.Commission = commission;
        transaction.Comment = Comment.Trim();

        try
        {
            _context.SaveChanges();
            LoadTransactions();
            SelectedTransaction = Transactions.SingleOrDefault(item => item.Id == transaction.Id);
            StatusMessage = "Операция сохранена.";
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
            _dialogService.ShowError("Не удалось сохранить операцию. Проверьте данные и повторите попытку.");
        }
    }

    private void DeleteTransaction()
    {
        if (SelectedTransaction is null)
        {
            return;
        }

        if (SelectedTransaction.TradeGroupId is not null)
        {
            _dialogService.ShowError("Сделки между пользователями нельзя удалять из общей истории операций.");
            return;
        }

        if (SelectedTransaction.Type == TransactionType.Buy)
        {
            var remaining = _context.GetTradableQuantity(_session.CurrentUser!.Id, SelectedTransaction.AssetId)
                - SelectedTransaction.Quantity;
            if (remaining < 0)
            {
                _dialogService.ShowError(
                    $"Нельзя удалить покупку: после удаления остаток станет отрицательным ({remaining:0.######}). Сначала удалите или уменьшите связанные продажи.");
                return;
            }
        }

        if (!_dialogService.Confirm("Удалить выбранную операцию?", "Удаление операции"))
        {
            return;
        }

        var transactionId = SelectedTransaction.Id;
        try
        {
            _context.Transactions.Remove(new InvestmentTransaction { Id = transactionId });
            _context.SaveChanges();
            ClearForm();
            LoadTransactions();
            StatusMessage = "Операция удалена.";
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
            _dialogService.ShowError("Не удалось удалить операцию. Обновите список и повторите попытку.");
        }
    }

    private void ResetFilters()
    {
        SearchText = string.Empty;
        SelectedTransactionTypeFilter = TransactionTypeFilters[0];
        SelectedAssetFilter = FilterAssets[0];
        DateFrom = null;
        DateTo = null;
        StatusMessage = string.Empty;
        FilterStatusMessage = string.Empty;
        ApplyFilters();
    }

    private void ExportCsv()
    {
        if (Transactions.Count == 0)
        {
            _dialogService.ShowError("Нет операций для экспорта. Измените условия фильтрации.");
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "Экспорт операций",
            Filter = "CSV-файл (*.csv)|*.csv",
            FileName = $"operations-{DateTime.Now:yyyyMMdd-HHmm}.csv",
            AddExtension = true,
            DefaultExt = ".csv"
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            File.WriteAllText(dialog.FileName, TransactionCsvExporter.BuildCsv(Transactions), new UTF8Encoding(true));
            StatusMessage = $"Экспортировано операций: {Transactions.Count}. Файл: {dialog.FileName}";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _dialogService.ShowError($"Не удалось сохранить CSV-файл: {exception.Message}");
        }
    }

    private bool ValidateBalanceAfterSave(
        int selectedId,
        int newAssetId,
        TransactionType newType,
        decimal newQuantity)
    {
        var affectedAssetIds = new HashSet<int> { newAssetId };
        if (SelectedTransaction is not null)
        {
            affectedAssetIds.Add(SelectedTransaction.AssetId);
        }

        var operations = _context.Transactions.AsNoTracking()
            .Where(transaction => transaction.UserId == _session.CurrentUser!.Id && transaction.Id != selectedId)
            .Select(transaction => new { transaction.AssetId, transaction.Type, transaction.Quantity })
            .ToList();

        decimal GetBalance(int assetId) => operations
            .Where(transaction => transaction.AssetId == assetId)
            .Sum(transaction => transaction.Type == TransactionType.Buy
                ? transaction.Quantity
                : -transaction.Quantity);

        foreach (var assetId in affectedAssetIds)
        {
            var balance = GetBalance(assetId);
            if (assetId == newAssetId)
            {
                balance += newType == TransactionType.Buy ? newQuantity : -newQuantity;
            }

            var reserved = _context.GetReservedQuantity(_session.CurrentUser!.Id, assetId);
            balance -= reserved;
            if (balance < 0)
            {
                var ticker = Assets.FirstOrDefault(asset => asset.Id == assetId)?.Ticker ?? "актива";
                var message = newType == TransactionType.Sell && assetId == newAssetId
                    ? $"Недостаточно актива с учётом резерва под заявки. Доступно: {GetBalance(assetId) - reserved:0.######}."
                    : $"Изменение приведёт к отрицательному остатку {ticker}: {balance:0.######}.";
                _dialogService.ShowError(message);
                return false;
            }
        }

        return true;
    }

    private void ClearForm()
    {
        SelectedTransaction = null;
        SelectedAsset = Assets.FirstOrDefault();
        SelectedTransactionType = TransactionTypes[0];
        Date = DateTime.Today;
        QuantityText = "1";
        PriceText = SelectedAsset?.CurrentPrice.ToString("0.######") ?? string.Empty;
        CommissionText = "0";
        Comment = string.Empty;
        StatusMessage = string.Empty;
    }

    private void FillForm(InvestmentTransaction? transaction)
    {
        if (transaction is null)
        {
            return;
        }

        SelectedAsset = Assets.SingleOrDefault(asset => asset.Id == transaction.AssetId);
        SelectedTransactionType = TransactionTypes.Single(item => item.Value == transaction.Type);
        Date = transaction.Date;
        QuantityText = transaction.Quantity.ToString("0.######");
        PriceText = transaction.Price.ToString("0.######");
        CommissionText = transaction.Commission.ToString("0.######");
        Comment = transaction.Comment;
        StatusMessage = string.Empty;
    }

    public override void Dispose()
    {
        _context.Dispose();
        base.Dispose();
    }

    private static bool Contains(string value, string search) =>
        value.Contains(search, StringComparison.OrdinalIgnoreCase);
}
