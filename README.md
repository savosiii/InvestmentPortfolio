# Электронная система учёта личных инвестиций и портфеля

Курсовой проект по дисциплине «Разработка программных модулей» ВКИ НГУ. Настольное приложение позволяет вести справочник инвестиционных активов, регистрировать покупки и продажи, а также оценивать стоимость и результат портфеля.

## Возможности

- добавление, изменение и удаление акций, облигаций, фондов, валюты и других активов;
- учёт покупок и продаж с датой, количеством, ценой и комиссией;
- проверка доступного количества актива при продаже;
- расчёт вложенных средств, рыночной стоимости, финансового результата и доходности;
- отображение структуры портфеля по рыночной стоимости;
- линейный график вложений нарастающим итогом с датами операций;
- переключение между светлой и тёмной темой без перезапуска;
- локальное хранение данных и автоматическое применение миграций при запуске.

## Интерфейс

### Обзор портфеля

![Обзор портфеля](docs/images/dashboard.png)

### Тёмная тема

![Тёмная тема](docs/images/dark-theme.png)

### Динамика вложений

![Динамика вложений](docs/images/dynamics.png)

### Справочник активов

![Справочник активов](docs/images/assets.png)

### История операций

![История операций](docs/images/transactions.png)

## Технологии

- .NET 8 и Windows Presentation Foundation;
- MVVM, Data Binding и `UserControl`;
- `RelayCommand : ICommand`;
- Entity Framework Core 8 и SQLite;
- Dependency Injection;
- xUnit;
- GitHub Actions.

## Архитектура

```text
InvestmentPortfolio/
├── Commands/       # RelayCommand
├── Converters/     # Преобразование финансового результата в цвет
├── Data/           # DbContext, миграции и начальные данные
├── Models/         # Asset, InvestmentTransaction и перечисления
├── Services/       # DI-фабрика, диалоги и PortfolioCalculator
├── ViewModels/     # состояние экранов и команды
└── Views/          # UserControl и XAML-привязки
InvestmentPortfolio.Tests/
└── PortfolioCalculatorTests.cs
```

ViewModel не создают экраны напрямую: связь между ViewModel и `UserControl` задаётся через `DataTemplate` в `App.xaml`. Навигация использует шаблон **«Фабричный метод»**: `ViewModelFactory` получает нужную ViewModel из DI-контейнера. Работа с базой выполняется через `InvestmentDbContext` во ViewModel.

## Финансовые показатели

- **Вложено** — сумма всех покупок за всё время с учётом комиссий. Продажи не уменьшают этот показатель: он отражает исторический объём вложений, а не стоимость текущих позиций.
- **Текущая стоимость** — остаток количества по каждому активу, умноженный на его текущую цену.
- **Финансовый результат** — текущая стоимость плюс выручка от продаж за вычетом стоимости покупок и всех комиссий. Таким образом учитываются и реализованный, и нереализованный результат.
- **Доходность** — финансовый результат, делённый на сумму вложенных средств и умноженный на 100%.
- **Средняя цена** — стоимость всех покупок с комиссией, делённая на купленное количество.
- **Динамика вложений** — нарастающий нетто-итог: покупки увеличивают сумму, а выручка от продаж уменьшает её.

## Запуск

Для приложения нужна Windows и .NET 8. Для сборки решения `.slnx` используется .NET SDK 10 или новее; в GitHub Actions установлен .NET 10.

```bash
dotnet restore InvestmentPortfolio.slnx
dotnet run --project InvestmentPortfolio/InvestmentPortfolio.csproj
```

При первом запуске создаётся база и добавляются демонстрационные данные. Файл базы находится в:

```text
%LOCALAPPDATA%\InvestmentPortfolio\portfolio.db
```

Путь можно переопределить переменной окружения `INVESTMENT_DB_PATH`.

## Миграции

Миграции применяются автоматически при запуске через `Database.MigrateAsync()`. Для ручной работы с EF Core:

```bash
dotnet tool restore
dotnet ef database update --project InvestmentPortfolio/InvestmentPortfolio.csproj
```

Создание новой миграции после изменения модели:

```bash
dotnet ef migrations add MigrationName --project InvestmentPortfolio/InvestmentPortfolio.csproj --output-dir Data/Migrations
```

## Тесты

```bash
dotnet test InvestmentPortfolio.slnx --configuration Release
```

Тесты покрывают расчёт покупки с комиссией, покупки и продажи, закрытой позиции и долей активов в портфеле.

## CI

Workflow `.github/workflows/build.yml` запускается для push и pull request в `main`/`master`. На Windows-агенте выполняются восстановление зависимостей, Release-сборка и тесты.
