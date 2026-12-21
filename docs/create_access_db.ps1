# Назначение: Создаёт базу Microsoft Access и заполняет её таблицами проекта.
$ErrorActionPreference = 'Stop'

$dbPath = 'C:\C#\InvestmentPortfolio\docs\InvestmentPortfolio.accdb'
if (Test-Path $dbPath) { Remove-Item $dbPath -Force }

$statements = @(
    'CREATE TABLE [Users] (
        [Id] COUNTER,
        [Username] TEXT(30) NOT NULL,
        [NormalizedUsername] TEXT(30) NOT NULL,
        [PasswordHash] TEXT(88) NOT NULL,
        [PasswordSalt] TEXT(44) NOT NULL,
        [IsAdministrator] BIT NOT NULL,
        [IsBlocked] BIT NOT NULL,
        [CreatedAt] DATETIME NOT NULL,
        CONSTRAINT [pk_Users] PRIMARY KEY ([Id])
    )',
    'CREATE UNIQUE INDEX [ux_Users_NormalizedUsername] ON [Users] ([NormalizedUsername])',

    'CREATE TABLE [Assets] (
        [Id] COUNTER,
        [Ticker] TEXT(20) NOT NULL,
        [Name] TEXT(150) NOT NULL,
        [Type] TEXT(30) NOT NULL,
        [Currency] TEXT(3) NOT NULL,
        [CurrentPrice] CURRENCY NOT NULL,
        CONSTRAINT [pk_Assets] PRIMARY KEY ([Id])
    )',
    'CREATE UNIQUE INDEX [ux_Assets_Ticker] ON [Assets] ([Ticker])',

    'CREATE TABLE [Transactions] (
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
    )',
    'CREATE INDEX [ix_Transactions_TradeGroupId] ON [Transactions] ([TradeGroupId])',
    'ALTER TABLE [Transactions] ADD CONSTRAINT [fk_Transactions_Asset] FOREIGN KEY ([AssetId]) REFERENCES [Assets] ([Id])',
    'ALTER TABLE [Transactions] ADD CONSTRAINT [fk_Transactions_User] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id])',
    'ALTER TABLE [Transactions] ADD CONSTRAINT [fk_Transactions_Counterparty] FOREIGN KEY ([CounterpartyUserId]) REFERENCES [Users] ([Id])',

    'CREATE TABLE [PortfolioTargets] (
        [Id] COUNTER,
        [UserId] LONG NOT NULL,
        [AssetId] LONG NOT NULL,
        [TargetAllocationPercent] DOUBLE NOT NULL,
        CONSTRAINT [pk_PortfolioTargets] PRIMARY KEY ([Id])
    )',
    'CREATE UNIQUE INDEX [ux_PortfolioTargets_UserAsset] ON [PortfolioTargets] ([UserId], [AssetId])',

    "INSERT INTO [Users] ([Username],[NormalizedUsername],[PasswordHash],[PasswordSalt],[IsAdministrator],[IsBlocked],[CreatedAt])
        VALUES ('admin','ADMIN','PBKDF2-HASH-PLACEHOLDER','PBKDF2-SALT-PLACEHOLDER',TRUE,FALSE,#12/16/2026#)",

    "INSERT INTO [Assets] ([Ticker],[Name],[Type],[Currency],[CurrentPrice]) VALUES ('SBER','Сбербанк','Stock','RUB',305.40)",
    "INSERT INTO [Assets] ([Ticker],[Name],[Type],[Currency],[CurrentPrice]) VALUES ('LKOH','Лукойл','Stock','RUB',7450)",
    "INSERT INTO [Assets] ([Ticker],[Name],[Type],[Currency],[CurrentPrice]) VALUES ('YDEX','Яндекс','Stock','RUB',4320)",
    "INSERT INTO [Assets] ([Ticker],[Name],[Type],[Currency],[CurrentPrice]) VALUES ('SU26238RMFS4','ОФЗ 26238','Bond','RUB',712.50)",

    "INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (1,1,'Buy',#08/16/2026#,20,268.30,5,'')",
    "INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (1,1,'Sell',#11/16/2026#,4,296.10,2,'')",
    "INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (2,1,'Buy',#09/16/2026#,2,6980,12,'')",
    "INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (3,1,'Buy',#10/16/2026#,3,3890,8,'')",
    "INSERT INTO [Transactions] ([AssetId],[UserId],[Type],[Date],[Quantity],[Price],[Commission],[Comment]) VALUES (4,1,'Buy',#11/26/2026#,10,680,4,'')",

    'INSERT INTO [PortfolioTargets] ([UserId],[AssetId],[TargetAllocationPercent]) VALUES (1,1,40)',
    'INSERT INTO [PortfolioTargets] ([UserId],[AssetId],[TargetAllocationPercent]) VALUES (1,2,30)',
    'INSERT INTO [PortfolioTargets] ([UserId],[AssetId],[TargetAllocationPercent]) VALUES (1,3,30)'
)

# Сохранённые запросы (DAO не поддерживает CREATE VIEW, используем QueryDefs)
$queries = @(
    @{
        Name = 'qryAvailableQuantity'
        SQL  = 'SELECT [UserId], [AssetId], SUM(IIf([Type]="Buy",[Quantity],-[Quantity])) AS [AvailableQuantity]
                FROM [Transactions]
                GROUP BY [UserId], [AssetId]'
    },
    @{
        Name = 'qryPortfolioPositions'
        SQL  = 'SELECT U.[Username], A.[Ticker], A.[Name],
                    SUM(IIf(T.[Type]="Buy",T.[Quantity],-T.[Quantity])) AS [Quantity],
                    A.[CurrentPrice],
                    SUM(IIf(T.[Type]="Buy",T.[Quantity],-T.[Quantity])) * A.[CurrentPrice] AS [MarketValue]
                FROM ([Transactions] AS T
                INNER JOIN [Assets] AS A ON T.[AssetId] = A.[Id])
                INNER JOIN [Users] AS U ON T.[UserId] = U.[Id]
                GROUP BY U.[Username], A.[Ticker], A.[Name], A.[CurrentPrice]'
    }
)

$access = New-Object -ComObject Access.Application
try {
    $access.NewCurrentDatabase($dbPath)
    $db = $access.CurrentDb()

    # dbFailOnError = 128
    $index = 0
    foreach ($sql in $statements) {
        $index++
        try {
            $db.Execute($sql, 128)
        }
        catch {
            $preview = ($sql -replace '\s+', ' ').Substring(0, [Math]::Min(80, $sql.Length))
            Write-Output "ОШИБКА в запросе #${index}: $preview"
            Write-Output "Причина: $($_.Exception.Message)"
            throw
        }
    }

    # Связи PortfolioTargets с каскадным удалением — через DAO,
    # т.к. SQL-парсер не принимает ON DELETE CASCADE. 4096 = dbRelationDeleteCascade
    foreach ($link in @(
        @{ Name = 'fk_PortfolioTargets_User';  Table = 'Users';  ForeignTable = 'PortfolioTargets'; Field = 'Id'; ForeignField = 'UserId' },
        @{ Name = 'fk_PortfolioTargets_Asset'; Table = 'Assets'; ForeignTable = 'PortfolioTargets'; Field = 'Id'; ForeignField = 'AssetId' }
    )) {
        $relation = $db.CreateRelation($link.Name, $link.Table, $link.ForeignTable, 4096)
        $field = $relation.CreateField($link.Field)
        $field.ForeignName = $link.ForeignField
        $relation.Fields.Append($field)
        $db.Relations.Append($relation)
    }

    foreach ($query in $queries) {
        $db.CreateQueryDef($query.Name, $query.SQL) | Out-Null
    }

    Write-Output "Создано: $dbPath"
    Write-Output ''
    Write-Output 'Проверка содержимого:'
    foreach ($name in 'Users','Assets','Transactions','PortfolioTargets','qryAvailableQuantity','qryPortfolioPositions') {
        $rs = $db.OpenRecordset("SELECT COUNT(*) AS N FROM [$name]")
        Write-Output (" - {0}: {1} записей" -f $name, $rs.Fields.Item('N').Value)
        $rs.Close()
    }

    Write-Output ''
    Write-Output 'Связи (Relationships):'
    foreach ($rel in $db.Relations) {
        Write-Output (" - {0}: {1} -> {2}" -f $rel.Name, $rel.Table, $rel.ForeignTable)
    }

    $access.CloseCurrentDatabase()
}
finally {
    $access.Quit()
    [System.Runtime.InteropServices.Marshal]::ReleaseComObject($access) | Out-Null
}
