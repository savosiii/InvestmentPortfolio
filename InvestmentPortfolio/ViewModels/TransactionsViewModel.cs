using System.Collections.ObjectModel;
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.ViewModels;

public class TransactionsViewModel : ViewModelBase
{
    private readonly InvestmentDbContext _context;
    private readonly IDialogService _dialogService;
    private InvestmentTransaction? _selectedTransaction;
    private Asset? _selectedAsset;
    private TransactionTypeItem _selectedTransactionType;
    private DateTime _date = DateTime.Today;
    private string _quantityText = "1";
    private string _priceText = string.Empty;
    private string _commissionText = "0";
    private string _statusMessage = string.Empty;

    public TransactionsViewModel(InvestmentDbContext context, IDialogService dialogService)
    {
        _context = context;
        _dialogService = dialogService;
        TransactionTypes = Enum.GetValues<TransactionType>()
            .Select(type => new TransactionTypeItem(type, type.ToDisplayName()))
            .ToList();
        _selectedTransactionType = TransactionTypes[0];

        SaveTransactionCommand = new RelayCommand(SaveTransaction);
        NewTransactionCommand = new RelayCommand(ClearForm);
        DeleteTransactionCommand = new RelayCommand(DeleteTransaction, () => SelectedTransaction is not null);

        LoadAssets();
        LoadTransactions();
    }

    public override string Title => "Операции";

    public ObservableCollection<InvestmentTransaction> Transactions { get; } = [];

    public ObservableCollection<Asset> Assets { get; } = [];

    public IReadOnlyList<TransactionTypeItem> TransactionTypes { get; }

    public ICommand SaveTransactionCommand { get; }

    public ICommand NewTransactionCommand { get; }

    public ICommand DeleteTransactionCommand { get; }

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

    public DateTime Date
    {
        get => _date;
        set => SetProperty(ref _date, value);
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

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    private void LoadAssets()
    {
        _context.ChangeTracker.Clear();
        Assets.Clear();
        foreach (var asset in _context.Assets.AsNoTracking().OrderBy(asset => asset.Ticker).ToList())
        {
            Assets.Add(asset);
        }

        SelectedAsset ??= Assets.FirstOrDefault();
    }

    private void LoadTransactions()
    {
        _context.ChangeTracker.Clear();
        Transactions.Clear();
        var transactions = _context.Transactions
            .AsNoTracking()
            .Include(transaction => transaction.Asset)
            .OrderByDescending(transaction => transaction.Date)
            .ThenByDescending(transaction => transaction.Id)
            .ToList();

        foreach (var transaction in transactions)
        {
            Transactions.Add(transaction);
        }
    }

    private void SaveTransaction()
    {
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

        if (!DecimalInput.TryParse(QuantityText, out var quantity) || quantity <= 0)
        {
            _dialogService.ShowError("Количество должно быть больше нуля.");
            return;
        }

        if (!DecimalInput.TryParse(PriceText, out var price) || price <= 0)
        {
            _dialogService.ShowError("Цена операции должна быть больше нуля.");
            return;
        }

        if (!DecimalInput.TryParse(CommissionText, out var commission) || commission < 0)
        {
            _dialogService.ShowError("Комиссия должна быть положительным числом или нулём.");
            return;
        }

        var selectedId = SelectedTransaction?.Id ?? 0;
        if (SelectedTransactionType.Value == TransactionType.Sell)
        {
            var assetTransactions = _context.Transactions.AsNoTracking()
                .Where(transaction => transaction.AssetId == SelectedAsset.Id && transaction.Id != selectedId)
                .ToList();
            var purchased = assetTransactions
                .Where(transaction => transaction.Type == TransactionType.Buy)
                .Sum(transaction => transaction.Quantity);
            var sold = assetTransactions
                .Where(transaction => transaction.Type == TransactionType.Sell)
                .Sum(transaction => transaction.Quantity);
            var available = purchased - sold;

            if (quantity > available)
            {
                _dialogService.ShowError($"Недостаточно актива для продажи. Доступно: {available:0.######}.");
                return;
            }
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
        transaction.Type = SelectedTransactionType.Value;
        transaction.Date = Date.Date;
        transaction.Quantity = quantity;
        transaction.Price = price;
        transaction.Commission = commission;

        _context.SaveChanges();
        LoadTransactions();
        SelectedTransaction = Transactions.Single(item => item.Id == transaction.Id);
        StatusMessage = "Операция сохранена.";
    }

    private void DeleteTransaction()
    {
        if (SelectedTransaction is null)
        {
            return;
        }

        if (!_dialogService.Confirm("Удалить выбранную операцию?", "Удаление операции"))
        {
            return;
        }

        var transactionId = SelectedTransaction.Id;
        _context.Transactions.Remove(new InvestmentTransaction { Id = transactionId });
        _context.SaveChanges();
        ClearForm();
        LoadTransactions();
        StatusMessage = "Операция удалена.";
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
        StatusMessage = string.Empty;
    }

    public override void Dispose()
    {
        _context.Dispose();
        base.Dispose();
    }
}
