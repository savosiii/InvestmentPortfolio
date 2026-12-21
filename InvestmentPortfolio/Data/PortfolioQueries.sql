-- Назначение: SQL-запросы для получения сводных данных инвестиционного портфеля.
-- Запросы рассчитаны на SQLite.
-- @UserId, @AssetId, @DateFrom и @DateTo — параметры, а не подставляемый текст.

-- Все активы по алфавиту.
SELECT Id, Ticker, Name, Type, Currency, CurrentPrice
FROM Assets
ORDER BY Ticker;

-- Остаток выбранного актива у пользователя.
SELECT COALESCE(SUM(
    CASE Type
        WHEN 'Buy' THEN CAST(Quantity AS REAL)
        ELSE -CAST(Quantity AS REAL)
    END), 0) AS AvailableQuantity
FROM Transactions
WHERE UserId = @UserId
  AND AssetId = @AssetId;

-- Позиции портфеля с текущей стоимостью и финансовым результатом.
WITH Balances AS (
    SELECT
        AssetId,
        SUM(CASE Type
            WHEN 'Buy' THEN CAST(Quantity AS REAL)
            ELSE -CAST(Quantity AS REAL)
        END) AS Quantity,
        SUM(CASE Type
            WHEN 'Buy' THEN -(CAST(Quantity AS REAL) * CAST(Price AS REAL) + CAST(Commission AS REAL))
            ELSE CAST(Quantity AS REAL) * CAST(Price AS REAL) - CAST(Commission AS REAL)
        END) AS CashResult,
        SUM(CASE WHEN Type = 'Buy'
            THEN CAST(Quantity AS REAL) * CAST(Price AS REAL) + CAST(Commission AS REAL)
            ELSE 0
        END) AS TotalBought,
        SUM(CASE WHEN Type = 'Buy' THEN CAST(Quantity AS REAL) ELSE 0 END) AS BoughtQuantity
    FROM Transactions
    WHERE UserId = @UserId
    GROUP BY AssetId
)
SELECT
    a.Id AS AssetId,
    a.Ticker,
    a.Name,
    b.Quantity,
    b.TotalBought / NULLIF(b.BoughtQuantity, 0) AS AveragePrice,
    a.CurrentPrice,
    b.Quantity * CAST(a.CurrentPrice AS REAL) AS MarketValue,
    b.Quantity * CAST(a.CurrentPrice AS REAL) + b.CashResult AS FinancialResult,
    COALESCE(t.TargetAllocationPercent, 0) AS TargetAllocationPercent
FROM Balances b
JOIN Assets a ON a.Id = b.AssetId
LEFT JOIN PortfolioTargets t
    ON t.AssetId = b.AssetId AND t.UserId = @UserId
ORDER BY a.Ticker;

-- История операций с названием актива и контрагентом.
SELECT
    tr.Id,
    tr.Date,
    a.Ticker,
    a.Name AS AssetName,
    tr.Type,
    tr.Quantity,
    tr.Price,
    tr.Commission,
    tr.Comment,
    u.Username AS Counterparty,
    tr.TradeGroupId
FROM Transactions tr
JOIN Assets a ON a.Id = tr.AssetId
LEFT JOIN Users u ON u.Id = tr.CounterpartyUserId
WHERE tr.UserId = @UserId
  AND (@DateFrom IS NULL OR date(tr.Date) >= date(@DateFrom))
  AND (@DateTo IS NULL OR date(tr.Date) <= date(@DateTo))
ORDER BY tr.Date DESC, tr.Id DESC;

-- Пары покупка/продажа, созданные сделкой между пользователями.
SELECT
    tr.TradeGroupId,
    tr.Date,
    a.Ticker,
    seller.Username AS Seller,
    buyer.Username AS Buyer,
    tr.Quantity,
    tr.Price,
    tr.Commission
FROM Transactions tr
JOIN Assets a ON a.Id = tr.AssetId
JOIN Users seller ON seller.Id = tr.UserId AND tr.Type = 'Sell'
JOIN Users buyer ON buyer.Id = tr.CounterpartyUserId
WHERE tr.TradeGroupId IS NOT NULL
ORDER BY tr.Date DESC, tr.TradeGroupId;
