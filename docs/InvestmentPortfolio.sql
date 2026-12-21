-- Назначение: Определяет структуру проекта приложения и его зависимости.
-- ============================================================
-- InvestmentPortfolio — схема базы данных для Microsoft Access
-- Выполнять запросы по одному: Создание → Конструктор запросов
-- → закрыть окно выбора таблиц → режим SQL → вставить → Выполнить
-- ============================================================

-- 1. Таблица пользователей
CREATE TABLE [Users] (
    [Id] COUNTER,
    [Username] TEXT(30) NOT NULL,
    [NormalizedUsername] TEXT(30) NOT NULL,
    [PasswordHash] TEXT(88) NOT NULL,
    [PasswordSalt] TEXT(44) NOT NULL,
    [IsAdministrator] BIT NOT NULL,
    [IsBlocked] BIT NOT NULL,
    [CreatedAt] DATETIME NOT NULL,
    CONSTRAINT [pk_Users] PRIMARY KEY ([Id])
);

-- 2. Уникальный индекс по нормализованному имени
CREATE UNIQUE INDEX [ux_Users_NormalizedUsername] ON [Users] ([NormalizedUsername]);

-- 3. Таблица активов
CREATE TABLE [Assets] (
    [Id] COUNTER,
    [Ticker] TEXT(20) NOT NULL,
    [Name] TEXT(150) NOT NULL,
    [Type] TEXT(30) NOT NULL,
    [Currency] TEXT(3) NOT NULL,
    [CurrentPrice] CURRENCY NOT NULL,
    CONSTRAINT [pk_Assets] PRIMARY KEY ([Id])
);

-- 4. Уникальный индекс по тикеру
CREATE UNIQUE INDEX [ux_Assets_Ticker] ON [Assets] ([Ticker]);

-- 5. Таблица операций
CREATE TABLE [Transactions] (
    [Id] COUNTER,
    [AssetId] LONG NOT NULL,
    [UserId] LONG NOT NULL,
    [CounterpartyUserId] LONG,
    [TradeGroupId] GUID,
    [Type] TEXT(10) NOT NULL,
    [Date] DATETIME NOT NULL,
    [Quantity] DOUBLE NOT NULL,
    [Price] CURRENCY NOT NULL,
    [Commission] CURRENCY NOT NULL,
    [Comment] LONGTEXT,
    CONSTRAINT [pk_Transactions] PRIMARY KEY ([Id])
);

-- 6. Индекс по группе сделки
CREATE INDEX [ix_Transactions_TradeGroupId] ON [Transactions] ([TradeGroupId]);

-- 7. Таблица целевых долей портфеля
CREATE TABLE [PortfolioTargets] (
    [Id] COUNTER,
    [UserId] LONG NOT NULL,
    [AssetId] LONG NOT NULL,
    [TargetAllocationPercent] DOUBLE NOT NULL,
    CONSTRAINT [pk_PortfolioTargets] PRIMARY KEY ([Id])
);

-- 8. Уникальный индекс: одна целевая доля на пару пользователь–актив
CREATE UNIQUE INDEX [ux_PortfolioTargets_UserAsset] ON [PortfolioTargets] ([UserId], [AssetId]);

-- 9. Связь: операция принадлежит активу
ALTER TABLE [Transactions] ADD CONSTRAINT [fk_Transactions_Asset]
    FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([Id]);

-- 10. Связь: операция принадлежит пользователю
ALTER TABLE [Transactions] ADD CONSTRAINT [fk_Transactions_User]
    FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]);

-- 11. Связь: контрагент сделки — другой пользователь
ALTER TABLE [Transactions] ADD CONSTRAINT [fk_Transactions_Counterparty]
    FOREIGN KEY ([CounterpartyUserId]) REFERENCES [Users] ([Id]);

-- 12. Связь: целевая доля принадлежит пользователю
ALTER TABLE [PortfolioTargets] ADD CONSTRAINT [fk_PortfolioTargets_User]
    FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]);

-- 13. Связь: целевая доля ссылается на актив
ALTER TABLE [PortfolioTargets] ADD CONSTRAINT [fk_PortfolioTargets_Asset]
    FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([Id]);

-- Каскадное удаление для связей 12–13 включается вручную:
-- Схема данных → двойной щелчок по линии связи →
-- «Обеспечение целостности данных» → «Каскадное удаление связанных записей».

-- ============================================================
-- Начальные данные
-- ============================================================

-- 14. Администратор (хеш пароля — заглушка, реальный хеш считает приложение)
INSERT INTO [Users] ([Username],[NormalizedUsername],[PasswordHash],[PasswordSalt],[IsAdministrator],[IsBlocked],[CreatedAt])
VALUES ('admin','ADMIN','PBKDF2-HASH-PLACEHOLDER','PBKDF2-SALT-PLACEHOLDER',TRUE,FALSE,#12/16/2026#);

-- 15–18. Активы
INSERT INTO [Assets] ([Ticker],[Name],[Type],[Currency],[CurrentPrice]) VALUES ('SBER','Сбербанк','Stock','RUB',305.40);
INSERT INTO [Assets] ([Ticker],[Name],[Type],[Currency],[CurrentPrice]) VALUES ('LKOH','Лукойл','Stock','RUB',7450);
INSERT INTO [Assets] ([Ticker],[Name],[Type],[Currency],[CurrentPrice]) VALUES ('YDEX','Яндекс','Stock','RUB',4320);
INSERT INTO [Assets] ([Ticker],[Name],[Type],[Currency],[CurrentPrice]) VALUES ('SU26238RMFS4','ОФЗ 26238','Bond','RUB',712.50);

-- 19–23. Операции администратора
INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (1,1,'Buy',#08/16/2026#,20,268.30,5,'');
INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (1,1,'Sell',#11/16/2026#,4,296.10,2,'');
INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (2,1,'Buy',#09/16/2026#,2,6980,12,'');
INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (3,1,'Buy',#10/16/2026#,3,3890,8,'');
INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (4,1,'Buy',#11/26/2026#,10,680,4,'');

-- 24–26. Целевые доли портфеля
INSERT INTO [PortfolioTargets] ([UserId],[AssetId],[TargetAllocationPercent]) VALUES (1,1,40);
INSERT INTO [PortfolioTargets] ([UserId],[AssetId],[TargetAllocationPercent]) VALUES (1,2,30);
INSERT INTO [PortfolioTargets] ([UserId],[AssetId],[TargetAllocationPercent]) VALUES (1,3,30);

-- ============================================================
-- Запросы (сохранить под именами qryAvailableQuantity
-- и qryPortfolioPositions через «Сохранить»)
-- ============================================================

-- 27. Остаток каждого актива у каждого пользователя
SELECT [UserId], [AssetId],
    SUM(IIf([Type]='Buy',[Quantity],-[Quantity])) AS [AvailableQuantity]
FROM [Transactions]
GROUP BY [UserId], [AssetId];

-- 28. Позиции портфеля с текущей стоимостью
SELECT U.[Username], A.[Ticker], A.[Name],
    SUM(IIf(T.[Type]='Buy',T.[Quantity],-T.[Quantity])) AS [Quantity],
    A.[CurrentPrice],
    SUM(IIf(T.[Type]='Buy',T.[Quantity],-T.[Quantity])) * A.[CurrentPrice] AS [MarketValue]
FROM ([Transactions] AS T
INNER JOIN [Assets] AS A ON T.[AssetId] = A.[Id])
INNER JOIN [Users] AS U ON T.[UserId] = U.[Id]
GROUP BY U.[Username], A.[Ticker], A.[Name], A.[CurrentPrice];
