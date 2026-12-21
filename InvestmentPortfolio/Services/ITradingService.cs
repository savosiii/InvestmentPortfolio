// Назначение: Определяет операции биржевой торговли.
using InvestmentPortfolio.Models;

namespace InvestmentPortfolio.Services;

public interface ITradingService
{
    ServiceResult PlaceOrder(
        int assetId,
        OrderSide side,
        OrderType type,
        decimal quantity,
        decimal? limitPrice = null);

    ServiceResult CancelOrder(int orderId);
}
