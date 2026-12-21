// Назначение: Подготавливает данные и команды для экрана «Assets».
using System.Collections.ObjectModel;
using System.Windows.Input;
using InvestmentPortfolio.Commands;
using InvestmentPortfolio.Data;
using InvestmentPortfolio.Models;
using InvestmentPortfolio.Services;
using Microsoft.EntityFrameworkCore;

namespace InvestmentPortfolio.ViewModels;

public class AssetsViewModel : ViewModelBase
{
    private readonly InvestmentDbContext _context;
    private readonly IDialogService _dialogService;
    private Asset? _selectedAsset;
    private AssetTypeItem _selectedAssetType;
    private string _ticker = string.Empty;
    private string _name = string.Empty;
    private string _currency = "RUB";
    private string _currentPriceText = "0";
    private string _statusMessage = string.Empty;

    public AssetsViewModel(InvestmentDbContext context, IDialogService dialogService)
    {
        _context = context;
        _dialogService = dialogService;
        AssetTypes = Enum.GetValues<AssetType>()
            .Select(type => new AssetTypeItem(type, type.ToDisplayName()))
            .ToList();
        _selectedAssetType = AssetTypes[0];

        SaveAssetCommand = new RelayCommand(SaveAsset);
        NewAssetCommand = new RelayCommand(ClearForm);
        DeleteAssetCommand = new RelayCommand(DeleteAsset, () => SelectedAsset is not null);

        LoadAssets();
    }

    public override string Title => "Активы";

    public ObservableCollection<Asset> Assets { get; } = [];

    public IReadOnlyList<AssetTypeItem> AssetTypes { get; }

    public ICommand SaveAssetCommand { get; }

    public ICommand NewAssetCommand { get; }

    public ICommand DeleteAssetCommand { get; }

    public Asset? SelectedAsset
    {
        get => _selectedAsset;
        set
        {
            if (SetProperty(ref _selectedAsset, value))
            {
                FillForm(value);
            }
        }
    }

    public AssetTypeItem SelectedAssetType
    {
        get => _selectedAssetType;
        set => SetProperty(ref _selectedAssetType, value);
    }

    public string Ticker
    {
        get => _ticker;
        set => SetProperty(ref _ticker, value);
    }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string Currency
    {
        get => _currency;
        set => SetProperty(ref _currency, value);
    }

    public string CurrentPriceText
    {
        get => _currentPriceText;
        set => SetProperty(ref _currentPriceText, value);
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
    }

    private void SaveAsset()
    {
        var ticker = Ticker.Trim().ToUpperInvariant();
        var name = Name.Trim();
        var currency = Currency.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(ticker) || string.IsNullOrWhiteSpace(name))
        {
            _dialogService.ShowError("Укажите тикер и название актива.");
            return;
        }

        if (ticker.Length > 20 || name.Length > 150)
        {
            _dialogService.ShowError("Тикер не должен превышать 20 символов, название — 150 символов.");
            return;
        }

        if (currency.Length != 3 || !currency.All(char.IsAsciiLetter))
        {
            _dialogService.ShowError("Код валюты должен состоять из трёх букв, например RUB или USD.");
            return;
        }

        if (!DecimalInput.TryParseNonNegative(CurrentPriceText, out var currentPrice))
        {
            _dialogService.ShowError(
                "Текущая цена должна быть неотрицательным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
            return;
        }

        var selectedId = SelectedAsset?.Id ?? 0;
        if (_context.Assets.AsNoTracking().Any(asset => asset.Ticker == ticker && asset.Id != selectedId))
        {
            _dialogService.ShowError($"Актив с тикером {ticker} уже существует.");
            return;
        }

        Asset asset;
        if (selectedId == 0)
        {
            asset = new Asset();
            _context.Assets.Add(asset);
        }
        else
        {
            asset = _context.Assets.Single(item => item.Id == selectedId);
        }

        asset.Ticker = ticker;
        asset.Name = name;
        asset.Type = SelectedAssetType.Value;
        asset.Currency = currency;
        asset.CurrentPrice = currentPrice;

        try
        {
            _context.SaveChanges();
            LoadAssets();
            SelectedAsset = Assets.Single(item => item.Id == asset.Id);
            StatusMessage = $"Актив {asset.Ticker} сохранён.";
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
            _dialogService.ShowError("Не удалось сохранить актив. Проверьте введённые данные.");
        }
    }

    private void DeleteAsset()
    {
        if (SelectedAsset is null)
        {
            return;
        }

        if (_context.Transactions.Any(transaction => transaction.AssetId == SelectedAsset.Id)
            || _context.ExchangeOrders.Any(order => order.AssetId == SelectedAsset.Id))
        {
            _dialogService.ShowError("Нельзя удалить актив, по которому есть операции или заявки. Сначала удалите связанные записи.");
            return;
        }

        if (!_dialogService.Confirm($"Удалить актив {SelectedAsset.Ticker}?", "Удаление актива"))
        {
            return;
        }

        try
        {
            _context.Assets.Remove(SelectedAsset);
            _context.SaveChanges();
            var ticker = SelectedAsset.Ticker;
            ClearForm();
            LoadAssets();
            StatusMessage = $"Актив {ticker} удалён.";
        }
        catch (DbUpdateException)
        {
            _context.ChangeTracker.Clear();
            _dialogService.ShowError("Не удалось удалить актив. Обновите список и повторите попытку.");
        }
    }

    private void ClearForm()
    {
        SelectedAsset = null;
        Ticker = string.Empty;
        Name = string.Empty;
        SelectedAssetType = AssetTypes[0];
        Currency = "RUB";
        CurrentPriceText = "0";
        StatusMessage = string.Empty;
    }

    private void FillForm(Asset? asset)
    {
        if (asset is null)
        {
            return;
        }

        Ticker = asset.Ticker;
        Name = asset.Name;
        SelectedAssetType = AssetTypes.Single(item => item.Value == asset.Type);
        Currency = asset.Currency;
        CurrentPriceText = asset.CurrentPrice.ToString("0.######");
        StatusMessage = string.Empty;
    }

    public override void Dispose()
    {
        _context.Dispose();
        base.Dispose();
    }
}
