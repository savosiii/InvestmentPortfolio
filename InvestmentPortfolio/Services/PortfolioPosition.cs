// Назначение: Хранит рассчитанные показатели позиции актива в портфеле.
using System.ComponentModel;

namespace InvestmentPortfolio.Services;

public class PortfolioPosition : INotifyPropertyChanged
{
    private decimal _targetAllocationPercent;
    private bool _targetsConfigured;

    public event PropertyChangedEventHandler? PropertyChanged;

    public required int AssetId { get; init; }

    public required string Ticker { get; init; }

    public required string Name { get; init; }

    public decimal Quantity { get; init; }

    public decimal AveragePrice { get; init; }

    public decimal CurrentPrice { get; init; }

    public decimal MarketValue { get; init; }

    public decimal FinancialResult { get; init; }

    public decimal ReturnPercent { get; init; }

    public decimal AllocationPercent { get; set; }

    public decimal PortfolioValue { get; set; }

    public decimal TargetAllocationPercent
    {
        get => _targetAllocationPercent;
        set
        {
            if (_targetAllocationPercent == value)
            {
                return;
            }

            _targetAllocationPercent = value;
            OnPropertyChanged(nameof(TargetAllocationPercent));
            OnPropertyChanged(nameof(DeviationPercent));
            OnPropertyChanged(nameof(TargetMarketValue));
            OnPropertyChanged(nameof(RebalanceAmount));
            OnPropertyChanged(nameof(DeviationDisplay));
            OnPropertyChanged(nameof(RebalanceDisplay));
            OnPropertyChanged(nameof(RebalanceDisplayAmount));
        }
    }

    public bool TargetsConfigured
    {
        get => _targetsConfigured;
        set
        {
            if (_targetsConfigured == value)
            {
                return;
            }

            _targetsConfigured = value;
            OnPropertyChanged(nameof(TargetsConfigured));
            OnPropertyChanged(nameof(DeviationDisplay));
            OnPropertyChanged(nameof(RebalanceDisplay));
            OnPropertyChanged(nameof(RebalanceDisplayAmount));
        }
    }

    public decimal DeviationPercent => AllocationPercent - TargetAllocationPercent;

    public decimal TargetMarketValue => PortfolioValue * TargetAllocationPercent / 100;

    public decimal RebalanceAmount => TargetMarketValue - MarketValue;

    public string DeviationDisplay => TargetsConfigured ? DeviationPercent.ToString("0.##") : "—";

    public string RebalanceDisplay => TargetsConfigured ? RebalanceAmount.ToString("N2") : "—";

    public decimal RebalanceDisplayAmount => TargetsConfigured ? RebalanceAmount : 0;

    private void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
