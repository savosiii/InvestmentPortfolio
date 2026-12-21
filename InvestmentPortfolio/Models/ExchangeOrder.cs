// Назначение: Описывает модель данных «ExchangeOrder» приложения.
namespace InvestmentPortfolio.Models;

public enum OrderSide
{
    Buy,
    Sell
}

public enum OrderType
{
    Market,
    Limit
}

public enum OrderStatus
{
    Open,
    PartiallyFilled,
    Filled,
    Cancelled
}

public class ExchangeOrder
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public User User { get; set; } = null!;

    public int AssetId { get; set; }

    public Asset Asset { get; set; } = null!;

    public OrderSide Side { get; set; }

    public OrderType Type { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Open;

    public decimal Quantity { get; set; }

    public decimal RemainingQuantity { get; set; }

    public decimal? LimitPrice { get; set; }

    public decimal ExecutedValue { get; set; }

    public decimal CommissionPaid { get; set; }

    public DateTime CreatedAt { get; set; }

    public List<InvestmentTransaction> Transactions { get; set; } = [];

    public decimal ExecutedQuantity => Quantity - RemainingQuantity;

    public decimal? AveragePrice => ExecutedQuantity > 0
        ? ExecutedValue / ExecutedQuantity
        : null;

    public bool IsActive => Status is OrderStatus.Open or OrderStatus.PartiallyFilled;

    public string SideName => Side == OrderSide.Buy ? "Покупка" : "Продажа";

    public string TypeName => Type == OrderType.Market ? "Рыночная" : "Лимитная";

    public string StatusName => Status switch
    {
        OrderStatus.Open => "В стакане",
        OrderStatus.PartiallyFilled => "Частично исполнена",
        OrderStatus.Filled => "Исполнена",
        OrderStatus.Cancelled => ExecutedQuantity > 0 ? "Частично исполнена, остаток отменён" : "Отменена",
        _ => string.Empty
    };
}

public class OrderSideItem(OrderSide value, string name)
{
    public OrderSide Value { get; } = value;

    public string Name { get; } = name;
}

public class OrderTypeItem(OrderType value, string name)
{
    public OrderType Value { get; } = value;

    public string Name { get; } = name;
}
