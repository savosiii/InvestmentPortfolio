[← Оглавление](README.md)

# 07. ViewModel обзора и биржи

В этой главе разобраны два экранных класса: **`DashboardViewModel`** обслуживает вкладку «Обзор портфеля» (сводные карточки, таблица позиций, целевые доли, круговая диаграмма и график вложений), а **`TradingViewModel`** — вкладку «Биржа» (инструменты, стакан, последние сделки, форма заявки и список своих заявок). Оба наследуются от `ViewModelBase`, получают зависимости через конструктор и не содержат разметки: XAML привязывается к их свойствам и командам.

> **Как читать главу.** Сначала — «Назначение и роль», затем построчный разбор: блоки кода пронумерованы так же, как в исходнике, и под каждым блоком по строкам (или по логическим группам строк) объяснено, что происходит и зачем. В конце каждого файла — «Тонкие места» и «Что спросят на защите», а в самом конце главы — общие вопросы по обоим классам.

## Два экрана в двух словах

| | `DashboardViewModel` | `TradingViewModel` |
|---|---|---|
| Экран | «Обзор портфеля» | «Биржа» |
| Что показывает | карточки «Вложено», «Текущая стоимость», «Финансовый результат», «Доходность»; таблицу позиций с целевыми долями и ребалансировкой; круговую диаграмму структуры; график динамики вложений | брокерский счёт и резерв; инструменты с доступным количеством; стакан `Bids`/`Asks`; последние сделки; форму заявки с оценкой; список своих заявок |
| Что читает из БД | активы и **свои** операции, свои целевые веса | все активы, свой баланс, общий стакан, свои заявки, биржевые сделки по выбранному активу |
| Команды | `RefreshCommand`, `SaveTargetsCommand` | `PlaceOrderCommand`, `CancelOrderCommand`, `RefreshCommand` |
| Кто считает | `PortfolioCalculator`, `PortfolioPosition` | `TradingService`, `ExchangeRules`, `InvestmentDbContext.GetAvailableCash` / `GetTradableQuantity` |
| Что важно на защите | часть свойств вычисляемая, уведомления об изменениях отправляются вручную; карточка «Вложено» и график «Вложено» считаются по-разному | форма хранит ввод строками; после каждого действия вызывается `Reload()`; оценка заявки приблизительная |

## Общие механизмы, которые используются в обоих классах

Чтобы не повторять одно и то же в каждом свойстве, сначала коротко о базе.

- **`ViewModelBase`** (файл `ViewModels/ViewModelBase.cs`) реализует `INotifyPropertyChanged` и `IDisposable`. `INotifyPropertyChanged` — это интерфейс с единственным событием `PropertyChanged`: ViewModel кричит «свойство `X` изменилось!», а WPF-привязка перечитывает `X` и обновляет элемент управления. Без этого события интерфейс не узнал бы об изменениях.
- **`SetProperty(ref storage, value)`** — вспомогательный метод базы: сравнивает старое значение с новым через `EqualityComparer<T>.Default`, и только если они различаются, записывает новое и вызывает `OnPropertyChanged`. Возвращает `bool`: `true`, если значение действительно изменилось. Поэтому сеттеры пишут `if (SetProperty(...)) { ... }` — побочные действия (загрузка стакана, пересчёт оценки) выполняются только при реальном изменении.
- **`OnPropertyChanged(nameof(...))`** — ручное оповещение. Оно нужно для **вычисляемых** свойств без собственного поля (например, `Spread` или `EstimatedTotal`): WPF сам не догадается, что они зависят от других свойств, поэтому ViewModel обязана сообщить об изменении явно. Атрибут `[CallerMemberName]` позволяет не указывать имя внутри сеттера, но для вычисляемых свойств имя передают вручную.
- **`RelayCommand`** (файл `Commands/RelayCommand.cs`) — простая реализация `ICommand`: хранит делегат действия и необязательный предикат `CanExecute`. Кнопка в XAML привязывается через `Command="{Binding ...Command}"`: WPF сам вызывает `CanExecute` (кнопка серая, если `false`) и `Execute` по нажатию. Событие `CanExecuteChanged` у `RelayCommand` подписано на `CommandManager.RequerySuggested`, поэтому WPF перепроверяет доступность команд при обычных событиях интерфейса (клик, фокус, ввод).
- **`ObservableCollection<T>`** — коллекция, которая сообщает интерфейсу о добавлении/удалении элементов (событие `CollectionChanged`). Поэтому таблицы и выпадающие списки обновляются автоматически, когда ViewModel делает `Clear()` и `Add(...)`. Сами свойства `Positions`, `Assets` и т. п. доступны только для чтения и не переприсваиваются — уведомлять об их изменении не нужно.
- **DI (внедрение зависимостей).** В `App.xaml.cs` зарегистрированы `InvestmentDbContext` (transient — новый экземпляр на каждое разрешение), `UserSession` (singleton), `IDialogService` (singleton), экранные ViewModel (transient) и `MainViewModel` (singleton). `ViewModelFactory` просто запрашивает нужный тип у контейнера. `MainViewModel` при переходе на другую вкладку вызывает `Dispose()` у предыдущей ViewModel, поэтому `Dispose` в конце обоих классов — не формальность: он закрывает контекст БД.
- **Синхронная работа с БД.** Оба класса читают и сохраняют данные синхронно, прямо в UI-потоке. Для локальной SQLite с небольшими объёмами это допустимо; в промышленном приложении такие операции выносили бы в `async`/`Task.Run`, чтобы интерфейс не подвисал.

## `InvestmentPortfolio/ViewModels/DashboardViewModel.cs`

Строк: 356.

### Назначение и роль

`DashboardViewModel` — это «мозг» экрана «Обзор портфеля». Он загружает из базы активы вместе с операциями **текущего пользователя**, передаёт их в `PortfolioCalculator.Calculate`, получает список позиций `PortfolioPosition` и вычисляет сводные показатели: сколько вложено, сколько сейчас стоит портфель, каков финансовый результат и доходность. Он же хранит коллекцию `Positions`, которую показывает таблица, строит данные для круговой диаграммы структуры и линейного графика динамики вложений и управляет целевыми долями: пользователь редактирует их прямо в таблице, а ViewModel сравнивает введённое с сохранённым и записывает в таблицу `PortfolioTargets`. С View он связан привязками из `DashboardView.xaml`, с расчётами — через `PortfolioCalculator` и `PortfolioPosition`, с БД — через `InvestmentDbContext`, с диалогами — через `IDialogService`, с текущим пользователем — через `UserSession`. Создаётся при переходе на вкладку «Обзор» и освобождается при уходе с неё.

### Построчный разбор

#### Строки 1–13. Подключения (`using`)

```csharp
  1  using System.Collections.ObjectModel;
  2  using System.ComponentModel;
  3  using System.Windows.Input;
  4  using InvestmentPortfolio.Commands;
  5  using InvestmentPortfolio.Data;
  6  using InvestmentPortfolio.Models;
  7  using InvestmentPortfolio.Services;
  8  using LiveChartsCore;
  9  using LiveChartsCore.SkiaSharpView;
 10  using LiveChartsCore.SkiaSharpView.Painting;
 11  using Microsoft.EntityFrameworkCore;
 12  using SkiaSharp;
 13
```

- **1** — `System.Collections.ObjectModel`: подключает `ObservableCollection<T>` — коллекцию с уведомлениями об изменениях, на которой построены `Positions`.
- **2** — `System.ComponentModel`: нужен для `PropertyChangedEventArgs` — аргумента события, которое приходит в обработчик `OnPositionPropertyChanged`.
- **3** — `System.Windows.Input`: интерфейс `ICommand` для свойств-команд.
- **4** — `InvestmentPortfolio.Commands`: собственная команда `RelayCommand`.
- **5** — `InvestmentPortfolio.Data`: контекст EF Core `InvestmentDbContext`.
- **6** — `InvestmentPortfolio.Models`: модели, которые упоминаются в коде, — `PortfolioTarget` (цель для записи в БД) и `TransactionType` (разделение покупок и продаж).
- **7** — `InvestmentPortfolio.Services`: `PortfolioCalculator` (расчёт позиций), `PortfolioPosition` (позиция), `IDialogService` (диалоги), `UserSession` (текущий пользователь).
- **8** — `LiveChartsCore`: общие интерфейсы библиотеки `ISeries` (серия графика) и `Axis` (ось).
- **9** — `LiveChartsCore.SkiaSharpView`: конкретные серии `PieSeries<T>` и `LineSeries<T>`, которые рисует SkiaSharp.
- **10** — `LiveChartsCore.SkiaSharpView.Painting`: сплошная «краска» `SolidColorPaint` для линий, заливки, текста и подсказок.
- **11** — `Microsoft.EntityFrameworkCore`: `Include` (подгрузка связанных записей), `AsNoTracking` (чтение без отслеживания) и `DbUpdateException` (ошибка записи в БД).
- **12** — `SkiaSharp`: структура цвета `SKColor`, которой задаются цвета диаграмм.
- **13** — пустая строка-разделитель между `using` и объявлением пространства имён.

#### Строки 14–17. Пространство имён и объявление класса

```csharp
 14  namespace InvestmentPortfolio.ViewModels;
 15
 16  public class DashboardViewModel : ViewModelBase
 17  {
```

- **14** — `namespace InvestmentPortfolio.ViewModels;` — файл относится к пространству имён ViewModel-ей (запись с точкой с запятой — «file-scoped namespace», весь файл находится в этом пространстве имён).
- **15** — пустая строка.
- **16** — `public class DashboardViewModel : ViewModelBase` — публичный класс, наследник `ViewModelBase`. Наследство даёт ему `INotifyPropertyChanged`, методы `SetProperty`/`OnPropertyChanged`, свойство `Title` и виртуальный `Dispose`. Имя класса совпадает с типом, для которого в `App.xaml` объявлен `DataTemplate` с `DashboardView`, — так WPF понимает, какой экран показать.
- **17** — открывающая фигурная скобка тела класса.

#### Строки 18–27. Палитра для круговой диаграммы

```csharp
 18      private static readonly SKColor[] AllocationColors =
 19      [
 20          new SKColor(61, 139, 255),
 21          new SKColor(22, 199, 132),
 22          new SKColor(247, 183, 49),
 23          new SKColor(155, 107, 255),
 24          new SKColor(43, 217, 199),
 25          new SKColor(255, 138, 61)
 26      ];
 27
```

- **18** — `private static readonly SKColor[] AllocationColors =` — закрытое статическое поле-массив цветов. `static` означает, что массив один на весь класс, а не своя копия у каждого экземпляра; `readonly` запрещает присвоить полю другую ссылку (сами элементы массива технически изменяемы, но код их не трогает). `SKColor` — цвет в формате RGB (или RGBA) для SkiaSharp.
- **19–26** — коллекционное выражение C# 12 (`[ ... ]`, аналог `new SKColor[] { ... }`) задаёт шесть цветов: **20** — синий `#3D8BFF`, **21** — зелёный `#16C784`, **22** — жёлтый `#F7B731`, **23** — фиолетовый `#9B6BFF`, **24** — бирюзовый `#2BD9C7`, **25** — оранжевый `#FF8A3D`. Это цвета долей диаграммы; в строке 208 они выбираются по кругу, поэтому при числе позиций больше шести цвета начнут повторяться.
- **27** — пустая строка.

#### Строки 28–44. Поля класса

```csharp
 28      private readonly InvestmentDbContext _context;
 29      private readonly IDialogService _dialogService;
 30      private readonly UserSession _session;
 31      private Dictionary<int, decimal> _savedTargets = new();
 32      private decimal _totalInvested;
 33      private decimal _currentValue;
 34      private decimal _totalProfit;
 35      private decimal _returnPercent;
 36      private int _openPositionsCount;
 37      private ISeries[] _allocationSeries = [];
 38      private ISeries[] _investedSeries = [];
 39      private Axis[] _dateAxes = [];
 40      private Axis[] _valueAxes = [];
 41      private bool _hasOperations;
 42      private decimal _totalTargetPercent;
 43      private string _targetStatusMessage = string.Empty;
 44
```

- **28** — `_context` — контекст EF Core. Через него ViewModel читает активы, операции и целевые веса и сохраняет цели. Приходит из DI; закрывается в `Dispose`.
- **29** — `_dialogService` — сервис диалогов. Через него показываются ошибки и задаётся вопрос «продолжить?». Абстракция `IDialogService` позволяет в автотестах подставить заглушку вместо настоящего `MessageBox` (так сделано в `DashboardViewModelTests`).
- **30** — `_session` — сессия пользователя (singleton). Здесь берётся `CurrentUser!.Id`, чтобы читать и сохранять только данные вошедшего пользователя.
- **31** — `_savedTargets` — словарь «`AssetId` → целевой вес», который сейчас лежит в БД. Это снимок для сравнения с тем, что пользователь ввёл в таблицу. `new()` — сокращённая запись `new Dictionary<int, decimal>()`.
- **32–36** — пять приватных полей-«зеркал» для публичных свойств сводки: `_totalInvested` (вложено), `_currentValue` (текущая стоимость), `_totalProfit` (финансовый результат), `_returnPercent` (доходность в процентах), `_openPositionsCount` (число открытых позиций). Снаружи их можно только читать, а менять — только внутри класса.
- **37–40** — поля для LiveCharts: `_allocationSeries` (серии круговой диаграммы), `_investedSeries` (серия линейного графика), `_dateAxes` (ось X), `_valueAxes` (ось Y). До загрузки — пустые массивы (`[]`); это допустимые «пустые» значения, а не `null`.
- **41** — `_hasOperations` — были ли у пользователя операции (нужно для показа заглушек «Операций пока нет»).
- **42** — `_totalTargetPercent` — сумма введённых целевых весов (выводится рядом с кнопкой сохранения).
- **43** — `_targetStatusMessage` — строка статуса под заголовком таблицы: «Целевые веса сохранены.», «Есть несохранённые изменения.» и т. п.
- **44** — пустая строка перед конструктором.

#### Строки 45–59. Конструктор и заголовок экрана

```csharp
 45      public DashboardViewModel(
 46          InvestmentDbContext context,
 47          IDialogService dialogService,
 48          UserSession session)
 49      {
 50          _context = context;
 51          _dialogService = dialogService;
 52          _session = session;
 53          RefreshCommand = new RelayCommand(RefreshData);
 54          SaveTargetsCommand = new RelayCommand(SaveTargets);
 55          LoadData();
 56      }
 57
 58      public override string Title => "Обзор портфеля";
 59
```

- **45–48** — объявление публичного конструктора. Три параметра — зависимости, которые WPF-приложение передаёт через DI-контейнер: контекст БД, сервис диалогов и сессию.
- **49** — открывающая скобка конструктора.
- **50–52** — сохранение зависимостей в `readonly`-поля. Сделать это можно только в конструкторе, поэтому поля объявлены `readonly`.
- **53** — `RefreshCommand = new RelayCommand(RefreshData);` — команда кнопки «Обновить». Передаётся группа методов `Action` (метод `RefreshData` без параметров); предикат не задан, значит команда всегда доступна.
- **54** — `SaveTargetsCommand = new RelayCommand(SaveTargets);` — команда кнопки «Сохранить доли». Она тоже всегда доступна: проверки (диапазон, сумма) выполняются уже внутри `SaveTargets`, а не через `CanExecute`.
- **55** — `LoadData();` — первичная загрузка данных прямо из конструктора. К моменту, когда View привяжется к свойствам, коллекции и показатели уже заполнены; уведомления, отправленные внутри конструктора, просто некому слушать — это нормально. Пользователь к этому моменту уже вошёл в аккаунт (переход на вкладку возможен только после входа), поэтому `_session.CurrentUser` не `null`.
- **56** — закрывающая скобка конструктора.
- **57** — пустая строка.
- **58** — `public override string Title => "Обзор портфеля";` — заголовок экрана для шапки `MainWindow` (там есть привязка `{Binding CurrentViewModel.Title}`). Это вычисляемое свойство без поля.
- **59** — пустая строка.

#### Строки 60–65. Коллекция позиций и команды

```csharp
 60      public ObservableCollection<PortfolioPosition> Positions { get; } = [];
 61
 62      public ICommand RefreshCommand { get; }
 63
 64      public ICommand SaveTargetsCommand { get; }
 65
```

- **60** — `public ObservableCollection<PortfolioPosition> Positions { get; } = [];` — коллекция строк таблицы. В `DashboardView.xaml` она привязана к `DataGrid.ItemsSource`; каждая колонка берёт своё свойство `PortfolioPosition`. Коллекция создаётся один раз, а при загрузке наполняется заново через `Clear()`/`Add()`.
- **61** — пустая строка.
- **62** — `RefreshCommand` — команда кнопки «Обновить» в карточке сводки; обрабатывается в `RefreshData`.
- **63** — пустая строка.
- **64** — `SaveTargetsCommand` — команда кнопки «Сохранить доли» над таблицей; обрабатывается в `SaveTargets`.
- **65** — пустая строка перед следующим свойством.

#### Строки 66–77. Сумма целей и сообщение о статусе

```csharp
 66      public decimal TotalTargetPercent
 67      {
 68          get => _totalTargetPercent;
 69          private set => SetProperty(ref _totalTargetPercent, value);
 70      }
 71
 72      public string TargetStatusMessage
 73      {
 74          get => _targetStatusMessage;
 75          private set => SetProperty(ref _targetStatusMessage, value);
 76      }
 77
```

- **66–70** — свойство `TotalTargetPercent`: геттер возвращает поле `_totalTargetPercent`, приватный сеттер вызывает `SetProperty` и тем самым уведомляет привязку. В XAML оно выводится как «Сумма долей: {0:0.##}%». Значение пересчитывается в `UpdateTargets` при каждой загрузке и каждом редактировании цели.
- **71** — пустая строка.
- **72–76** — свойство `TargetStatusMessage`: строка статуса, привязанная к `TextBlock` под заголовком «Активы в портфеле». Её меняют `RefreshData`, `SaveTargets` и `OnPositionPropertyChanged`. По умолчанию — пустая строка (`string.Empty`).
- **77** — пустая строка.

#### Строки 78–90. Признак несохранённых изменений целевых весов

```csharp
 78      public bool HasUnsavedTargetChanges
 79      {
 80          get
 81          {
 82              var currentTargets = Positions
 83                  .Where(position => position.TargetAllocationPercent > 0)
 84                  .ToDictionary(position => position.AssetId, position => position.TargetAllocationPercent);
 85              return currentTargets.Count != _savedTargets.Count
 86                  || currentTargets.Any(item => !_savedTargets.TryGetValue(item.Key, out var savedValue)
 87                      || savedValue != item.Value);
 88          }
 89      }
 90
```

- **78–89** — `HasUnsavedTargetChanges` — **вычисляемое** свойство без собственного поля и без сеттера. Оно каждый раз заново отвечает на вопрос: «отличаются ли веса, введённые в таблицу, от того, что сохранено в БД?».
  - **82–84** — собирает словарь `currentTargets` из `Positions`: берёт только позиции с `TargetAllocationPercent > 0` и сопоставляет `AssetId` → введённый вес. Нулевой вес означает «цели нет», поэтому в словарь он не попадает.
  - **85** — если число ненулевых целей в форме не совпадает с числом сохранённых целей, изменения уже есть. Это ловит случаи, когда пользователь обнулил цель (удалил её) или, наоборот, впервые задал вес.
  - **86–87** — иначе проверяет каждую текущую цель: есть ли она в сохранённом словаре (`TryGetValue`; если ключа нет — изменение) и совпадает ли значение (сравнение `decimal` точное; если не совпало — изменение). Если число ключей равно и все текущие ключи есть в сохранённом словаре с теми же значениями, то словари одинаковы: лишний ключ в сохранённом словаре увеличил бы счётчик и был бы отловлен строкой 85.
  - **88–89** — закрывающие скобки геттера и свойства.
- **90** — пустая строка.
- **Зачем это нужно и почему нет уведомления от сеттера.** Свойство читают `RefreshData` (спросить подтверждение перед сбросом правок) и `OnPositionPropertyChanged` (показать или убрать надпись «Есть несохранённые изменения.»). Сеттера нет, поэтому после любых изменений коллекции или целей вызывается `UpdateTargets`, а в нём — `OnPropertyChanged(nameof(HasUnsavedTargetChanges))` (строка 348). Пример: сохранено `{SBER: 60, LKOH: 40}`. Пользователь поставил LKOH 30 — количество целей то же, но значение другое → `true`. Обнулил LKOH — текущих целей одна, сохранённых две → `true`. Вернул 40 — снова `false`.

#### Строки 91–114. Свойства для графиков LiveCharts

```csharp
 91      public ISeries[] AllocationSeries
 92      {
 93          get => _allocationSeries;
 94          private set => SetProperty(ref _allocationSeries, value);
 95      }
 96
 97      public ISeries[] InvestedSeries
 98      {
 99          get => _investedSeries;
100          private set => SetProperty(ref _investedSeries, value);
101      }
102
103      public Axis[] DateAxes
104      {
105          get => _dateAxes;
106          private set => SetProperty(ref _dateAxes, value);
107      }
108
109      public Axis[] ValueAxes
110      {
111          get => _valueAxes;
112          private set => SetProperty(ref _valueAxes, value);
113      }
114
```

- **91–95** — `AllocationSeries` — массив серий круговой диаграммы (`ISeries[]`), привязан к `PieChart.Series`. Хранит объекты `PieSeries<decimal>`, созданные в `LoadData` (строки 201–210).
- **96** — пустая строка.
- **97–101** — `InvestedSeries` — массив серий линейного графика, привязан к `CartesianChart.Series`. Содержит один `LineSeries<decimal>` (строки 226–237).
- **102** — пустая строка.
- **103–107** — `DateAxes` — массив осей X (`Axis[]`), привязан к `CartesianChart.XAxes`. Ось одна; её подписи — даты операций.
- **108** — пустая строка.
- **109–113** — `ValueAxes` — массив осей Y, привязан к `CartesianChart.YAxes`: одна числовая ось для суммы вложений.
- **114** — пустая строка.

**Что такое `ISeries[]` и `Axis[]`.** LiveCharts — библиотека графиков для .NET; вариант `LiveChartsCore.SkiaSharpView` рисует их через SkiaSharp. `ISeries` — общий интерфейс любой серии (круговая, линейная, столбчатая и т. д.). Массив `ISeries[]` — то, что ждёт свойство `Series` у элементов `lvc:PieChart` и `lvc:CartesianChart`; в одном массиве могут лежать разные серии, потому что все они реализуют `ISeries`. `Axis` — описание оси: подписи, шрифт, линии сетки. В нашем коде массивы целиком заменяются новыми в `LoadData`; `SetProperty` видит, что ссылка изменилась, отправляет `PropertyChanged`, и WPF передаёт новый массив в элемент управления — график перерисовывается. Поэтому в XAML достаточно привязок `Series="{Binding AllocationSeries}"`, `XAxes="{Binding DateAxes}"`, `YAxes="{Binding ValueAxes}"` — никакого «ручного» обновления графика не требуется.

#### Строки 115–118. Кисти для текста и фона подсказок

```csharp
115      public SolidColorPaint ChartTextPaint { get; } = new(new SKColor(138, 149, 167));
116
117      public SolidColorPaint TooltipBackgroundPaint { get; } = new(new SKColor(28, 37, 51, 245));
118
```

- **115** — `ChartTextPaint` — готовая «краска» `SolidColorPaint` серо-голубого цвета RGB (138, 149, 167). В XAML она привязана к `LegendTextPaint` и `TooltipTextPaint` круговой диаграммы и к `TooltipTextPaint` линейного графика — то есть отвечает за цвет текста легенды и всплывающих подсказок.
- **116** — пустая строка.
- **117** — `TooltipBackgroundPaint` — тёмный фон подсказки: RGB (28, 37, 51) и прозрачность (альфа) 245 из 255 (четвёртый параметр `SKColor`). Привязан к `TooltipBackgroundPaint` обеих диаграмм.
- **118** — пустая строка.

Оба свойства — обычные автосвойства только для чтения (`{ get; } = ...`): объекты создаются один раз при создании ViewModel и больше не меняются, поэтому уведомлять WPF об их изменении не нужно — привязка один раз прочитает значение. `SolidColorPaint` — это «кисть» LiveCharts: она говорит SkiaSharp, каким цветом заливать или обводить элемент.

#### Строки 119–154. Скалярные свойства сводки

```csharp
119      public bool HasOperations
120      {
121          get => _hasOperations;
122          private set => SetProperty(ref _hasOperations, value);
123      }
124
125      public decimal TotalInvested
126      {
127          get => _totalInvested;
128          private set => SetProperty(ref _totalInvested, value);
129      }
130
131      public decimal CurrentValue
132      {
133          get => _currentValue;
134          private set => SetProperty(ref _currentValue, value);
135      }
136
137      public decimal TotalProfit
138      {
139          get => _totalProfit;
140          private set => SetProperty(ref _totalProfit, value);
141      }
142
143      public decimal ReturnPercent
144      {
145          get => _returnPercent;
146          private set => SetProperty(ref _returnPercent, value);
147      }
148
149      public int OpenPositionsCount
150      {
151          get => _openPositionsCount;
152          private set => SetProperty(ref _openPositionsCount, value);
153      }
154
```

- **119–123** — `HasOperations`: геттер читает `_hasOperations`, приватный сеттер — `SetProperty`. В XAML используется в `DataTrigger`: пока операций нет, поверх пустой таблицы и пустого графика показываются поясняющие надписи «Операций пока нет…» и «После добавления операций здесь появится график.». Значение задаётся в строке 199.
- **124** — пустая строка.
- **125–129** — `TotalInvested` — «Вложено»: сумма всех покупок с комиссией (строки 192–194). Выводится в первой карточке как `{0:N2} ₽`.
- **130** — пустая строка.
- **131–135** — `CurrentValue` — «Текущая стоимость»: сумма рыночных стоимостей всех позиций (строка 195). Рядом выводится `OpenPositionsCount`.
- **136** — пустая строка.
- **137–141** — `TotalProfit` — «Финансовый результат»: сумма `FinancialResult` по позициям (строка 196). Цвет числа выбирает конвертер `ProfitBrushConverter` по знаку.
- **142** — пустая строка.
- **143–147** — `ReturnPercent` — «Доходность» в процентах (строка 197). Выводится с подписью `%`.
- **148** — пустая строка.
- **149–153** — `OpenPositionsCount` — число позиций с ненулевым остатком (строка 198). В XAML подставляется в строку «Открытых позиций: {0}».
- **154** — пустая строка перед главным методом.

Все пять — «тонкие» обёртки над приватными полями: снаружи доступны только для чтения, значения выставляются в `LoadData`, сеттер через `SetProperty` отправляет уведомление. `HasOperations` — единственное из них булево, оно управляет видимостью заглушек.

#### Строки 155–172. `LoadData`: сохранение правок, очистка трекера, загрузка активов и целей

`LoadData` — главный метод загрузки: он перечитывает всё состояние экрана. Необязательный параметр `preserveTargetEdits` нужен только в одном сценарии — когда сохранение целевых весов упало с ошибкой и нельзя потерять то, что пользователь ввёл в таблицу.

```csharp
155      private void LoadData(bool preserveTargetEdits = false)
156      {
157          var editedTargets = preserveTargetEdits
158              ? Positions.ToDictionary(position => position.AssetId, position => position.TargetAllocationPercent)
159              : null;
160          _context.ChangeTracker.Clear();
161          var userId = _session.CurrentUser!.Id;
162          var assets = _context.Assets
163              .AsNoTracking()
164              .Include(asset => asset.Transactions.Where(transaction => transaction.UserId == userId))
165              .ToList();
166
167          var positions = PortfolioCalculator.Calculate(assets);
168          var portfolioValue = positions.Sum(position => position.MarketValue);
169          var targets = _context.PortfolioTargets.AsNoTracking()
170              .Where(target => target.UserId == userId)
171              .ToDictionary(target => target.AssetId, target => target.TargetAllocationPercent);
172          _savedTargets = new Dictionary<int, decimal>(targets);
```

- **155–156** — объявление метода `private void LoadData(bool preserveTargetEdits = false)` и открывающая скобка. Значение по умолчанию `false` означает «взять целевые веса из БД»; `true` — «сохранить то, что сейчас введено в форме». Вызовы: из конструктора (строка 55), из `RefreshData` (266), из `SaveTargets` после успешного сохранения (316) и из `catch` после ошибки с `true` (322).
- **157–159** — если нужно сохранить правки, до очистки и перезагрузки запоминается словарь `editedTargets`: `AssetId` → введённый вес из текущих `Positions`. Если `preserveTargetEdits == false`, переменная равна `null`. Здесь важно сохранить именно **все** текущие значения, включая нули: тогда после перезагрузки форма вернётся к тому, что видел пользователь.
- **160** — `_context.ChangeTracker.Clear()` — очистка трекера изменений EF Core. Трекер — это внутренняя память контекста о загруженных и изменённых сущностях. `SaveTargets` загружает цели без `AsNoTracking` и меняет их, поэтому в трекере могут остаться старые объекты; `Clear()` отсоединяет всё, и дальнейшее чтение даёт свежие, не связанные со старым состоянием объекты. Уже сохранённые в БД данные очистка не откатывает.
- **161** — `var userId = _session.CurrentUser!.Id;` — идентификатор вошедшего пользователя. `!` — оператор подавления предупреждения о `null`: мы уверены, что пользователь вошёл (вкладка доступна только после входа); если бы `CurrentUser` был `null`, произошла бы `NullReferenceException`.
- **162–165** — запрос активов: `_context.Assets.AsNoTracking()` читает справочник активов без отслеживания; `.Include(asset => asset.Transactions.Where(transaction => transaction.UserId == userId))` — **фильтрованный `Include`**: в навигационное свойство `Transactions` каждого актива попадают только операции этого пользователя, а не все операции по активу. `.ToList()` выполняет запрос и материализует список. Фильтр по `UserId` критичен: один и тот же актив покупают и продают разные люди, и без фильтра чужие сделки попали бы в портфель пользователя. Сами активы при этом загружаются все, даже если операций пользователя по ним нет; лишние отсеет калькулятор.
- **166** — пустая строка.
- **167** — `PortfolioCalculator.Calculate(assets)` — расчёт позиций. Калькулятор проходит по активам, суммирует покупки и продажи, считает остаток, среднюю цену, рыночную стоимость, финансовый результат, доходность и долю каждой позиции; активы без покупок пользователя пропускает; результат сортирует по убыванию рыночной стоимости, затем по тикеру. Подробно он разбирается в главе о расчётах портфеля; здесь важно, что возвращается готовый список `PortfolioPosition`.
- **168** — `portfolioValue` — сумма `MarketValue` всех позиций. Это общая стоимость портфеля; она понадобится каждой позиции для расчёта целевой стоимости (`PortfolioValue * Target / 100`).
- **169–171** — чтение сохранённых целевых весов текущего пользователя: `AsNoTracking`, фильтр по `UserId`, `ToDictionary` в словарь «`AssetId` → процент». Уникальный индекс `(UserId, AssetId)` в БД гарантирует, что дублей ключей не будет. Словарь даёт быстрый доступ к весу по позиции.
- **172** — `_savedTargets = new Dictionary<int, decimal>(targets)` — копия словаря-снимка. Именно с ней `HasUnsavedTargetChanges` сравнивает введённые значения; `targets` остаётся словарём значений по умолчанию для позиций. Копия отделяет «сохранённый снимок» от локального словаря, чтобы их нельзя было случайно изменить вместе.

#### Строки 173–190. Заполнение позиций, подписка на изменения и список операций

```csharp
173          Positions.Clear();
174          foreach (var position in positions)
175          {
176              position.PortfolioValue = portfolioValue;
177              position.TargetAllocationPercent = editedTargets is not null
178                  && editedTargets.TryGetValue(position.AssetId, out var editedTarget)
179                      ? editedTarget
180                      : targets.GetValueOrDefault(position.AssetId);
181              position.PropertyChanged += OnPositionPropertyChanged;
182              Positions.Add(position);
183          }
184          UpdateTargets();
185
186          var operations = assets
187              .SelectMany(asset => asset.Transactions)
188              .OrderBy(transaction => transaction.Date)
189              .ThenBy(transaction => transaction.Id)
190              .ToList();
```

- **173** — `Positions.Clear()` — очищаем таблицу перед заполнением. `ObservableCollection` уведомляет `DataGrid`, поэтому строки исчезают из интерфейса; старые объекты `PortfolioPosition` больше никому не нужны, а их подписки на события умрут вместе с ними.
- **174–175** — цикл по рассчитанным позициям и открывающая скобка.
- **176** — `position.PortfolioValue = portfolioValue;` — записываем в позицию общую стоимость портфеля: от неё зависят вычисляемые `TargetMarketValue` и `RebalanceAmount` (см. `PortfolioPosition` ниже).
- **177–180** — установка целевого веса позиции. Если правки сохраняются (`editedTargets is not null`) и для актива есть введённое значение, берётся оно; иначе — сохранённое в БД значение, а если его нет, `GetValueOrDefault` вернёт `0m`. Проверка `TryGetValue` важна: она отличает «введён ноль» от «значения нет».
- **181** — `position.PropertyChanged += OnPositionPropertyChanged;` — подписка на изменения позиции. `PortfolioPosition` реализует `INotifyPropertyChanged` и уведомляет, когда меняется `TargetAllocationPercent` или `TargetsConfigured`. Это позволяет ViewModel узнать о правке пользователя в таблице и пересчитать сумму целей и признаки.
- **182** — `Positions.Add(position);` — позиция попадает в коллекцию и появляется в таблице.
- **183** — закрывающая скобка цикла.
- **184** — `UpdateTargets();` — пересчитать `TotalTargetPercent`, выставить позициям `TargetsConfigured` и уведомить об изменении `HasUnsavedTargetChanges`. После загрузки введённые значения совпадают с сохранёнными, поэтому признак несохранённых изменений станет `false` (кроме случая «осиротевших» целей, описанного в «Тонких местах»).
- **185** — пустая строка.
- **186–187** — `operations`: из активов берутся все их операции (уже отфильтрованные по `UserId` на строке 164) и с помощью `SelectMany` собираются в один плоский список. Это все операции пользователя по всем активам.
- **188–190** — сортировка: по дате по возрастанию, при равных датах — по `Id` по возрастанию, затем `ToList()`. Порядок важен для графика динамики: точки должны идти в хронологическом порядке; `Id` — надёжный «тай-брейкер» для операций, сделанных в одну дату (или в одну секунду). Список `operations` дальше используется и для сводных показателей, и для графика.

#### Строки 191–210. Сводные показатели и круговая диаграмма

```csharp
191
192          TotalInvested = operations
193              .Where(transaction => transaction.Type == TransactionType.Buy)
194              .Sum(transaction => transaction.Quantity * transaction.Price + transaction.Commission);
195          CurrentValue = portfolioValue;
196          TotalProfit = positions.Sum(position => position.FinancialResult);
197          ReturnPercent = TotalInvested == 0 ? 0 : TotalProfit / TotalInvested * 100;
198          OpenPositionsCount = positions.Count(position => position.Quantity > 0);
199          HasOperations = operations.Count > 0;
200
201          AllocationSeries = positions
202              .Where(position => position.MarketValue > 0)
203              .Select((position, index) => new PieSeries<decimal>
204              {
205                  Values = [position.MarketValue],
206                  Name = position.Ticker,
207                  InnerRadius = 45,
208                  Fill = new SolidColorPaint(AllocationColors[index % AllocationColors.Length])
209              })
210              .ToArray();
```

- **191** — пустая строка.
- **192–194** — `TotalInvested` — сумма всех **покупок** с комиссиями: фильтр `Type == TransactionType.Buy`, затем сумма `Quantity * Price + Commission`. Продажи здесь не вычитаются. Например, покупка 10 акций по 100 ₽ с комиссией 5 ₽ даст «Вложено» 1005 ₽ — и оно останется 1005 ₽, даже если часть бумаг потом продана. `decimal` здесь получается естественно: `Quantity`, `Price` и `Commission` — десятичные, поэтому `Sum` возвращает `decimal` без приведения типов.
- **195** — `CurrentValue = portfolioValue;` — текущая стоимость равна сумме рыночных стоимостей остатков: `Σ Quantity * CurrentPrice`. Деньги, вырученные от продаж, и свободный остаток брокерского счёта сюда не входят — только бумаги «в портфеле».
- **196** — `TotalProfit` — сумма `FinancialResult` по позициям. В калькуляторе `FinancialResult = MarketValue + SaleAmount - PurchaseAmount`, где `PurchaseAmount` — покупки с комиссиями, а `SaleAmount` — выручка от продаж за вычетом комиссий. То есть учитывается и нереализованная прибыль по остатку, и уже зафиксированный результат по проданным бумагам.
- **197** — `ReturnPercent`: если `TotalInvested == 0`, доходность равна `0` (защита от деления на ноль); иначе `TotalProfit / TotalInvested * 100`. Результат — в процентах. Например, вложено 1000, финрезультат 250 → 25%.
- **198** — `OpenPositionsCount` — количество позиций с остатком больше нуля. Позиция, по которой всё продано, остаётся в `Positions` (чтобы показывать историю и цель), но «открытой» уже не считается.
- **199** — `HasOperations = operations.Count > 0;` — были ли вообще операции. Именно это свойство включает заглушки пустых состояний в XAML.
- **200** — пустая строка.
- **201–210** — построение `AllocationSeries` для круговой диаграммы:
  - **201** — начинаем с `positions`;
  - **202** — `.Where(position => position.MarketValue > 0)` — в диаграмму попадают только позиции с положительной стоимостью: нулевой сегмент рисовать бессмысленно, а полностью проданные бумаги не должны занимать место в легенде;
  - **203** — `.Select((position, index) => new PieSeries<decimal>` — проекция с индексом: `index` — номер позиции **после** фильтра, он нужен, чтобы выбрать цвет;
  - **204–209** — инициализатор серии: `Values = [position.MarketValue]` — массив из одного значения (круговая диаграмма показывает одну долю); `Name = position.Ticker` — подпись в легенде; `InnerRadius = 45` — радиус внутреннего отверстия (в пикселях), поэтому получается кольцевая диаграмма; `Fill = new SolidColorPaint(AllocationColors[index % AllocationColors.Length])` — цвет из палитры по кругу (седьмая позиция получит цвет первой);
  - **210** — `.ToArray()` — материализуем результат в `ISeries[]`, который примет свойство `AllocationSeries`.
- В XAML диаграмма выводится как `<lvc:PieChart Series="{Binding AllocationSeries}" ...>`, легенда — справа. Позиции уже отсортированы калькулятором по убыванию стоимости, поэтому и доли идут от крупнейшей к мелким.

#### Строки 211–223. Накопительный график: расчёт точек `runningTotal`

```csharp
211
212          var cumulativeValues = new List<decimal>();
213          var dateLabels = new List<string>();
214          var runningTotal = 0m;
215
216          foreach (var operation in operations)
217          {
218              runningTotal += operation.Type == TransactionType.Buy
219                  ? operation.Quantity * operation.Price + operation.Commission
220                  : -(operation.Quantity * operation.Price - operation.Commission);
221              cumulativeValues.Add(runningTotal);
222              dateLabels.Add(operation.Date.ToString("dd.MM.yyyy"));
223          }
```

- **211** — пустая строка.
- **212** — `cumulativeValues` — список значений по оси Y: накопленная сумма после каждой операции.
- **213** — `dateLabels` — подписи по оси X (даты операций в формате `dd.MM.yyyy`).
- **214** — `runningTotal = 0m` — накопитель, стартует с нуля; суффикс `m` обозначает литерал типа `decimal`, чтобы дальше складывать и вычитать без приведения типов.
- **215** — пустая строка.
- **216–217** — цикл по всем операциям в хронологическом порядке и открывающая скобка.
- **218–220** — «шаг» накопителя:
  - если операция — **покупка** (`Type == Buy`), прибавляем `Quantity * Price + Commission`: столько денег мы реально потратили, включая комиссию;
  - иначе (**продажа**) вычитаем `Quantity * Price - Commission`: столько денег мы реально получили на руки, за вычетом комиссии; поэтому перед разностью стоит минус, а внутри скобки комиссия вычитается. Итоговая формула: `runningTotal -= (Quantity * Price - Commission)`.
- **221** — `cumulativeValues.Add(runningTotal)` — сохраняем значение после текущей операции; это точка графика.
- **222** — `dateLabels.Add(operation.Date.ToString("dd.MM.yyyy"))` — подпись оси X для этой точки (например, «20.12.2026»).
- **223** — закрывающая скобка цикла.

**Смысл `runningTotal`.** Это накопленный **чистый денежный поток по операциям**: сколько своих денег пользователь вложил к данному моменту с учётом того, что вернули продажи. Покупка увеличивает сумму (мы вынимаем деньги из кармана), продажа уменьшает (деньги возвращаются). Комиссия уменьшает эффект продажи, потому что брокер удерживает её из выручки; при покупке комиссия, наоборот, увеличивает затраты. Пример: купили 10 акций по 100 ₽ с комиссией 5 ₽ → вложено 1005 ₽; продали 4 акции по 150 ₽ с комиссией 3 ₽ → получили 600 − 3 = 597 ₽; накопленная сумма стала 1005 − 597 = 408 ₽. Это не стоимость портфеля и не прибыль, а именно «сколько денег сейчас лежит в операциях». Если продажи вернут больше, чем было вложено, накопленная сумма может стать отрицательной — это значит, что на руки получено больше, чем вложено (см. «Тонкие места»).

#### Строки 224–237. Серия линейного графика

```csharp
224
225          var lineColor = new SKColor(61, 139, 255);
226          InvestedSeries =
227          [
228              new LineSeries<decimal>
229              {
230                  Values = cumulativeValues,
231                  Name = "Вложено",
232                  LineSmoothness = 0.25,
233                  GeometrySize = 8,
234                  Stroke = new SolidColorPaint(lineColor, 2),
235                  Fill = new SolidColorPaint(lineColor.WithAlpha(24))
236              }
237          ];
```

- **224** — пустая строка.
- **225** — `lineColor` — синий цвет линии (61, 139, 255), тот же, что первый цвет палитры.
- **226–237** — присваивание `InvestedSeries` нового массива из одной серии:
  - **226–227** — начало присваивания и коллекционного выражения;
  - **228** — `new LineSeries<decimal>` — линейная серия, значения типа `decimal`;
  - **229** — открывающая скобка инициализатора;
  - **230** — `Values = cumulativeValues` — точки по оси Y (рассчитаны в строках 212–223);
  - **231** — `Name = "Вложено"` — имя серии (для легенды и подсказки);
  - **232** — `LineSmoothness = 0.25` — степень сглаживания линии от 0 до 1: 0 — ломаная, 1 — максимально плавная кривая; 0,25 — слегка сглаженная. Сглаживание только визуальное, значения точек не меняет;
  - **233** — `GeometrySize = 8` — размер маркеров-точек на графике (в пикселях); 8 делает операции заметными;
  - **234** — `Stroke = new SolidColorPaint(lineColor, 2)` — кисть линии: цвет `lineColor`, толщина 2 пикселя;
  - **235** — `Fill = new SolidColorPaint(lineColor.WithAlpha(24))` — полупрозрачная заливка области под линией: `WithAlpha(24)` возвращает копию цвета с альфой 24 из 255 (примерно 9% непрозрачности), сам `lineColor` не меняется;
  - **236–237** — закрывающие скобки инициализатора и массива.
- Даже если операций нет, серия создаётся — просто с пустым `Values`; тогда график ничего не рисует, а поверх него XAML показывает заглушку по `HasOperations == false`.

#### Строки 238–246. Ось X (даты)

```csharp
238          DateAxes =
239          [
240              new Axis
241              {
242                  Labels = dateLabels,
243                  LabelsPaint = ChartTextPaint,
244                  TextSize = 11
245              }
246          ];
```

- **238–240** — присваивание `DateAxes` массива с одной осью и открывающая скобка `new Axis`.
- **242** — `Labels = dateLabels` — список строк-подписей. Когда у оси заданы строковые `Labels`, LiveCharts считает её категориальной: точки располагаются равномерно по индексам операций, а под каждой стоит своя дата. Это значит, что промежутки времени между операциями на графике не пропорциональны реальным (пять операций в один день и одна через год будут выглядеть как шесть соседних точек); для учебного графика это приемлемо и даже наглядно.
- **243** — `LabelsPaint = ChartTextPaint` — цвет подписей (та же серая кисть из строки 115).
- **244** — `TextSize = 11` — размер шрифта подписей.
- **245–246** — закрывающие скобки инициализатора оси и массива.

#### Строки 247–256. Ось Y (значения) и конец метода

```csharp
247          ValueAxes =
248          [
249              new Axis
250              {
251                  LabelsPaint = ChartTextPaint,
252                  TextSize = 11,
253                  SeparatorsPaint = new SolidColorPaint(new SKColor(42, 52, 66))
254              }
255          ];
256      }
```

- **247–249** — присваивание `ValueAxes` массива с одной осью.
- **251** — `LabelsPaint = ChartTextPaint` — цвет числовых подписей оси Y.
- **252** — `TextSize = 11` — размер шрифта.
- **253** — `SeparatorsPaint = new SolidColorPaint(new SKColor(42, 52, 66))` — цвет горизонтальных линий сетки (тёмно-серый, чуть светлее фона).
- **254–255** — закрывающие скобки инициализатора и массива.
- **256** — закрывающая скобка метода `LoadData`. Метод не трогает `TargetStatusMessage`: сообщение об успехе/ошибке выставляют вызывающие методы после его завершения. Исключения БД здесь не перехватываются — они всплывут в UI-поток.

#### Строки 257–268. `RefreshData`: обновление с подтверждением

```csharp
257
258      private void RefreshData()
259      {
260          if (HasUnsavedTargetChanges && !_dialogService.Confirm(
261                  "Обновление сбросит несохранённые целевые веса. Продолжить?", "Обновление портфеля"))
262          {
263              return;
264          }
265
266          LoadData();
267          TargetStatusMessage = "Данные портфеля обновлены.";
268      }
```

- **257** — пустая строка.
- **258** — объявление `private void RefreshData()`.
- **260–264** — проверка: `HasUnsavedTargetChanges && !_dialogService.Confirm(...)`. Если несохранённых правок нет, `Confirm` вообще не вызывается (короткое замыкание `&&`). Если правки есть, показывается вопрос «Обновление сбросит несохранённые целевые веса. Продолжить?» с заголовком «Обновление портфеля». `DialogService.Confirm` показывает `MessageBox` с кнопками «Да/Нет» и возвращает `true` только при «Да». Если пользователь выбрал «Нет», выполняется `return`: данные не перезагружаются, введённые веса остаются, статус не меняется.
- **266** — `LoadData();` — перезагрузка без сохранения правок: целевые веса берутся из БД, введённые значения теряются. Заодно перечитываются активы, операции, показатели и графики.
- **267** — `TargetStatusMessage = "Данные портфеля обновлены.";` — сообщение об успешном обновлении.
- **268** — закрывающая скобка метода.

#### Строки 269–283. `SaveTargets`: проверка диапазона и суммы

```csharp
269
270      private void SaveTargets()
271      {
272          if (Positions.Any(position => position.TargetAllocationPercent < 0 || position.TargetAllocationPercent > 100))
273          {
274              _dialogService.ShowError("Целевой вес каждого актива должен быть от 0 до 100%.");
275              return;
276          }
277
278          var total = Positions.Sum(position => position.TargetAllocationPercent);
279          if (total > 0 && Math.Abs(total - 100) > 0.001m)
280          {
281              _dialogService.ShowError($"Сумма целевых весов должна быть равна 100%. Сейчас: {total:0.##}%.");
282              return;
283          }
```

- **269** — пустая строка.
- **270–271** — объявление `private void SaveTargets()` и открывающая скобка. Метод вызывается командой `SaveTargetsCommand` (кнопка «Сохранить доли»).
- **272** — проверка диапазона: `Positions.Any(position => position.TargetAllocationPercent < 0 || position.TargetAllocationPercent > 100)`. Если хотя бы один вес меньше 0 или больше 100 — ошибка. Границы 0 и 100 допустимы.
- **274** — `_dialogService.ShowError("Целевой вес каждого актива должен быть от 0 до 100%.");` — показ ошибки пользователю; `ShowError` в `DialogService` выводит `MessageBox` с заголовком «Проверьте данные».
- **275** — `return;` — сохранение не выполняется, введённые значения остаются в форме.
- **276–277** — закрывающая скобка `if` и пустая строка.
- **278** — `total` — сумма всех введённых целевых весов. Считается по всем позициям, включая нулевые.
- **279** — условие `total > 0 && Math.Abs(total - 100) > 0.001m`. Допустимы два случая: сумма **ровно 100** (с точностью до 0,001) или **все нули** (тогда цель считается не заданной, и все сохранённые цели будут удалены). Если сумма положительна, но отличается от 100 больше чем на 0,001, — ошибка. Допуск 0,001 спасает от ситуаций вроде 33,333 + 33,333 + 33,334 = 100,000 и позволяет не требовать идеальной точности при дробных процентах.
- **281** — сообщение об ошибке: `$"Сумма целевых весов должна быть равна 100%. Сейчас: {total:0.##}%."`. Формат `0.##` выводит не более двух знаков после запятой без хвостовых нулей; разделитель дробной части зависит от текущей культуры (в русской локали — запятая, например «Сейчас: 99,5%.»).
- **282** — `return;` — при неверной сумме ничего не сохраняем.
- **283** — закрывающая скобка `if`.

#### Строки 284–300. Сопоставление с сохранёнными целями: удаление и обновление

```csharp
284
285          var userId = _session.CurrentUser!.Id;
286          var positionsByAsset = Positions.ToDictionary(position => position.AssetId);
287          var existingTargets = _context.PortfolioTargets.Where(target => target.UserId == userId).ToList();
288          var existingByAsset = existingTargets.ToDictionary(target => target.AssetId);
289          foreach (var target in existingTargets)
290          {
291              if (!positionsByAsset.TryGetValue(target.AssetId, out var position)
292                  || position.TargetAllocationPercent <= 0)
293              {
294                  _context.PortfolioTargets.Remove(target);
295              }
296              else if (target.TargetAllocationPercent != position.TargetAllocationPercent)
297              {
298                  target.TargetAllocationPercent = position.TargetAllocationPercent;
299              }
300          }
```

- **284** — пустая строка.
- **285** — `userId` — владелец целей. Все запросы и новые записи привязаны к нему.
- **286** — `positionsByAsset` — словарь «`AssetId` → позиция» для быстрого поиска: по нему проверяется, существует ли ещё такая позиция в портфеле.
- **287** — `existingTargets` — строки `PortfolioTargets` этого пользователя. Здесь **нет** `AsNoTracking`: сущности нужно менять и удалять, а EF Core умеет отслеживать изменения только у отслеживаемых объектов. `ToList()` сразу выполняет запрос.
- **288** — `existingByAsset` — снимок существующих целей «`AssetId` → цель». Он нужен ниже, чтобы отличить уже существующую строку от новой и добавить только действительно новые.
- **289–290** — цикл по всем существующим целям; открывающая скобка.
- **291–295** — если для цели больше нет позиции (`!positionsByAsset.TryGetValue(...)`) **или** пользователь выставил вес `<= 0`, строка удаляется из контекста: `Remove(target)`. Это покрывает и случай, когда пользователь обнулил цель, и случай, когда цель осталась от актива, по которому больше нет позиции.
- **296–299** — иначе, если сохранённый вес отличается от введённого, присваиваем новое значение. EF Core отслеживает присваивание и при `SaveChanges` выполнит `UPDATE`. Если значения совпадают, ничего не делаем — лишняя команда к БД не нужна.
- **300** — закрывающая скобка цикла.

#### Строки 301–311. Добавление новых целей

```csharp
301
302          foreach (var position in Positions.Where(position => position.TargetAllocationPercent > 0
303                       && !existingByAsset.ContainsKey(position.AssetId)))
304          {
305              _context.PortfolioTargets.Add(new PortfolioTarget
306              {
307                  UserId = userId,
308                  AssetId = position.AssetId,
309                  TargetAllocationPercent = position.TargetAllocationPercent
310              });
311          }
```

- **301** — пустая строка.
- **302–303** — цикл по позициям, у которых введённый вес положителен и которых нет среди существующих целей (`!existingByAsset.ContainsKey(position.AssetId)`). `existingByAsset` — снимок, сделанный до цикла изменений, поэтому в него не попадают только что добавленные строки; это то, что нужно.
- **304** — открывающая скобка цикла.
- **305–310** — создание новой сущности `PortfolioTarget` с внешним ключом `UserId`, `AssetId` и весом; `_context.PortfolioTargets.Add(...)` помечает её как новую. Уникальный индекс `(UserId, AssetId)` не даст создать дубль, а логика выше гарантирует, что для каждой позиции добавляется не больше одной строки.
- **311** — закрывающая скобка цикла.

Итог: за один проход формируется набор изменений «удалить / обновить / добавить», а в БД он уйдёт одной операцией `SaveChanges` в строке 315.

#### Строки 312–326. Сохранение и обработка ошибки БД

```csharp
312
313          try
314          {
315              _context.SaveChanges();
316              LoadData();
317              TargetStatusMessage = "Целевые веса сохранены.";
318          }
319          catch (DbUpdateException)
320          {
321              _context.ChangeTracker.Clear();
322              LoadData(preserveTargetEdits: true);
323              TargetStatusMessage = "Не удалось сохранить целевые веса. Изменения оставлены в форме.";
324              _dialogService.ShowError("Не удалось сохранить целевые веса. Повторите попытку.");
325          }
326      }
```

- **312** — пустая строка.
- **313–314** — начало блока `try` и открывающая скобка.
- **315** — `_context.SaveChanges();` — EF Core применяет все накопленные изменения (удаления, обновления, вставки) и для реляционной БД выполняет их в одной транзакции. Если запись не удалась, транзакция откатывается, а наружу выбрасывается `DbUpdateException`.
- **316** — `LoadData();` — после успешного сохранения перечитываем всё с чистого листа. `LoadData` сначала вызывает `ChangeTracker.Clear()`, затем заново читает цели из БД и обновляет `_savedTargets`; теперь введённые в форме значения совпадают с сохранёнными, и `HasUnsavedTargetChanges` станет `false`.
- **317** — `TargetStatusMessage = "Целевые веса сохранены.";` — сообщение об успехе. Ставится после `LoadData`, потому что сама загрузка статус не меняет.
- **318** — закрывающая скобка `try`.
- **319–320** — `catch (DbUpdateException)` — перехватываются только ошибки записи в БД (например, нарушение ограничения, занятая база). Остальные исключения (например, ошибка чтения при перезагрузке) не перехватываются и всплывают наверх.
- **321** — `_context.ChangeTracker.Clear();` — после неудачного `SaveChanges` отсоединяем все сущности с их «грязным» состоянием. В БД ничего не записалось (транзакция откатилась), но в трекере могли остаться изменённые объекты; очистка возвращает контекст в исходное состояние.
- **322** — `LoadData(preserveTargetEdits: true);` — перезагружаем позиции и показатели из БД, но введённые пользователем веса **не теряем**: перед очисткой `LoadData` запомнит их в `editedTargets` и после перезагрузки подставит обратно. Заодно обновляются `_savedTargets` и производные поля.
- **323** — `TargetStatusMessage = "Не удалось сохранить целевые веса. Изменения оставлены в форме.";` — статус под заголовком объясняет, что правки не пропали.
- **324** — `_dialogService.ShowError("Не удалось сохранить целевые веса. Повторите попытку.");` — модальное сообщение об ошибке с предложением повторить.
- **325** — закрывающая скобка `catch`.
- **326** — закрывающая скобка метода.

После ошибки `_savedTargets` содержит то, что реально лежит в БД (осталось прежним), а в форме — правки пользователя, поэтому `HasUnsavedTargetChanges` останется `true`, и можно просто нажать «Сохранить доли» ещё раз.

#### Строки 327–337. Реакция на изменение цели в таблице

```csharp
327
328      private void OnPositionPropertyChanged(object? sender, PropertyChangedEventArgs e)
329      {
330          if (e.PropertyName == nameof(PortfolioPosition.TargetAllocationPercent))
331          {
332              UpdateTargets();
333              TargetStatusMessage = HasUnsavedTargetChanges
334                  ? "Есть несохранённые изменения."
335                  : string.Empty;
336          }
337      }
```

- **327** — пустая строка.
- **328** — `private void OnPositionPropertyChanged(object? sender, PropertyChangedEventArgs e)` — обработчик события `PropertyChanged` позиции. Сигнатура совпадает с делегатом `PropertyChangedEventHandler`; `sender` — сама позиция (не используется), `e.PropertyName` — имя изменившегося свойства.
- **330** — проверка `e.PropertyName == nameof(PortfolioPosition.TargetAllocationPercent)`. Позиция уведомляет и о других свойствах (`DeviationDisplay`, `RebalanceDisplay`, `TargetsConfigured` и т. д.), но ViewModel интересна только правка целевого веса. Проверка заодно защищает от рекурсии: `UpdateTargets` выставляет `TargetsConfigured`, позиция снова шлёт событие, но с другим именем — обработчик его игнорирует.
- **332** — `UpdateTargets();` — пересчитать сумму целей, флаги `TargetsConfigured` и уведомить о `HasUnsavedTargetChanges`.
- **333–335** — обновление статуса: если после правки есть несохранённые изменения, пишем «Есть несохранённые изменения.», иначе очищаем строку (`string.Empty`). Так, если пользователь вернул прежнее значение, надпись исчезает.
- **336–337** — закрывающие скобки `if` и обработчика.

Событие приходит при каждом изменении свойства. В XAML колонка «Цель, %» привязана с `UpdateSourceTrigger=PropertyChanged`, поэтому ввод каждого символа (если он превращается в корректное число) обновляет источник и запускает этот обработчик.

#### Строки 338–349. `UpdateTargets`: флаги, сумма и уведомление

```csharp
338
339      private void UpdateTargets()
340      {
341          var targetsConfigured = Positions.Any(position => position.TargetAllocationPercent > 0);
342          foreach (var position in Positions)
343          {
344              position.TargetsConfigured = targetsConfigured;
345          }
346
347          TotalTargetPercent = Positions.Sum(position => position.TargetAllocationPercent);
348          OnPropertyChanged(nameof(HasUnsavedTargetChanges));
349      }
```

- **338** — пустая строка.
- **339–340** — объявление `private void UpdateTargets()` и открывающая скобка.
- **341** — `targetsConfigured` — есть ли хотя бы одна позиция с положительным целевым весом. Это общий флаг: пока пользователь не задал ни одной цели, в таблице вместо отклонений и ребаланса показываются прочерки.
- **342–345** — цикл: каждой позиции присваивается `TargetsConfigured`. Сеттер `PortfolioPosition.TargetsConfigured` при изменении значения сам уведомляет WPF о свойствах `DeviationDisplay`, `RebalanceDisplay` и `RebalanceDisplayAmount`, поэтому прочерки сменяются числами (и наоборот) без дополнительного кода. Если значение не изменилось, сеттер ничего не делает.
- **347** — `TotalTargetPercent = Positions.Sum(position => position.TargetAllocationPercent);` — пересчёт суммы для надписи «Сумма долей: …%».
- **348** — `OnPropertyChanged(nameof(HasUnsavedTargetChanges));` — ручное уведомление для вычисляемого свойства без сеттера. Без этой строки надпись/подтверждение при обновлении не узнали бы о смене признака.
- **349** — закрывающая скобка метода.

`UpdateTargets` вызывается в двух местах: в конце загрузки (строка 184) и из обработчика изменения цели (строка 332).

#### Строки 350–356. `Dispose` и закрытие класса

```csharp
350
351      public override void Dispose()
352      {
353          _context.Dispose();
354          base.Dispose();
355      }
356  }
```

- **350** — пустая строка.
- **351** — `public override void Dispose()` — переопределение виртуального метода из `ViewModelBase` (база реализует `IDisposable`).
- **353** — `_context.Dispose();` — закрывает контекст EF Core и его соединение с SQLite. Это важно, потому что контекст принадлежит этой ViewModel: `MainViewModel.Navigate` при уходе с вкладки вызывает `Dispose()` у предыдущей ViewModel, а `MainViewModel.Dispose` — при выходе из приложения.
- **354** — `base.Dispose();` — в базовом классе это `GC.SuppressFinalize(this)`: сообщает сборщику мусора, что объект уже освобождён и финализатор ему не нужен.
- **355** — закрывающая скобка метода.
- **356** — закрывающая скобка класса.

Отдельно отписываться от событий позиций не нужно. На `PropertyChanged` подписана сама ViewModel, а источник события (позиция) хранится только в её коллекции `Positions`. Когда ViewModel становится недоступна, вместе с ней собираются и позиции; «висячих» ссылок не остаётся. После `Dispose` пользоваться командами ViewModel нельзя — контекст уже закрыт.

### Формулы ребалансировки, которые показывает View

Эти формулы живут не в `DashboardViewModel`, а в `PortfolioPosition` (файл `Services/PortfolioPosition.cs`, он разбирается в главе о расчётах портфеля). Здесь — минимум, нужный, чтобы объяснить колонки «Откл., %», «Ребаланс» и то, как ViewModel передаёт в них данные.

| Свойство `PortfolioPosition` | Формула | Смысл |
|---|---|---|
| `AllocationPercent` | `MarketValue / PortfolioValue * 100` | фактическая доля позиции в портфеле, % (считает `PortfolioCalculator`) |
| `DeviationPercent` | `AllocationPercent - TargetAllocationPercent` | на сколько **процентных пунктов** фактическая доля отличается от целевой |
| `TargetMarketValue` | `PortfolioValue * TargetAllocationPercent / 100` | сколько рублей должна стоить позиция при целевом весе |
| `RebalanceAmount` | `TargetMarketValue - MarketValue` | сколько рублей нужно **добавить** в позицию (плюс — покупка) или **убрать** из неё (минус — продажа) |

Как это связано с `DashboardViewModel`:

- В строке 168 ViewModel считает `portfolioValue` и в строке 176 записывает его в каждую позицию — без этого `TargetMarketValue` было бы нулевым.
- В строках 177–180 ViewModel выставляет `TargetAllocationPercent`; сеттер `PortfolioPosition` уведомляет WPF о пересчёте `DeviationPercent`, `TargetMarketValue`, `RebalanceAmount` и их отображаемых форм.
- В `UpdateTargets` (строки 341–345) ViewModel выставляет `TargetsConfigured`: пока ни одна цель не задана, `DeviationDisplay` и `RebalanceDisplay` показывают «—», а не бессмысленные числа. `RebalanceDisplayAmount` при этом равен 0 — по нему конвертер красит ячейку в нейтральный цвет.
- Колонка «Откл., %» привязана к `DeviationDisplay` (`DeviationPercent.ToString("0.##")`), колонка «Ребаланс» — к `RebalanceDisplay` (`RebalanceAmount.ToString("N2")`); цвет «Ребаланса» задаёт `ProfitBrushConverter` по `RebalanceDisplayAmount`: плюс — зелёный, минус — красный, ноль — серый.

**Пример.** Портфель стоит 100 000 ₽ и состоит из двух позиций: A — 60 000 ₽ (60%), B — 40 000 ₽ (40%). Цели: A — 50%, B — 50%.

- A: `DeviationPercent = 60 - 50 = +10` п.п. (перевес); `TargetMarketValue = 100 000 * 50 / 100 = 50 000`; `RebalanceAmount = 50 000 - 60 000 = -10 000` ₽ — продать A на 10 000 ₽.
- B: `DeviationPercent = 40 - 50 = -10` п.п. (недовес); `TargetMarketValue = 50 000`; `RebalanceAmount = 50 000 - 40 000 = +10 000` ₽ — купить B на 10 000 ₽.

Если цели в сумме дают 100%, то сумма `RebalanceAmount` по всем позициям равна нулю (при условии, что `PortfolioValue` — сумма `MarketValue` всех позиций): сколько нужно продать, столько и купить. Важно понимать: «Ребаланс» — это **подсказка**, а не заявка. Приложение не совершает сделок автоматически и не учитывает свободные деньги брокерского счёта; `PortfolioValue` — стоимость только бумаг. Целевой вес можно задать и для полностью проданной позиции (её `MarketValue = 0`): тогда `RebalanceAmount` будет положительным и покажет, сколько нужно докупить, чтобы вернуть её долю.

### Тонкие места

1. **Карточка «Вложено» и график «Вложено» — разные величины.** В карточке `TotalInvested` — сумма всех покупок с комиссиями, продажи не вычитаются. На графике `runningTotal` — накопленный чистый денежный поток: покупки плюс, продажи минус. Пример: купили 10 акций по 100 ₽ (комиссия 5 ₽), продали 4 по 150 ₽ (комиссия 3 ₽). Карточка покажет 1005 ₽, а последняя точка графика — 1005 − (600 − 3) = 408 ₽. Если продать всё и выручить больше, чем вложено, график уйдёт в минус: это не убыток, а признак того, что из операций выведено больше денег, чем вложено.
2. **«Финансовый результат» — это не «Текущая стоимость минус Вложено»**, если были продажи. `FinancialResult` = `MarketValue + SaleAmount - PurchaseAmount`, то есть включает и уже полученную прибыль/убыток от продаж. Пример: купили 10 акций по 100 ₽, продали 5 по 200 ₽, цена остатка — 200 ₽. Карточки покажут: «Вложено» 1000 ₽, «Текущая стоимость» 1000 ₽, «Финансовый результат» 1000 ₽ (500 реализовано + 500 нереализовано), «Доходность» 100%. При этом `CurrentValue - TotalInvested = 0`. Это не ошибка, а следствие определений из README; на защите лучше сразу говорить формулами.
3. **График «Вложено» — не оценка портфеля и не прибыль.** Он не переоценивает остаток по текущей рыночной цене и не включает свободные деньги. Ось X категориальная (точки равномерно по номеру операции, даты — только подписи), поэтому по графику нельзя судить о времени между операциями. Первой точки «до операций» нет: график начинается с результата первой операции.
4. **Полностью проданные позиции остаются в таблице, но не в диаграмме.** `PortfolioCalculator` не выбрасывает актив, если покупки были (остаток 0 и `MarketValue` 0). Такая строка остаётся в `Positions` (её видно в таблице, у неё может быть цель и ребаланс), но в `AllocationSeries` она не попадает из-за условия `MarketValue > 0`. `OpenPositionsCount` её не считает. `HasOperations` при этом `true`, если операции были, — заглушки не показываются.
5. **«Осиротевшие» цели.** Целевые веса хранятся в отдельной таблице и не удаляются при удалении операций. Если удалить все операции по активу (например, единственную покупку) на вкладке «Операции», позиция исчезнет из `Positions`, а строка `PortfolioTarget` останется. Тогда сразу после загрузки `HasUnsavedTargetChanges` вернёт `true` (число текущих целей 0, сохранённых 1), «Обновить» спросит подтверждение, а «Сохранить доли» удалит осиротевшую строку. Поведение логичное, но неочевидное.
6. **Допуск 0,001 и формат сообщения.** Сумма в диапазоне от 99,999 до 100,001 (или ровно 0) считается допустимой. При этом в сообщении об ошибке сумма выводится форматом `0.##`, то есть с округлением до двух знаков: если ввести сумму 99,998, сохранение будет отклонено (отличие 0,002 > 0,001), а в тексте ошибки отобразится «Сейчас: 100%.» — выглядит странно, но это лишь формат вывода.
7. **Точность `(5,2)` в SQLite не обеспечивается.** В `InvestmentDbContext` для `TargetAllocationPercent` указано `HasPrecision(5, 2)`, однако SQLite хранит `decimal` как текст и точность не усекает: введённые 33,333 сохранятся как есть. На СУБД, которая строго соблюдает точность, значение после перезагрузки могло бы округлиться, а `HasUnsavedTargetChanges` сравнивает `decimal` точно — после сохранения мог бы появиться «ложный» признак несохранённых изменений. В этом проекте (SQLite) такого нет.
8. **`HasUnsavedTargetChanges` не привязан к интерфейсу, а кнопка «Сохранить доли» всегда активна.** Признак используется только в коде (`RefreshData`, `OnPositionPropertyChanged`), а видимое предупреждение — строка `TargetStatusMessage` («Есть несохранённые изменения.»), которая появляется только после правки. При загрузке или после обновления статус пуст. Ошибки, не являющиеся `DbUpdateException`, в `SaveTargets` не перехватываются — они всплывут в UI-поток.

### Что спросят на защите

**1. Зачем в начале `LoadData` вызывается `_context.ChangeTracker.Clear()`?**
Потому что контекст — долгоживущий объект этой ViewModel, и в нём могли остаться отслеживаемые сущности: `SaveTargets` читает цели без `AsNoTracking` и меняет их, а после ошибки сохранения в трекере тем более остаётся «грязное» состояние. `Clear()` отсоединяет всё, чтобы загрузка читала актуальные данные и работала с чистыми объектами. Сами чтения в `LoadData` идут с `AsNoTracking`, так что новый трекер не наполняется.

**2. Почему фильтр `UserId == userId` стоит внутри `Include`, а не снаружи?**
Снаружи (`Where` по активам) он отфильтровал бы сам справочник активов, а он общий и нужен целиком. Ограничивать нужно только операции в навигационном свойстве `Transactions`: один актив торгуют разные пользователи, и без фильтра чужие покупки и продажи попали бы в расчёт портфеля. Фильтрованный `Include` загружает в каждый актив только операции текущего пользователя; активы без его покупок затем отсеивает `PortfolioCalculator`.

**3. Как считаются четыре карточки?**
«Вложено» — сумма `Quantity * Price + Commission` по всем покупкам; «Текущая стоимость» — сумма `Quantity * CurrentPrice` по остаткам; «Финансовый результат» — сумма `FinancialResult` по позициям, где `FinancialResult = MarketValue + SaleAmount - PurchaseAmount` (продажи за вычетом комиссий, покупки с комиссиями); «Доходность» — `TotalProfit / TotalInvested * 100`, а при `TotalInvested == 0` — ноль. «Открытых позиций» — число позиций с остатком больше нуля.

**4. Как строятся диаграмма и график и почему значения «Вложено» на них могут различаться?**
Круговая диаграмма: каждая позиция с `MarketValue > 0` превращается в `PieSeries<decimal>` с одним значением, именем-тикером и цветом из палитры по индексу; `InnerRadius = 45` делает кольцо. График: операции сортируются по дате и `Id`, затем для каждой покупки к `runningTotal` прибавляется `Quantity * Price + Commission`, для продажи вычитается `Quantity * Price - Commission`; дата становится подписью оси X. Карточка «Вложено» — это только покупки, а на графике продажи уменьшают накопленную сумму, поэтому при продажах последняя точка графика не равна карточке (и может быть отрицательной).

**5. Как работает ребалансировка и что означает знак `RebalanceAmount`?**
`DeviationPercent = AllocationPercent - TargetAllocationPercent` — отклонение фактической доли от цели в процентных пунктах. `TargetMarketValue = PortfolioValue * TargetAllocationPercent / 100` — целевая стоимость позиции. `RebalanceAmount = TargetMarketValue - MarketValue` — сколько рублей нужно добавить: плюс означает покупку (недовес), минус — продажу (перевес). Сумма по всем позициям равна нулю, если цели в сумме дают 100%. Пока ни одна цель не задана, `TargetsConfigured == false`, и вместо чисел выводятся прочерки.

**6. Как сохраняются целевые веса, какие проверки выполняются и как ViewModel узнаёт о несохранённых изменениях?**
Сначала проверяется, что каждый вес в диапазоне 0–100, затем что сумма либо равна 100 (допуск 0,001), либо все веса нулевые. Далее существующие строки пользователя удаляются (если вес 0 или позиции больше нет), изменяются (если вес другой) или добавляются новые. Всё уходит одним `SaveChanges`. При `DbUpdateException` трекер очищается, `LoadData(preserveTargetEdits: true)` перечитывает данные, но оставляет введённые значения, пользователь видит сообщение и может повторить. О несохранённых изменениях ViewModel узнаёт через `HasUnsavedTargetChanges` — вычисляемое сравнение текущих ненулевых весов с `_savedTargets`; после правки её вызывает `OnPositionPropertyChanged` → `UpdateTargets` → `OnPropertyChanged(nameof(HasUnsavedTargetChanges))`, а `RefreshData` перед сбросом правок спрашивает подтверждение.

## `InvestmentPortfolio/ViewModels/TradingViewModel.cs`

Строк: 440.

### Назначение и роль

`TradingViewModel` — «мозг» экрана «Биржа». Он показывает список инструментов с доступным количеством, общий стакан заявок (`Bids` — заявки на покупку, `Asks` — заявки на продажу), последние биржевые сделки по выбранному активу, форму новой заявки с оценочным расчётом и таблицу собственных заявок с возможностью отмены. Собственной логики торговли в нём нет: он проверяет ввод, вызывает `ITradingService.PlaceOrder` или `CancelOrder`, а затем перечитывает состояние из БД методом `Reload`. С View он связан привязками из `TradingView.xaml`, с биржевым движком — через `ITradingService` (реализация `TradingService`), с БД — через `InvestmentDbContext` (в частности, `GetTradableQuantity` и `GetAvailableCash`), с правилами — через `ExchangeRules` и `DecimalInput`, с моделями — через `TradingAssetItem`, `OrderBookLevel`, `ExchangeOrder`, `InvestmentTransaction`. Создаётся при переходе на вкладку «Биржа» и освобождается при уходе с неё.

**Куда что привязано в `TradingView.xaml`** (чтобы проще было ориентироваться):

- верхняя панель — `CashBalance`, `AvailableCash`, `ReservedCash`, `BestBid`, `BestAsk`, `Spread`, кнопка `RefreshCommand`;
- левая колонка — `Assets` (таблица «Тикер / Цена / Доступно»), она же `ItemsSource` выпадающего списка «Инструмент»;
- центр — `Bids` и `Asks` (таблицы «Цена / Кол-во / Заявки») и `RecentTrades` (таблица «Время / Цена / Количество / Объём»);
- правая колонка — форма: `SelectedAsset`, `SelectedSide`, `SelectedOrderType`, `QuantityText`, `PriceText` (блок цены виден только при `IsLimitOrder == true`), оценки `EstimatedValue`, `EstimatedCommission`, `EstimatedTotal`, кнопка `PlaceOrderCommand`, строка `StatusMessage`;
- нижняя таблица — `Orders` со своими заявками и кнопка `CancelOrderCommand` («Отменить выбранную»).

### Построчный разбор

#### Строки 1–12. Подключения, пространство имён, объявление класса

```csharp
  1  using System.Collections.ObjectModel;
  2  using System.Windows.Input;
  3  using InvestmentPortfolio.Commands;
  4  using InvestmentPortfolio.Data;
  5  using InvestmentPortfolio.Models;
  6  using InvestmentPortfolio.Services;
  7  using Microsoft.EntityFrameworkCore;
  8
  9  namespace InvestmentPortfolio.ViewModels;
 10
 11  public class TradingViewModel : ViewModelBase
 12  {
```

- **1** — `System.Collections.ObjectModel`: `ObservableCollection<T>` для пяти коллекций экрана.
- **2** — `System.Windows.Input`: интерфейс `ICommand`.
- **3** — `InvestmentPortfolio.Commands`: `RelayCommand`.
- **4** — `InvestmentPortfolio.Data`: `InvestmentDbContext`.
- **5** — `InvestmentPortfolio.Models`: `TradingAssetItem`, `OrderBookLevel`, `ExchangeOrder`, `OrderSide`, `OrderType`, `TransactionType`, `ExchangeRules` и др.
- **6** — `InvestmentPortfolio.Services`: `ITradingService`, `IDialogService`, `UserSession`, `DecimalInput`, `ServiceResult` (последний используется неявно через `var result`).
- **7** — `Microsoft.EntityFrameworkCore`: `AsNoTracking` и `Include` — расширения для запросов EF Core.
- **8** — пустая строка.
- **9** — `namespace InvestmentPortfolio.ViewModels;` — то же пространство имён, что и у остальных ViewModel-ей.
- **10** — пустая строка.
- **11** — `public class TradingViewModel : ViewModelBase` — публичный класс-наследник базы; получает `INotifyPropertyChanged`, `SetProperty`, `OnPropertyChanged`, `Title`, `Dispose`.
- **12** — открывающая скобка класса.

#### Строки 13–28. Поля класса

```csharp
 13      private readonly InvestmentDbContext _context;
 14      private readonly IDialogService _dialogService;
 15      private readonly UserSession _session;
 16      private readonly ITradingService _tradingService;
 17      private TradingAssetItem? _selectedAsset;
 18      private ExchangeOrder? _selectedOrder;
 19      private OrderSideItem _selectedSide;
 20      private OrderTypeItem _selectedOrderType;
 21      private string _quantityText = "1";
 22      private string _priceText = string.Empty;
 23      private string _statusMessage = string.Empty;
 24      private decimal _cashBalance;
 25      private decimal _availableCash;
 26      private decimal? _bestBid;
 27      private decimal? _bestAsk;
 28
```

- **13** — `_context` — контекст EF Core этого ViewModel. Через него читаются активы, баланс, стакан, заявки и сделки; используется только для чтения (все запросы — `AsNoTracking`) и для служебных методов `GetTradableQuantity` / `GetAvailableCash`. Закрывается в `Dispose`.
- **14** — `_dialogService` — показ ошибок через `MessageBox` (в тестах подменяется заглушкой).
- **15** — `_session` — текущий пользователь; его `Id` определяет, чьи заявки показывать и чьё доступное количество считать.
- **16** — `_tradingService` — биржевой движок (`ITradingService`). ViewModel не создаёт заявки и не исполняет сделки сам — он делегирует это сервису. Регистрация сервиса transient, поэтому у него собственный экземпляр контекста БД; изменения сервиса ViewModel видит только после повторного чтения (`Reload`).
- **17** — `_selectedAsset` — выбранный инструмент или `null`, если ничего не выбрано. Тип `TradingAssetItem?` — это элемент списка `Assets`, а не сущность `Asset`.
- **18** — `_selectedOrder` — выбранная в таблице заявка или `null`. Нужна для отмены.
- **19** — `_selectedSide` — выбранное направление (покупка/продажа). Тип `OrderSideItem` — обёртка над перечислением `OrderSide` с русским названием для `ComboBox`. Не `null`, потому что значение задаётся в конструкторе.
- **20** — `_selectedOrderType` — выбранный тип заявки (лимитная/рыночная), тоже обёртка `OrderTypeItem`.
- **21** — `_quantityText = "1"` — количество в виде строки; по умолчанию одна единица. Строка, а не `decimal`, потому что пользователь может стереть поле или ввести «1,» в процессе набора — такое промежуточное состояние нельзя хранить в `decimal`, а привязка `TextBox.Text` работает со строками.
- **22** — `_priceText = string.Empty` — цена лимитной заявки строкой; по умолчанию пусто. Заполнится при выборе инструмента (строки 90–93).
- **23** — `_statusMessage = string.Empty` — сообщение под кнопкой заявки.
- **24–25** — `_cashBalance` и `_availableCash` — деньги на счёте и доступные деньги (в рублях, `decimal` для точности).
- **26–27** — `_bestBid` и `_bestAsk` — лучшая цена покупки и продажи; `decimal?`, потому что в пустом стакане цены может не быть вовсе (тогда в интерфейсе выводится «—»).
- **28** — пустая строка.

#### Строки 29–30. Вспомогательная запись `OrderBookEntry`

```csharp
 29      private sealed record OrderBookEntry(OrderSide Side, decimal Price, decimal RemainingQuantity);
 30
```

- **29** — `private sealed record OrderBookEntry(OrderSide Side, decimal Price, decimal RemainingQuantity);` — приватная вложенная **позиционная запись** (record): неизменяемый контейнер из трёх полей, который используется только внутри `LoadOrderBook` и `GetLevels`. `private` — деталь реализации, снаружи класса запись не нужна; `sealed` — от неё нельзя наследоваться; `record` автоматически создаёт конструктор, свойства только для инициализации и сравнение по значению. Здесь `Side` нужен, чтобы разделить заявки на покупки и продажи, `Price` — ключ группировки, `RemainingQuantity` — количество для суммирования. Это не сущность БД: в таблицах такой записи нет, она живёт только в памяти. `Price` объявлен `decimal`, а не `decimal?`, потому что в выборку попадают только лимитные заявки, у которых цена всегда есть.
- **30** — пустая строка.

#### Строки 31–59. Конструктор

```csharp
 31      public TradingViewModel(
 32          InvestmentDbContext context,
 33          IDialogService dialogService,
 34          UserSession session,
 35          ITradingService tradingService)
 36      {
 37          _context = context;
 38          _dialogService = dialogService;
 39          _session = session;
 40          _tradingService = tradingService;
 41          Sides =
 42          [
 43              new OrderSideItem(OrderSide.Buy, "Покупка"),
 44              new OrderSideItem(OrderSide.Sell, "Продажа")
 45          ];
 46          OrderTypes =
 47          [
 48              new OrderTypeItem(OrderType.Limit, "Лимитная"),
 49              new OrderTypeItem(OrderType.Market, "Рыночная")
 50          ];
 51          _selectedSide = Sides[0];
 52          _selectedOrderType = OrderTypes[0];
 53
 54          PlaceOrderCommand = new RelayCommand(PlaceOrder);
 55          CancelOrderCommand = new RelayCommand(CancelOrder, () => SelectedOrder?.IsActive == true);
 56          RefreshCommand = new RelayCommand(Refresh);
 57
 58          Reload();
 59      }
```

- **31–36** — объявление публичного конструктора с четырьмя зависимостями (контекст, диалоги, сессия, торговый сервис) и открывающая скобка.
- **37–40** — сохранение зависимостей в `readonly`-поля.
- **41–45** — создание списка направлений: покупка (`OrderSide.Buy`, «Покупка») и продажа (`OrderSide.Sell`, «Продажа»). `OrderSideItem` хранит значение перечисления и подпись для интерфейса. Коллекция — `IReadOnlyList<OrderSideItem>`: снаружи её можно только читать; в `ComboBox` она попадает как `ItemsSource`, а `DisplayMemberPath="Name"` показывает русские названия. Если бы в `ComboBox` положили сам перечисление, пользователь увидел бы английские `Buy`/`Sell`.
- **46–50** — список типов заявок: лимитная (`OrderType.Limit`, «Лимитная») и рыночная (`OrderType.Market`, «Рыночная»). Порядок в списке не совпадает с порядком значений в перечислении (`Market = 0`, `Limit = 1`), но это не важно: элементы хранят значения явно, а порядок задаёт только то, как они показываются в выпадающем списке.
- **51–52** — значения по умолчанию: первое направление (покупка) и первый тип (лимитная). Присваиваем сразу в поля, минуя сеттеры: привязок ещё нет, уведомлять некого.
- **53** — пустая строка.
- **54** — `PlaceOrderCommand = new RelayCommand(PlaceOrder);` — команда кнопки «Разместить заявку». Предикат не задан, кнопка всегда активна; корректность данных проверяется внутри `PlaceOrder`.
- **55** — `CancelOrderCommand = new RelayCommand(CancelOrder, () => SelectedOrder?.IsActive == true);` — команда отмены. Она доступна, только если выбрана заявка и её свойство `IsActive == true` (статус `Open` или `PartiallyFilled`; см. `ExchangeOrder`). Если выбранной заявки нет, `SelectedOrder?.IsActive` даёт `null`, а `null == true` — это `false`, кнопка серая. Состояние кнопки перепроверяется через `CommandManager.RequerySuggested` при событиях интерфейса.
- **56** — `RefreshCommand = new RelayCommand(Refresh);` — команда кнопки «Обновить» в верхней панели.
- **57** — пустая строка.
- **58** — `Reload();` — первичная загрузка: инструменты, счёт, стакан, заявки, сделки и оценки. Она вызывается из конструктора, поэтому к моменту привязки View данные уже готовы. `Reload` синхронный; обращение к БД идёт в UI-потоке.
- **59** — закрывающая скобка конструктора.

#### Строки 60–72. Заголовок и коллекции

```csharp
 60
 61      public override string Title => "Биржа";
 62
 63      public ObservableCollection<TradingAssetItem> Assets { get; } = [];
 64
 65      public ObservableCollection<OrderBookLevel> Bids { get; } = [];
 66
 67      public ObservableCollection<OrderBookLevel> Asks { get; } = [];
 68
 69      public ObservableCollection<ExchangeOrder> Orders { get; } = [];
 70
 71      public ObservableCollection<InvestmentTransaction> RecentTrades { get; } = [];
 72
```

- **60** — пустая строка.
- **61** — `public override string Title => "Биржа";` — заголовок для шапки `MainWindow` (там привязано `CurrentViewModel.Title`). Вычисляемое свойство без поля.
- **62** — пустая строка.
- **63** — `Assets` — коллекция `TradingAssetItem`: тикер, название, доступное количество и текущая цена. Привязана к `DataGrid` слева и к `ComboBox` формы; выбранный элемент — `SelectedAsset`.
- **64** — пустая строка.
- **65** — `Bids` — уровни стакана на покупку (`OrderBookLevel`: цена, суммарное количество, число заявок). Источник для левой половины таблицы «Покупка · Bid».
- **66** — пустая строка.
- **67** — `Asks` — уровни стакана на продажу; правая половина «Продажа · Ask».
- **68** — пустая строка.
- **69** — `Orders` — **свои** заявки пользователя (`ExchangeOrder`) для нижней таблицы «Мои заявки». У сущностей подгружен `Asset`, чтобы в колонке «Актив» показать тикер.
- **70** — пустая строка.
- **71** — `RecentTrades` — последние биржевые сделки по выбранному активу (`InvestmentTransaction`, только строки продавца — почему так, см. `LoadRecentTrades`).
- **72** — пустая строка.

Все коллекции — `ObservableCollection<T>` с геттером без сеттера. Они создаются один раз, а при обновлении очищаются и наполняются заново через `Clear()`/`Add()`; `ObservableCollection` сама уведомляет таблицы, поэтому переприсваивать свойство и вызывать `PropertyChanged` не нужно.

#### Строки 73–82. Списки для выпадающих списков и команды

```csharp
 73      public IReadOnlyList<OrderSideItem> Sides { get; }
 74
 75      public IReadOnlyList<OrderTypeItem> OrderTypes { get; }
 76
 77      public ICommand PlaceOrderCommand { get; }
 78
 79      public ICommand CancelOrderCommand { get; }
 80
 81      public ICommand RefreshCommand { get; }
 82
```

- **73–75** — свойство `Sides`: `IReadOnlyList<OrderSideItem>` только для чтения. Список создан в конструкторе и не меняется; `ComboBox` в XAML берёт его как `ItemsSource`, а выбранный элемент записывает обратно в `SelectedSide`.
- **76** — пустая строка.
- **77** — свойство `OrderTypes` — аналогичный список типов заявок для второго `ComboBox`.
- **78** — пустая строка.
- **79** — `PlaceOrderCommand` — команда кнопки «Разместить заявку» (правая колонка).
- **80** — пустая строка.
- **81** — `CancelOrderCommand` — команда кнопки «Отменить выбранную» (под таблицей заявок).
- **82** — пустая строка.

#### Строки 83–100. Свойство `SelectedAsset`

```csharp
 83      public TradingAssetItem? SelectedAsset
 84      {
 85          get => _selectedAsset;
 86          set
 87          {
 88              if (SetProperty(ref _selectedAsset, value))
 89              {
 90                  if (value is not null)
 91                  {
 92                      PriceText = value.CurrentPrice.ToString("0.######");
 93                  }
 94                  LoadOrderBook();
 95                  LoadRecentTrades();
 96                  NotifyEstimateChanged();
 97              }
 98          }
 99      }
100
```

- **83–85** — объявление свойства `TradingAssetItem? SelectedAsset` и геттер: просто возвращает поле.
- **86–87** — сеттер и его открывающая скобка.
- **88** — `if (SetProperty(ref _selectedAsset, value))` — стандартная проверка: если выбрали тот же самый объект, ничего не делаем; если другой (или `null`) — `SetProperty` записывает значение и уведомляет WPF, а тело `if` выполняется.
- **90–93** — если выбран не `null`, в поле цены подставляется текущая цена актива: `value.CurrentPrice.ToString("0.######")`. Формат `0.######` выводит до шести знаков после запятой без хвостовых нулей; разделитель зависит от культуры (в русской — запятая). Это стартовое значение для лимитной заявки: пользователь может его изменить. Для рыночной заявки поле скрыто, но значение всё равно заполняется — пригодится, если переключить тип на лимитный.
- **94** — `LoadOrderBook();` — перечитать стакан для нового актива: очистить старые уровни, загрузить заявки, пересчитать `BestBid`, `BestAsk`, `Spread`.
- **95** — `LoadRecentTrades();` — перечитать последние сделки по новому активу.
- **96** — `NotifyEstimateChanged();` — пересчитать оценочные объём, комиссию и итог: цена изменилась, значит и оценка тоже.
- **97–99** — закрывающие скобки `if`, сеттера и свойства.
- **100** — пустая строка.

**Почему выбор актива делает так много.** `SelectedAsset` — центральная точка формы: от него зависят поле цены, стакан, сделки и оценка. Сеттер срабатывает не только когда пользователь кликает по строке, но и при каждой загрузке списка: `LoadAssets` создаёт новые объекты `TradingAssetItem` и заново присваивает `SelectedAsset` (строки 316–317), поэтому сеттер запускается даже для того же по смыслу актива. На это свойство смотрят два элемента — таблица инструментов и `ComboBox`; оба привязаны к нему, так что выбор в любом из них синхронизируется.

Если присвоить `null` (например, список инструментов опустел), цена не очищается, а вот стакан и сделки очищаются — внутри `LoadOrderBook` и `LoadRecentTrades` есть проверка на `null`. Оценка пересчитывается: для рыночной заявки она станет нулевой (цен из стакана нет), а для лимитной продолжит считаться по введённой цене и количеству.

#### Строки 101–106. Свойство `SelectedOrder`

```csharp
101      public ExchangeOrder? SelectedOrder
102      {
103          get => _selectedOrder;
104          set => SetProperty(ref _selectedOrder, value);
105      }
106
```

- **101–105** — свойство выбранной заявки: геттер, сеттер, который только вызывает `SetProperty` (никаких побочных действий), и закрывающие скобки.
- **106** — пустая строка.

Значение приходит из `DataGrid.SelectedItem` таблицы «Мои заявки». На него опираются `CancelOrderCommand` (доступность кнопки) и `CancelOrder` (какую заявку отменять). После перезагрузки списка выбранная заявка восстанавливается по `Id` (строка 394). Выбор заявки на оценку новой заявки не влияет.

#### Строки 107–118. Свойство `SelectedSide`

```csharp
107      public OrderSideItem SelectedSide
108      {
109          get => _selectedSide;
110          set
111          {
112              if (SetProperty(ref _selectedSide, value))
113              {
114                  NotifyEstimateChanged();
115              }
116          }
117      }
118
```

- **107–111** — свойство `OrderSideItem SelectedSide`: геттер и сеттер с `SetProperty`.
- **112–115** — если значение изменилось, вызывается `NotifyEstimateChanged()`: пересчитываются `EstimatedValue`, `EstimatedCommission` и `EstimatedTotal`.
- **116–118** — закрывающие скобки и пустая строка.

Почему направление влияет на оценку: для рыночной заявки от него зависит, какую цену взять из стакана (покупка — `BestAsk`, продажа — `BestBid`), а для любой заявки — знак в `EstimatedTotal` (при покупке комиссия прибавляется к объёму, при продаже вычитается). В `PlaceOrder` выбранное значение передаётся в сервис как `SelectedSide.Value`.

#### Строки 119–133. Свойство `SelectedOrderType` и вычисляемый `IsLimitOrder`

```csharp
119      public OrderTypeItem SelectedOrderType
120      {
121          get => _selectedOrderType;
122          set
123          {
124              if (SetProperty(ref _selectedOrderType, value))
125              {
126                  OnPropertyChanged(nameof(IsLimitOrder));
127                  NotifyEstimateChanged();
128              }
129          }
130      }
131
132      public bool IsLimitOrder => SelectedOrderType.Value == OrderType.Limit;
133
```

- **119–124** — свойство `OrderTypeItem SelectedOrderType`, геттер и сеттер с `SetProperty`.
- **125–128** — при изменении типа: `OnPropertyChanged(nameof(IsLimitOrder))` — чтобы WPF перечитал вычисляемое свойство `IsLimitOrder` и показал или скрыл поле лимитной цены; затем `NotifyEstimateChanged()` — оценка зависит от того, откуда берётся цена (введённая пользователем или из стакана).
- **129–131** — закрывающие скобки и пустая строка.
- **132** — `public bool IsLimitOrder => SelectedOrderType.Value == OrderType.Limit;` — вычисляемое свойство без поля: `true`, только если выбран тип «Лимитная». На него завязаны три вещи: видимость блока «Лимитная цена» в XAML (`BooleanToVisibilityConverter`), обязательность проверки цены в `PlaceOrder` и выбор источника цены в `GetEstimatedPrice`.
- **133** — пустая строка.

При переключении с лимитной заявки на рыночную введённая цена не стирается — поле просто скрывается, а цена перестаёт учитываться. Если переключиться обратно, в поле останется прежнее значение.

#### Строки 134–157. Строковые поля ввода `QuantityText` и `PriceText`

```csharp
134      public string QuantityText
135      {
136          get => _quantityText;
137          set
138          {
139              if (SetProperty(ref _quantityText, value))
140              {
141                  NotifyEstimateChanged();
142              }
143          }
144      }
145
146      public string PriceText
147      {
148          get => _priceText;
149          set
150          {
151              if (SetProperty(ref _priceText, value))
152              {
153                  NotifyEstimateChanged();
154              }
155          }
156      }
157
```

- **134–144** — свойство `QuantityText`: геттер возвращает `_quantityText`; сеттер через `SetProperty` записывает новую строку и при реальном изменении вызывает `NotifyEstimateChanged()`. **145** — пустая строка.
- **146–156** — свойство `PriceText` устроено точно так же: `SetProperty`, затем `NotifyEstimateChanged()`. **157** — пустая строка.

Почему строки, а не числа: `TextBox` привязан к свойству с `UpdateSourceTrigger=PropertyChanged`, то есть источник обновляется на каждом нажатии клавиши. Пользователь может стереть значение, ввести минус, запятую или букву — всё это должно корректно помещаться в свойство, не вызывая ошибки преобразования. Разбор и проверка выполняются позже, при расчёте оценки (`DecimalInput.TryParsePositive`) и при нажатии «Разместить заявку». Пока введённое число невалидно, оценка просто равна 0 — это не ошибка, а «нет данных для расчёта». Сообщение об ошибке появится только при попытке разместить заявку.

#### Строки 158–183. Деньги: `CashBalance`, `AvailableCash`, `ReservedCash`

```csharp
158      public decimal CashBalance
159      {
160          get => _cashBalance;
161          private set
162          {
163              if (SetProperty(ref _cashBalance, value))
164              {
165                  OnPropertyChanged(nameof(ReservedCash));
166              }
167          }
168      }
169
170      public decimal AvailableCash
171      {
172          get => _availableCash;
173          private set
174          {
175              if (SetProperty(ref _availableCash, value))
176              {
177                  OnPropertyChanged(nameof(ReservedCash));
178              }
179          }
180      }
181
182      public decimal ReservedCash => CashBalance - AvailableCash;
183
```

- **158–168** — `CashBalance` — весь баланс брокерского счёта. Геттер возвращает поле, приватный сеттер вызывает `SetProperty` и, если значение изменилось, дополнительно уведомляет о `ReservedCash` (`OnPropertyChanged(nameof(ReservedCash))`). Значение читается из `Users.CashBalance` в `LoadAccount`.
- **169** — пустая строка.
- **170–180** — `AvailableCash` — свободные деньги, которыми можно распорядиться. Устроено так же: приватный сеттер уведомляет о `ReservedCash` при изменении. Значение приходит из `InvestmentDbContext.GetAvailableCash` (баланс минус резервы по активным лимитным заявкам на покупку).
- **181** — пустая строка.
- **182** — `public decimal ReservedCash => CashBalance - AvailableCash;` — вычисляемое свойство: сумма, зарезервированная под активные лимитные заявки на покупку. Не хранится отдельно, а выводится из двух других.
- **183** — пустая строка.

**Зачем уведомлять `ReservedCash` вручную.** У `ReservedCash` нет своего поля и сеттера, поэтому WPF сам не узнает, что оно изменилось, когда поменялся баланс или доступные деньги. Поэтому оба сеттера при изменении вызывают `OnPropertyChanged(nameof(ReservedCash))`. В `LoadAccount` сначала присваивается `CashBalance`, затем `AvailableCash`; промежуточное состояние (когда одно уже новое, а другое ещё старое) на экран не успевает попасть, а после второго присваивания все три числа согласованы.

**Смысл трёх чисел.** `CashBalance` — это реальные деньги на счёте; они меняются только при исполнении сделки (покупка списывает `стоимость + комиссия`, продажа зачисляет `стоимость − комиссия`). Когда вы ставите лимитную заявку на покупку, деньги пока не списываются, а **резервируются**: `CashBalance` остаётся прежним, `AvailableCash` уменьшается, `ReservedCash` растёт. После исполнения, отмены или частичного исполнения резерв пересчитывается. Резервируются только деньги под **лимитные заявки на покупку**; продажа резервирует бумаги (это видно в колонке «Доступно» у инструментов), а рыночная заявка не остаётся в стакане и ничего не резервирует. Пример: баланс 1 000 000 ₽, выставлена лимитная заявка на покупку 10 акций по 308,45 ₽. Стоимость — 3084,50 ₽, комиссия 0,05% — 1,54 ₽, резерв — 3086,04 ₽; `AvailableCash` станет 996 913,96 ₽, `ReservedCash` — 3086,04 ₽.

#### Строки 184–197. Лучшие цены и спред

```csharp
184      public decimal? BestBid
185      {
186          get => _bestBid;
187          private set => SetProperty(ref _bestBid, value);
188      }
189
190      public decimal? BestAsk
191      {
192          get => _bestAsk;
193          private set => SetProperty(ref _bestAsk, value);
194      }
195
196      public decimal? Spread => BestBid.HasValue && BestAsk.HasValue ? BestAsk - BestBid : null;
197
```

- **184–188** — `BestBid` — лучшая (максимальная) цена заявки на покупку в стакане; `decimal?`, потому что заявок на покупку может не быть. Геттер и приватный сеттер с `SetProperty`.
- **189** — пустая строка.
- **190–194** — `BestAsk` — лучшая (минимальная) цена заявки на продажу; тоже `decimal?`.
- **195** — пустая строка.
- **196** — `Spread => BestBid.HasValue && BestAsk.HasValue ? BestAsk - BestBid : null;` — спред, разница между лучшей ценой продажи и лучшей ценой покупки. Вычисляется, только если в стакане есть обе стороны; иначе `null`, и в интерфейсе выводится «—» (XAML: `TargetNullValue='—'`, `FallbackValue='—'`).
- **197** — пустая строка.

**Термины.** `Bid` (бид) — заявка на **покупку**: тот, кто её выставил, готов купить по этой цене. `Ask` (аск) — заявка на **продажу**: владелец готов продать. «Лучший бид» — самая высокая цена покупки, «лучший аск» — самая низкая цена продажи. В интерфейсе подписи даны с точки зрения пользователя: «Лучшая покупка» привязана к `BestBid` (по этой цене можно продать), «Лучшая продажа» — к `BestAsk` (по этой цене можно купить). Если обе стороны есть, спред обычно неотрицателен: покупатели не готовы платить больше, чем просят продавцы. Значения заполняются в `LoadOrderBook` (строки 359–360): «лучшие» цены стоят первыми в отсортированных списках `Bids` и `Asks`. Уведомление о спреде отправляется в конце `LoadOrderBook` (строка 361); о возможном пропуске уведомления при `null` — в «Тонких местах».

#### Строки 198–214. Оценочные величины и сообщение о статусе

```csharp
198      public decimal EstimatedValue => GetEstimatedPrice() is decimal price
199          && DecimalInput.TryParsePositive(QuantityText, out var quantity)
200              ? quantity * price
201              : 0;
202
203      public decimal EstimatedCommission => ExchangeRules.CalculateCommission(EstimatedValue);
204
205      public decimal EstimatedTotal => SelectedSide.Value == OrderSide.Buy
206          ? EstimatedValue + EstimatedCommission
207          : EstimatedValue - EstimatedCommission;
208
209      public string StatusMessage
210      {
211          get => _statusMessage;
212          private set => SetProperty(ref _statusMessage, value);
213      }
214
```

- **198–201** — `EstimatedValue` — оценочный объём сделки без комиссии. Выражение читается так: если `GetEstimatedPrice()` вернул не `null` (pattern matching `is decimal price`) **и** `QuantityText` удалось разобрать как положительное число (`TryParsePositive`, результат в `quantity`), то результат — `quantity * price`; иначе `0`. `&&` работает с коротким замыканием: если цены нет, количество даже не разбирается. Переменная `quantity`, объявленная через `out var` прямо в условии, доступна только в ветке «истина». Ноль — безопасное значение для отображения, когда ввод ещё неполный.
- **202** — пустая строка.
- **203** — `EstimatedCommission` — комиссия от оценочного объёма: `ExchangeRules.CalculateCommission(EstimatedValue)`. Правило — 0,05% (`CommissionRate = 0.0005m`), округление до копеек «от нуля» (`MidpointRounding.AwayFromZero`). Пример: объём 308,45 ₽ → 0,154225 → 0,15 ₽.
- **204** — пустая строка.
- **205–207** — `EstimatedTotal` — «Итого» по заявке: для покупки `EstimatedValue + EstimatedCommission` (столько денег нужно), для продажи `EstimatedValue - EstimatedCommission` (столько получим на руки). Направление берётся из `SelectedSide.Value`.
- **208** — пустая строка.
- **209–213** — `StatusMessage`: геттер и приватный сеттер с `SetProperty`. Строка привязана к `TextBlock` под кнопкой «Разместить заявку». Её выставляют `PlaceOrder` и `CancelOrder` (сообщение сервиса или пустая строка при ошибке) и `Refresh` («Стакан, баланс и заявки обновлены.»). `Reload` её не трогает.
- **214** — пустая строка.

Оценка нужна, чтобы пользователь видел порядок суммы до нажатия кнопки: объём, комиссию и итог. Она **приблизительная**: для рыночной заявки берётся только верхняя цена стакана, реальная сделка может пройти по нескольким уровням и на другую сумму, а комиссия при частичном исполнении считается по каждому исполнению. Для лимитной заявки оценка идёт по введённой цене, хотя исполнение происходит по цене встречной заявки (для покупателя — не выше его лимита, для продавца — не ниже). Все три свойства вычисляемые, поэтому после любого изменения входных данных вызывается `NotifyEstimateChanged()`.

#### Строки 215–241. `PlaceOrder`: проверка ввода

```csharp
215      private void PlaceOrder()
216      {
217          if (SelectedAsset is null)
218          {
219              _dialogService.ShowError("Выберите актив для торговли.");
220              return;
221          }
222
223          if (!DecimalInput.TryParsePositive(QuantityText, out var quantity))
224          {
225              _dialogService.ShowError(
226                  "Количество должно быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
227              return;
228          }
229
230          decimal? limitPrice = null;
231          if (IsLimitOrder)
232          {
233              if (!DecimalInput.TryParsePositive(PriceText, out var price))
234              {
235                  _dialogService.ShowError(
236                      "Цена лимитной заявки должна быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
237                  return;
238              }
239              limitPrice = price;
240          }
241
```

- **215–216** — объявление `private void PlaceOrder()` и открывающая скобка. Метод вызывается командой `PlaceOrderCommand` (кнопка «Разместить заявку»).
- **217–221** — проверка, что выбран актив: если `SelectedAsset is null`, показываем «Выберите актив для торговли.» и выходим. Это страховка: в обычном интерфейсе актив выбирается автоматически при загрузке, но при пустом справочнике он может быть `null`.
- **223–228** — разбор количества: `DecimalInput.TryParsePositive(QuantityText, out var quantity)`. Метод `TryParsePositive` возвращает `true`, только если строку удалось разобрать как число (принимаются русская и инвариантная запись, пробелы вычищаются) и оно удовлетворяет правилам: больше нуля, не больше `999_999_999_999.999999` и не более шести знаков после запятой. При ошибке показывается сообщение «Количество должно быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.» и выполняется `return`. Переменная `quantity` объявлена через `out var` и используется ниже при вызове сервиса.
- **229** — пустая строка.
- **230** — `decimal? limitPrice = null;` — цена для сервиса. У рыночной заявки цены нет, поэтому начальное значение `null`; для лимитной оно будет заполнено в строке 239.
- **231–240** — если выбрана лимитная заявка (`IsLimitOrder`), цена обязательна: `DecimalInput.TryParsePositive(PriceText, out var price)`. При ошибке — сообщение «Цена лимитной заявки должна быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.» и `return`. Если цена корректна, **239** присваивает её в `limitPrice` (неявное преобразование `decimal` → `decimal?`). Для рыночной заявки блок пропускается, и в сервис уходит `null` — введённый текст цены игнорируется.
- **241** — пустая строка перед вызовом сервиса.

Проверки в ViewModel нужны, чтобы быстро показать пользователю понятную ошибку и не гонять заведомо неверный запрос в сервис. Но это не единственная линия защиты: `TradingService.PlaceOrder` **повторно** проверяет количество и цену (а также блокировку пользователя, достаточность средств и бумаг). Это правильно: сервис — авторитетный источник правил, его можно вызвать и не из этого экрана (например, из теста), поэтому он не должен полагаться на проверки UI.

#### Строки 242–259. `PlaceOrder`: вызов сервиса и обработка результата

```csharp
242          var result = _tradingService.PlaceOrder(
243              SelectedAsset.AssetId,
244              SelectedSide.Value,
245              SelectedOrderType.Value,
246              quantity,
247              limitPrice);
248          if (!result.Success)
249          {
250              StatusMessage = string.Empty;
251              _dialogService.ShowError(result.Message);
252              Reload();
253              return;
254          }
255
256          StatusMessage = result.Message;
257          QuantityText = "1";
258          Reload();
259      }
```

- **242–247** — вызов `_tradingService.PlaceOrder(...)`: передаются `AssetId` выбранного инструмента, направление `SelectedSide.Value`, тип `SelectedOrderType.Value`, разобранное количество и цена (или `null` для рыночной заявки). Сервис в одной транзакции создаёт заявку, проверяет средства/бумаги, подбирает встречные заявки по правилу «цена → время», исполняет сделку (списывает деньги покупателя, зачисляет продавцу, обновляет остатки заявок и создаёт две операции с общим `TradeGroupId`) и возвращает `ServiceResult` с флагом `Success` и текстом `Message`. Подробности — в главе о биржевом сервисе.
- **248–254** — ветка ошибки (`!result.Success`): **250** — очищаем `StatusMessage` (чтобы под кнопкой не осталось старого сообщения об успехе); **251** — показываем пользователю `result.Message` (это может быть «Недостаточно средств с учётом резерва и комиссии. Доступно: … ₽.», «Недостаточно актива с учётом других заявок. Доступно: …», «Рыночная заявка не исполнена: …» и т. п.); **252** — `Reload()`; **253** — `return`. Перезагрузка после ошибки нужна, чтобы привести экран в соответствие с реальным состоянием БД: пока пользователь заполнял форму, стакан и остатки могли измениться (например, кто-то снял заявку или купил бумаги), а сервис при отказе мог успеть откатить транзакцию. Количество при этом не сбрасывается — пользователь может исправить его и повторить.
- **255** — пустая строка.
- **256** — `StatusMessage = result.Message;` — при успехе показываем сообщение сервиса: «Заявка №… исполнена полностью: … по средней цене … ₽. Комиссия: … ₽.», «Исполнено … из …. Остаток … размещён в стакане.», «Лимитная заявка №… размещена в стакане.» и т. п.
- **257** — `QuantityText = "1";` — сбрасываем количество на единицу для следующей заявки. Присваивание идёт через сеттер, поэтому сразу пересчитываются оценки.
- **258** — `Reload();` — перечитываем инструменты, счёт, стакан, заявки и сделки: после сделки изменились баланс, доступные количества, стакан и список заявок. `StatusMessage` при этом сохраняется — `Reload` его не трогает.
- **259** — закрывающая скобка метода.

**Что важно сказать про сброс полей.** После успеха количество сбрасывается в «1», а вот цена не очищается явно — но `Reload()` вызывает `LoadAssets`, тот пересоздаёт элементы и заново присваивает `SelectedAsset`, а сеттер `SelectedAsset` (строки 90–93) подставляет в `PriceText` текущую цену актива. Поэтому фактически после любого `Reload` — успешной заявки, ошибки или кнопки «Обновить» — поле цены показывает текущую рыночную цену выбранного инструмента, а не то, что ввёл пользователь. Направление и тип заявки при этом сохраняются.

#### Строки 260–279. `CancelOrder`

```csharp
260
261      private void CancelOrder()
262      {
263          if (SelectedOrder is null)
264          {
265              return;
266          }
267
268          var result = _tradingService.CancelOrder(SelectedOrder.Id);
269          if (!result.Success)
270          {
271              StatusMessage = string.Empty;
272              _dialogService.ShowError(result.Message);
273              Reload();
274              return;
275          }
276
277          StatusMessage = result.Message;
278          Reload();
279      }
```

- **260** — пустая строка.
- **261–262** — объявление `private void CancelOrder()` и открывающая скобка.
- **263–266** — если `SelectedOrder is null`, просто выходим. Кнопка «Отменить выбранную» в этом случае и так неактивна благодаря `CanExecute` (строка 55), но защита в самом методе нужна: команду можно вызвать программно (`Execute(null)`), да и выбранная заявка могла обнулиться между проверкой и нажатием.
- **268** — `var result = _tradingService.CancelOrder(SelectedOrder.Id);` — просим сервис отменить заявку по `Id`. Сервис сам проверяет, что заявка принадлежит текущему пользователю и активна (`Open` или `PartiallyFilled`), меняет статус на `Cancelled` и сохраняет. После отмены зарезервированные под неё деньги или бумаги снова становятся доступны.
- **269–275** — ошибка: очистить статус, показать `result.Message` (например, «Заявка не найдена.», «Исполненную или отменённую заявку нельзя отменить.», «Не удалось отменить заявку. Обновите данные и попробуйте ещё раз.»), перезагрузить экран и выйти. Перезагрузка особенно важна, если заявка уже успела исполниться: пользователь увидит актуальный статус.
- **276** — пустая строка.
- **277** — `StatusMessage = result.Message;` — при успехе показываем сообщение вида «Заявка №… отменена. Зарезервированные средства снова доступны.».
- **278** — `Reload();` — обновляем счёт, стакан, список заявок и доступные количества.
- **279** — закрывающая скобка метода.

После перезагрузки `LoadOrders` попытается снова выбрать ту же заявку по `Id` (строка 394). Отменённая заявка остаётся в списке «Мои заявки» со статусом «Отменена», поэтому выделение обычно сохраняется.

#### Строки 280–296. `Refresh` и `Reload`

```csharp
280
281      private void Refresh()
282      {
283          Reload();
284          StatusMessage = "Стакан, баланс и заявки обновлены.";
285      }
286
287      private void Reload()
288      {
289          _context.ChangeTracker.Clear();
290          LoadAssets();
291          LoadAccount();
292          LoadOrderBook();
293          LoadOrders();
294          LoadRecentTrades();
295          NotifyEstimateChanged();
296      }
```

- **280** — пустая строка.
- **281–285** — `Refresh`: **283** — `Reload()`; **284** — `StatusMessage = "Стакан, баланс и заявки обновлены.";`. В отличие от обновления портфеля, подтверждение не запрашивается — несохранённых «целей» здесь нет. Введённые количество, направление и тип сохраняются, но `PriceText` обновится на текущую цену (из-за пересоздания `SelectedAsset` в `LoadAssets`).
- **286** — пустая строка.
- **287–288** — объявление `private void Reload()` и открывающая скобка.
- **289** — `_context.ChangeTracker.Clear();` — очистка трекера. Хотя все прямые запросы этого класса используют `AsNoTracking`, служебные методы контекста `GetTradableQuantity` / `GetAvailableCash` (через `GetReservedQuantity` и `GetAvailableCash`) читают активные заявки **без** `AsNoTracking`, и эти заявки попадают в трекер. `Clear()` отсоединяет их, чтобы не копить устаревшие объекты и не получить конфликт при будущих изменениях. Кроме того, это простая страховка на случай, если в классе появятся отслеживаемые запросы. У `TradingService` из-за transient-регистрации собственный экземпляр контекста, поэтому его изменения в трекере ViewModel всё равно не отражаются — данные после операций сервиса нужно перечитывать.
- **290** — `LoadAssets();` — перечитать инструменты и их доступное количество; заодно выбирается актив (и через сеттер `SelectedAsset` загружаются стакан, сделки и оценка).
- **291** — `LoadAccount();` — перечитать баланс и доступные деньги.
- **292** — `LoadOrderBook();` — перечитать стакан выбранного актива.
- **293** — `LoadOrders();` — перечитать свои заявки.
- **294** — `LoadRecentTrades();` — перечитать последние сделки.
- **295** — `NotifyEstimateChanged();` — пересчитать оценки: после обновления могли измениться цена, стакан, а значит и `BestBid`/`BestAsk`.
- **296** — закрывающая скобка метода.

Порядок вызовов не случаен: сначала нужны `Assets` и выбранный `SelectedAsset` (от него зависят стакан и сделки), затем счёт, затем зависимые от выбора списки. Заметим, что `LoadAssets` через сеттер `SelectedAsset` уже вызывает `LoadOrderBook` и `LoadRecentTrades`, а строки 292 и 294 вызывают их ещё раз — это лишние запросы, но на корректность не влияет (см. «Тонкие места»).

#### Строки 297–318. `LoadAssets`

```csharp
297
298      private void LoadAssets()
299      {
300          var currentUserId = _session.CurrentUser!.Id;
301          var selectedAssetId = SelectedAsset?.AssetId;
302          var assets = _context.Assets.AsNoTracking().OrderBy(asset => asset.Ticker).ToList();
303          Assets.Clear();
304          foreach (var asset in assets)
305          {
306              Assets.Add(new TradingAssetItem
307              {
308                  AssetId = asset.Id,
309                  Ticker = asset.Ticker,
310                  Name = asset.Name,
311                  AvailableQuantity = _context.GetTradableQuantity(currentUserId, asset.Id),
312                  CurrentPrice = asset.CurrentPrice
313              });
314          }
315
316          SelectedAsset = Assets.FirstOrDefault(asset => asset.AssetId == selectedAssetId)
317              ?? Assets.FirstOrDefault();
318      }
```

- **297** — пустая строка.
- **298** — объявление `private void LoadAssets()`.
- **300** — `currentUserId` — идентификатор текущего пользователя: по нему считается доступное количество.
- **301** — `selectedAssetId` — запоминаем `AssetId` выбранного сейчас инструмента (или `null`), чтобы после перезагрузки списка выбрать тот же.
- **302** — запрос всех активов: `AsNoTracking()` (нам не нужно их изменять), сортировка по тикеру, `ToList()`. Справочник активов — общий для всех пользователей, поэтому фильтра по `UserId` здесь нет.
- **303** — `Assets.Clear()` — очищаем коллекцию; таблица и `ComboBox` временно опустеют.
- **304–314** — цикл по активам: **306–313** — для каждого создаётся новый `TradingAssetItem`: `AssetId` — идентификатор для выбора и заявок, `Ticker` — для отображения в таблице и `ComboBox`, `Name` — название актива (в `TradingView.xaml` сейчас не выводится, но заполняется в объекте), `AvailableQuantity = _context.GetTradableQuantity(currentUserId, asset.Id)` — **доступное пользователю количество с учётом резерва под активные заявки на продажу**, `CurrentPrice` — текущая цена. `GetTradableQuantity` = куплено − продано − зарезервировано под активные продажи (подробно — в `InvestmentDbContext`). Запрос выполняется для каждого актива отдельно, то есть получается N+1 обращений к БД; для небольшого справочника это допустимо. **314** — конец цикла, **315** — пустая строка.
- **316–317** — восстановление выбора: ищем в новом списке элемент с тем же `AssetId`; если не нашли (или раньше ничего не было выбрано) — берём первый; если список пуст — `null`. Поскольку элементы созданы заново, присваивание `SelectedAsset` запускает сеттер (строки 88–96): подставляется цена, загружаются стакан и сделки, пересчитывается оценка. Если раньше был выбран тот же по смыслу актив, он всё равно будет «новым» объектом, поэтому сеттер выполнится.
- **318** — закрывающая скобка метода.

**Почему доступное количество — не просто остаток бумаг.** Если пользователь выставил заявку на продажу 5 акций, эти 5 акций зарезервированы: продать их второй раз нельзя. Поэтому в колонке «Доступно» показывается остаток за вычетом резервов активных заявок на продажу. Ручные операции с вкладки «Операции» тоже учитываются — они меняют остаток бумаг.

#### Строки 319–328. `LoadAccount`

```csharp
319
320      private void LoadAccount()
321      {
322          var userId = _session.CurrentUser!.Id;
323          CashBalance = _context.Users.AsNoTracking()
324              .Where(user => user.Id == userId)
325              .Select(user => user.CashBalance)
326              .Single();
327          AvailableCash = _context.GetAvailableCash(userId);
328      }
```

- **319** — пустая строка.
- **320** — объявление `private void LoadAccount()`.
- **322** — `userId` — владелец счёта.
- **323–326** — запрос баланса: из `Users` берётся строка с нужным `Id`, выбирается только `CashBalance`, `Single()` возвращает одно значение `decimal`. Условие `Id == userId` и первичный ключ гарантируют ровно одну строку; если пользователя вдруг нет, `Single()` выбросит исключение (в нормальной работе сессия всегда указывает на существующего пользователя). `AsNoTracking` здесь не обязателен (результат — скаляр, сущность не отслеживается), но не мешает. Присваивание идёт в `CashBalance`, чей сеттер уведомляет и `ReservedCash`.
- **327** — `AvailableCash = _context.GetAvailableCash(userId);` — доступные деньги. Метод контекста берёт баланс пользователя и вычитает резервы по всем его активным лимитным заявкам на покупку. Резерв одной заявки считает `ExchangeRules.GetReservedCash`: `RemainingQuantity * LimitPrice` плюс недоплаченная комиссия (комиссия от уже исполненной и оставшейся суммы минус уже уплаченная). Присваивание идёт в `AvailableCash`, его сеттер тоже уведомляет `ReservedCash`.
- **328** — закрывающая скобка метода.

После этого `ReservedCash = CashBalance - AvailableCash` — это суммарный резерв под активные лимитные заявки на покупку. Свободные деньги (`AvailableCash`) — именно то, что сервис проверяет при размещении новой лимитной покупки и чем ограничивает рыночную покупку.

#### Строки 329–362. `LoadOrderBook`

```csharp
329
330      private void LoadOrderBook()
331      {
332          Bids.Clear();
333          Asks.Clear();
334          BestBid = null;
335          BestAsk = null;
336          if (SelectedAsset is null)
337          {
338              return;
339          }
340
341          var orders = _context.ExchangeOrders.AsNoTracking()
342              .Where(order => order.AssetId == SelectedAsset.AssetId
343                  && order.Type == OrderType.Limit
344                  && order.RemainingQuantity > 0
345                  && (order.Status == OrderStatus.Open || order.Status == OrderStatus.PartiallyFilled)
346                  && !order.User.IsBlocked)
347              .Select(order => new OrderBookEntry(order.Side, order.LimitPrice!.Value, order.RemainingQuantity))
348              .ToList();
349
350          foreach (var level in GetLevels(orders, OrderSide.Buy).Take(8))
351          {
352              Bids.Add(level);
353          }
354          foreach (var level in GetLevels(orders, OrderSide.Sell).Take(8))
355          {
356              Asks.Add(level);
357          }
358
359          BestBid = Bids.FirstOrDefault()?.Price;
360          BestAsk = Asks.FirstOrDefault()?.Price;
361          OnPropertyChanged(nameof(Spread));
362      }
```

- **329** — пустая строка.
- **330–331** — объявление `private void LoadOrderBook()` и открывающая скобка.
- **332–333** — очищаем `Bids` и `Asks`; таблицы стакана опустеют, пока идёт загрузка.
- **334–335** — сбрасываем лучшие цены в `null` (сеттеры уведомят привязки; в интерфейсе появится «—», если новых цен не будет).
- **336–339** — если актив не выбран, выходим: стакан пуст. (Тонкость с уведомлением `Spread` в этом раннем выходе — в «Тонких местах».)
- **340** — пустая строка.
- **341–348** — запрос заявок для стакана:
  - **341** — `_context.ExchangeOrders.AsNoTracking()` — читаем без отслеживания;
  - **342** — только по выбранному активу;
  - **343** — только **лимитные** заявки: рыночные не остаются в стакане (неисполненный остаток рыночной заявки отменяется сервисом);
  - **344** — только с ненулевым остатком;
  - **345** — только активные статусы `Open` (стоит в стакане) или `PartiallyFilled` (частично исполнена, остаток стоит);
  - **346** — `!order.User.IsBlocked` — заявки заблокированных пользователей в стакане не показываются и не доступны для исполнения. Навигация `order.User` используется прямо в `Where`: EF Core переведёт это в `JOIN` с таблицей пользователей, `Include` для фильтрации не нужен;
  - **347** — проекция в `OrderBookEntry`: берём только сторону, цену и остаток. `order.LimitPrice!.Value` — у лимитной заявки цена гарантированно есть по логике сервиса; `!` подавляет предупреждение компилятора о nullable, в рантайме проверки нет (если бы в БД оказалась лимитная заявка с `NULL`, здесь было бы исключение);
  - **348** — `ToList()` — запрос выполняется, данные читаются в память; дальнейшая группировка идёт на стороне C#.
  - Фильтра по `UserId` здесь **нет**: стакан общий для всех пользователей. Собственные заявки в нём тоже видны; сервис при подборе встречных заявок исключает сделки пользователя с самим собой (`order.UserId != incomingOrder.UserId`), поэтому нажать «купить» против своей же заявки не получится.
- **350–353** — уровни покупок: `GetLevels(orders, OrderSide.Buy)` группирует и сортирует заявки по убыванию цены, `.Take(8)` берёт восемь лучших уровней, каждый добавляется в `Bids`.
- **354–357** — то же для продаж: `GetLevels(orders, OrderSide.Sell)` сортирует по возрастанию цены, берутся восемь лучших (самых дешёвых) уровней и добавляются в `Asks`.
- **359** — `BestBid = Bids.FirstOrDefault()?.Price;` — лучшая цена покупки. Список отсортирован по убыванию, поэтому первый элемент — самый дорогой бид. `FirstOrDefault()` вернёт `null`, если список пуст, а `?.Price` превратит это в `null` для `decimal?`.
- **360** — `BestAsk = Asks.FirstOrDefault()?.Price;` — лучшая цена продажи: список отсортирован по возрастанию, первый элемент — самый дешёвый аск.
- **361** — `OnPropertyChanged(nameof(Spread));` — уведомляем WPF о пересчёте вычисляемого спреда: он зависит от `BestBid` и `BestAsk`, но сам уведомления не получает.
- **362** — закрывающая скобка метода.

**Что важно понимать про «Top-8».** В стакане показываются только восемь лучших ценовых уровней с каждой стороны. Это именно уровни (разные цены), а не восемь заявок: на одном уровне может стоять несколько заявок. Более глубокие заявки в интерфейсе не видны, но они остаются в БД и могут участвовать в исполнении рыночной заявки или встречной лимитной, если цена дойдёт до них. `BestBid` и `BestAsk` — это первый элемент соответствующего списка, то есть самая выгодная цена для контрагента.

#### Строки 363–378. `GetLevels`: агрегация заявок в уровни

```csharp
363
364      private static IEnumerable<OrderBookLevel> GetLevels(
365          IEnumerable<OrderBookEntry> orders,
366          OrderSide side)
367      {
368          return orders
369              .Where(order => order.Side == side)
370              .GroupBy(order => order.Price)
371              .Select(group => new OrderBookLevel
372              {
373                  Price = group.Key,
374                  Quantity = group.Sum(order => order.RemainingQuantity),
375                  OrderCount = group.Count()
376              })
377              .OrderBy(level => side == OrderSide.Buy ? -level.Price : level.Price);
378      }
```

- **363** — пустая строка.
- **364–366** — сигнатура `private static IEnumerable<OrderBookLevel> GetLevels(IEnumerable<OrderBookEntry> orders, OrderSide side)`: метод статический (не использует поля экземпляра), принимает заявки и сторону, возвращает последовательность уровней. `IEnumerable<T>` означает отложенное выполнение: результат — описание конвейера, который отработает, когда его начнут перебирать (`Take(8)` в `foreach`).
- **367** — открывающая скобка.
- **368** — начинаем конвейер с входных заявок.
- **369** — `.Where(order => order.Side == side)` — оставляем только покупки или только продажи (в `orders` лежат заявки обеих сторон).
- **370** — `.GroupBy(order => order.Price)` — группируем по цене: все заявки с одинаковой ценой попадают в одну группу. `group.Key` — цена группы.
- **371–376** — каждая группа превращается в один `OrderBookLevel`: **373** — цена уровня; **374** — `Quantity = group.Sum(order => order.RemainingQuantity)` — суммарное количество всех заявок на этой цене; **375** — `OrderCount = group.Count()` — сколько заявок сформировали уровень. Пример: две заявки на покупку по 100 ₽ с остатками 10 и 5 дадут уровень «100 ₽, количество 15, заявок 2».
- **377** — `.OrderBy(level => side == OrderSide.Buy ? -level.Price : level.Price)` — сортировка: для покупок по убыванию цены (минус перед `Price`), для продаж по возрастанию. Так первым всегда идёт самый выгодный уровень: у покупок — максимальная цена, у продаж — минимальная.
- **378** — закрывающая скобка метода.

Метод вызывается дважды — в строках 350 и 354; каждому вызову передаётся весь список заявок, а `Where` внутри оставляет нужную сторону.

#### Строки 379–395. `LoadOrders`: свои заявки, последние 50

```csharp
379
380      private void LoadOrders()
381      {
382          var selectedOrderId = SelectedOrder?.Id;
383          Orders.Clear();
384          foreach (var order in _context.ExchangeOrders.AsNoTracking()
385                       .Include(order => order.Asset)
386                       .Where(order => order.UserId == _session.CurrentUser!.Id)
387                       .OrderByDescending(order => order.CreatedAt)
388                       .ThenByDescending(order => order.Id)
389                       .Take(50)
390                       .ToList())
391          {
392              Orders.Add(order);
393          }
394          SelectedOrder = Orders.FirstOrDefault(order => order.Id == selectedOrderId);
395      }
```

- **379** — пустая строка.
- **380–381** — объявление `private void LoadOrders()` и открывающая скобка.
- **382** — `selectedOrderId` — запоминаем `Id` выбранной заявки (или `null`), чтобы восстановить выделение после перезагрузки.
- **383** — `Orders.Clear()` — очищаем таблицу «Мои заявки».
- **384–390** — запрос: `AsNoTracking()`; **385** — `.Include(order => order.Asset)` — подгружаем связанный актив, потому что в XAML колонка «Актив» привязана к `Asset.Ticker`, а ленивая загрузка в EF Core по умолчанию не включена (без `Include` `Asset` был бы `null`, и колонка осталась бы пустой); **386** — только заявки текущего пользователя (в отличие от стакана); **387** — сортировка по `CreatedAt` по убыванию (сначала новые); **388** — при равном времени — по `Id` по убыванию (позже созданная заявка выше); **389** — `.Take(50)` — не больше 50 последних заявок; **390** — `ToList()` — выполняем запрос.
- **391–393** — цикл добавляет загруженные заявки в `Orders`.
- **394** — восстановление выделения: ищем заявку с сохранённым `Id`; если её больше нет среди последних 50 (или она была `null`), выбирается `null`. Это же присваивание через `SetProperty` обновляет доступность `CancelOrderCommand`.
- **395** — закрывающая скобка метода.

Итак, в таблице «Мои заявки» видны только собственные заявки — любые статусы (в стакане, частично исполнена, исполнена, отменена), последние 50, с тикером актива. Стакан же показывает активные лимитные заявки всех пользователей, но без имён владельцев. Ограничение в 50 заявок — это осознанное упрощение; его побочный эффект (старая активная заявка может выпасть из списка и стать недоступной для отмены из интерфейса) описан в «Тонких местах».

#### Строки 396–416. `LoadRecentTrades`: последние 12 биржевых сделок

```csharp
396
397      private void LoadRecentTrades()
398      {
399          RecentTrades.Clear();
400          if (SelectedAsset is null)
401          {
402              return;
403          }
404
405          foreach (var trade in _context.Transactions.AsNoTracking()
406                       .Where(transaction => transaction.AssetId == SelectedAsset.AssetId
407                           && transaction.TradeGroupId != null
408                           && transaction.Type == TransactionType.Sell)
409                       .OrderByDescending(transaction => transaction.Date)
410                       .ThenByDescending(transaction => transaction.Id)
411                       .Take(12)
412                       .ToList())
413          {
414              RecentTrades.Add(trade);
415          }
416      }
```

- **396** — пустая строка.
- **397–398** — объявление `private void LoadRecentTrades()` и открывающая скобка.
- **399** — `RecentTrades.Clear()`.
- **400–403** — если актив не выбран, выходим (таблица останется пустой).
- **405–412** — запрос сделок:
  - **405** — `_context.Transactions.AsNoTracking()` — читаем таблицу операций без отслеживания;
  - **406** — только по выбранному активу;
  - **407** — `transaction.TradeGroupId != null` — только **биржевые** сделки: `TradingService` при исполнении каждой сделки создаёт две записи операций (покупка для покупателя и продажа для продавца) с одним и тем же `TradeGroupId` — случайным `Guid`. У ручных операций с вкладки «Операции» `TradeGroupId` равен `null`, поэтому они сюда не попадают;
  - **408** — `transaction.Type == TransactionType.Sell` — берём только «продажную» строку пары. В каждой биржевой сделке ровно одна строка `Buy` и одна строка `Sell` с одинаковыми `Price` и `Quantity`; если показывать обе, каждая сделка появилась бы в таблице дважды. Строка `Sell` выбрана как представитель пары (цена, количество и время у неё те же);
  - **409–410** — сортировка: сначала по дате по убыванию, при равенстве — по `Id` по убыванию;
  - **411** — `.Take(12)` — последние 12 сделок;
  - **412** — `ToList()` — выполняем запрос.
- **413–415** — добавляем сделки в `RecentTrades`. **416** — закрывающая скобка метода.

Таблица «Последние сделки» — общая для всех пользователей: фильтра по `UserId` нет, показываются сделки по выбранному активу, совершённые кем угодно. В XAML из `InvestmentTransaction` используются `Date` (формат `HH:mm:ss`), `Price`, `Quantity` и вычисляемое `Volume = Quantity * Price`; комиссия и контрагент в таблице не показываются.

#### Строки 417–426. `GetEstimatedPrice`: откуда берётся цена для оценки

```csharp
417
418      private decimal? GetEstimatedPrice()
419      {
420          if (IsLimitOrder)
421          {
422              return DecimalInput.TryParsePositive(PriceText, out var price) ? price : null;
423          }
424
425          return SelectedSide.Value == OrderSide.Buy ? BestAsk : BestBid;
426      }
```

- **417** — пустая строка.
- **418** — объявление `private decimal? GetEstimatedPrice()` — возвращает цену или `null`, если её не из чего взять.
- **420–423** — для лимитной заявки цена берётся из `PriceText`: если строка разбирается как положительное число, возвращается она; иначе `null`. Тогда `EstimatedValue` станет 0, пока пользователь не введёт корректную цену.
- **425** — для рыночной заявки: `SelectedSide.Value == OrderSide.Buy ? BestAsk : BestBid` — при покупке берётся лучшая цена **продажи** (`BestAsk`: столько просят продавцы, по такой цене мы купим), при продаже — лучшая цена **покупки** (`BestBid`: столько предлагают покупатели, по такой цене мы продадим). Если соответствующая сторона стакана пуста, вернётся `null`, и оценка будет нулевой.
- **426** — закрывающая скобка метода.

Почему для рыночной заявки именно так: рыночная заявка исполняется по встречным заявкам. Покупатель «снимает» лучшие продажи (начиная с минимальной цены), продавец — лучшие покупки (начиная с максимальной). Оценка использует только верхний уровень; если его объёма не хватает, реальное исполнение пойдёт по следующим ценам, и средняя цена окажется хуже. Поэтому «Итого» — ориентир, а не гарантированная сумма.

#### Строки 427–433. `NotifyEstimateChanged`: ручное уведомление об оценках

```csharp
427
428      private void NotifyEstimateChanged()
429      {
430          OnPropertyChanged(nameof(EstimatedValue));
431          OnPropertyChanged(nameof(EstimatedCommission));
432          OnPropertyChanged(nameof(EstimatedTotal));
433      }
```

- **427** — пустая строка.
- **428–429** — объявление `private void NotifyEstimateChanged()` и открывающая скобка.
- **430** — `OnPropertyChanged(nameof(EstimatedValue));` — «объём изменился».
- **431** — `OnPropertyChanged(nameof(EstimatedCommission));` — «комиссия изменилась».
- **432** — `OnPropertyChanged(nameof(EstimatedTotal));` — «итог изменился».
- **433** — закрывающая скобка метода.

Все три свойства — вычисляемые, без собственных полей и сеттеров, поэтому WPF не узнает об их изменении сам. Метод вызывается из сеттеров `SelectedAsset` (96), `SelectedSide` (114), `SelectedOrderType` (127), `QuantityText` (141), `PriceText` (152) и в конце `Reload` (295). Он не уведомляет `IsLimitOrder` (это делает сеттер типа, строка 126) и не уведомляет `Spread` (это делает `LoadOrderBook`, строка 361).

#### Строки 434–440. `Dispose` и закрытие класса

```csharp
434
435      public override void Dispose()
436      {
437          _context.Dispose();
438          base.Dispose();
439      }
440  }
```

- **434** — пустая строка.
- **435–436** — `public override void Dispose()` и открывающая скобка.
- **437** — `_context.Dispose();` — закрывает контекст EF Core этого ViewModel и его соединение с SQLite. Вызывается `MainViewModel.Navigate` при уходе с вкладки (перед созданием новой ViewModel) и `MainViewModel.Dispose` при выходе из приложения.
- **438** — `base.Dispose();` — `GC.SuppressFinalize(this)` из базового класса.
- **439** — закрывающая скобка метода.
- **440** — закрывающая скобка класса.

`TradingService` здесь не освобождается: ViewModel не владеет им и не может его закрыть (интерфейс `ITradingService` не наследует `IDisposable`); временный контекст сервиса находится в зоне ответственности DI-контейнера. Событий, на которые подписан сам ViewModel, нет, поэтому отписываться в `Dispose` не от чего. После `Dispose` команды ViewModel использовать нельзя — контекст закрыт.

### Тонкие места

1. **Двойная загрузка стакана и сделок при каждом `Reload`.** `Reload` вызывает `LoadAssets`, а тот присваивает `SelectedAsset`, чей сеттер уже выполняет `LoadOrderBook` и `LoadRecentTrades`. Затем `Reload` вызывает их ещё раз (строки 292 и 294). В итоге при каждом обновлении, размещении или отмене заявки стакан и последние сделки запрашиваются дважды. На корректность это не влияет (результат тот же), но запросов больше, чем нужно. Аналогично `LoadAssets` делает по одному-два запроса на каждый актив ради `GetTradableQuantity` (N+1). Для учебного проекта с десятком активов это приемлемо; оптимизировать можно, например, не вызывать `LoadOrderBook`/`LoadRecentTrades` повторно, если сеттер уже сделал это.
2. **`Reload` сбрасывает введённую лимитную цену.** Из-за пересоздания элементов `Assets` и повторного присваивания `SelectedAsset` сеттер (строки 90–93) заново подставляет в `PriceText` текущую цену. Это происходит после кнопки «Обновить», после успешной заявки и даже после ошибки размещения. Количество при ошибке сохраняется (его сбрасывает только успех, строка 257), направление и тип тоже. Если пользователь ввёл цену, ошибся с количеством, получил сообщение и хотел исправить только количество — цену придётся ввести заново. Это не баг расчёта, но неочевидное поведение интерфейса.
3. **`Spread` может не обновиться, если `SelectedAsset` стал `null`.** В начале `LoadOrderBook` очищаются списки и обнуляются `BestBid`/`BestAsk`, а при `SelectedAsset is null` метод выходит по `return` (строки 336–339), не дойдя до `OnPropertyChanged(nameof(Spread))` (строка 361). Если до этого спред был ненулевым, надпись «Спред» может остаться старой до следующего обновления. В обычном сценарии выбора актива уведомление приходит; ситуация с `null` возможна, только если список инструментов опустел (или привязка временно сбросила выбор).
4. **Оценка — только ориентир.** Для рыночной заявки берётся лишь лучшая цена верхнего уровня; реальное исполнение может пройти по нескольким уровням, частично или не пройти вовсе. Лимитная заявка оценивается по своей цене, а исполняется по цене встречной заявки (для покупателя это не хуже его лимита, но может быть лучше — тогда фактическая сумма и комиссия отличатся от оценки). Комиссия при частичном исполнении считается по каждому исполнению с округлением, поэтому её сумма может отличаться на копейки от комиссии, посчитанной от полного оценочного объёма. Рыночная покупка к тому же может быть ограничена доступными деньгами: сервис подбирает максимально возможное количество (двоичным поиском), так что «Итого» может оказаться больше того, что реально спишется, а заявка — исполниться частично. ViewModel деньги и бумаги перед отправкой не проверяет — это делает сервис.
5. **Сеттеры `SelectedSide` и `SelectedOrderType` не защищены от `null`.** Свойства объявлены не-nullable, но `ComboBox` теоретически может записать `null` (например, при смене `ItemsSource` или в нестандартной привязке). Тогда `IsLimitOrder` и `EstimatedTotal` обратятся к `.Value` и получат `NullReferenceException`. В обычной работе списки `Sides` и `OrderTypes` постоянны и создаются в конструкторе, поэтому `ComboBox` всегда выбирает один из элементов. В отличие от них `SelectedAsset` и `SelectedOrder` объявлены nullable и обрабатываются безопасно.
6. **Список «Мои заявки» ограничен 50 последними.** Если у пользователя много заявок, старая активная лимитная заявка может выпасть из списка (сортировка по дате создания) — тогда её нельзя выбрать и отменить из интерфейса, хотя в стакане она остаётся, а деньги/бумаги под ней зарезервированы. Для учебного сценария с десятками заявок это маловероятно, но ограничение стоит знать.
7. **После ошибки `PlaceOrder` и `CancelOrder` список и поля перезагружаются, но сообщение об ошибке показывается модальным окном.** Пока открыт `MessageBox`, интерфейс заблокирован; `Reload` выполняется сразу после того, как пользователь закроет окно. `StatusMessage` при ошибке специально очищается (строки 250 и 271), чтобы старая зелёная надпись об успехе не висела рядом с ошибкой. При успехе, наоборот, показывается `result.Message`.
8. **`ChangeTracker.Clear()` в `Reload` — не «просто привычка».** `LoadAssets` и `LoadAccount` через `GetTradableQuantity`/`GetAvailableCash` загружают активные заявки с отслеживанием. Без очистки трекер ViewModel копил бы отслеживаемые сущности от каждой перезагрузки. Прямые запросы этого класса (`AsNoTracking`) при этом трекер не пополняют — поэтому очистка безопасна и ничего не ломает.

### Что спросят на защите

**1. Чем стакан (`LoadOrderBook`) отличается от таблицы «Мои заявки» (`LoadOrders`)?**
Стакан — общий: в него попадают активные лимитные заявки **всех** пользователей по выбранному активу (чьи владельцы не заблокированы), они агрегируются в уровни и показываются по 8 лучших с каждой стороны; поля владельца в стакане нет. «Мои заявки» — только заявки текущего пользователя (`UserId == текущий`), любые статусы, последние 50, с подгруженным `Asset` для тикера; они нужны для истории и отмены. Собственные заявки видны и в стакане, но сервис не позволяет им исполниться против заявки того же пользователя.

**2. Как из отдельных заявок получаются уровни стакана?**
Заявки фильтруются (актив, тип `Limit`, остаток > 0, статус `Open`/`PartiallyFilled`, владелец не заблокирован) и проецируются в `OrderBookEntry` (сторона, цена, остаток). Затем `GetLevels`: для нужной стороны `Where(Side)`, `GroupBy(Price)`, каждая группа превращается в `OrderBookLevel` — цена, сумма остатков, число заявок; сортировка: покупки по убыванию цены, продажи по возрастанию. `Take(8)` оставляет восемь лучших уровней. `BestBid` и `BestAsk` — цены первых элементов отсортированных списков; `Spread = BestAsk - BestBid`, если есть обе стороны.

**3. Почему в «Последних сделках» фильтры `TradeGroupId != null` и `Type == Sell`?**
Каждая биржевая сделка создаёт две строки `Transactions` с общим `TradeGroupId`: `Buy` у покупателя и `Sell` у продавца. Чтобы не дублировать сделку, берут только одну строку пары — `Sell` (цена и количество у обеих одинаковы). `TradeGroupId != null` отсекает ручные операции с вкладки «Операции» — они не являются биржевыми сделками. Сортировка по дате и `Id` по убыванию, `Take(12)` — последние 12 сделок; фильтра по пользователю нет, таблица общая.

**4. Откуда берутся `EstimatedValue`, `EstimatedCommission`, `EstimatedTotal` и почему они приблизительные?**
Цена: для лимитной — разобранный `PriceText`, для рыночной — `BestAsk` при покупке и `BestBid` при продаже (`GetEstimatedPrice`). Объём = цена × количество, если оба разобраны, иначе 0. Комиссия = 0,05% от объёма с округлением до копеек (`ExchangeRules.CalculateCommission`). Итог: при покупке объём + комиссия, при продаже объём − комиссия. Приблизительность: рыночная заявка может пройти по нескольким уровням стакана или исполниться частично; лимитная исполняется по цене встречной заявки, а не по своей; комиссия при частичном исполнении считается по каждому исполнению. При любом изменении входных данных вызывается `NotifyEstimateChanged`, который уведомляет WPF о трёх вычисляемых свойствах.

**5. Как считаются `CashBalance`, `AvailableCash` и `ReservedCash`?**
`CashBalance` читается из `Users.CashBalance` — это реальные деньги счёта. `AvailableCash` = `GetAvailableCash`: баланс минус резервы по активным лимитным заявкам на покупку (остаток × лимитная цена + недоплаченная комиссия). `ReservedCash = CashBalance - AvailableCash` — вычисляемое свойство. Покупка лимитной заявкой не списывает деньги сразу, а резервирует; исполнение, отмена или частичное исполнение меняют резерв. Продажа резервирует не деньги, а бумаги: доступное количество считается как куплено − продано − зарезервировано под активные продажи. Рыночные заявки в стакане не остаются и резервов не создают. Оба сеттера (`CashBalance`, `AvailableCash`) уведомляют о `ReservedCash` вручную, потому что у него нет своего поля.

**6. Что делает `PlaceOrder` по шагам и зачем после каждого исхода вызывается `Reload`?**
Сначала проверки: выбран актив, количество — положительное число не более чем с 6 знаками, для лимитной заявки — положительная цена. Затем вызов `_tradingService.PlaceOrder`: сервис в транзакции проверяет пользователя, средства, доступные бумаги, создаёт заявку, подбирает встречные по цене и времени, исполняет и сохраняет. При ошибке ViewModel очищает статус, показывает сообщение сервиса, вызывает `Reload` и выходит; при успехе показывает сообщение, сбрасывает количество в «1» и вызывает `Reload`. `Reload` начинается с `ChangeTracker.Clear()`, затем перечитывает инструменты, счёт, стакан, заявки и сделки и пересчитывает оценки. Это нужно, потому что сервис работает со своим экземпляром контекста и меняет БД: после сделки изменились баланс, доступные количества, стакан и статусы заявок; после ошибки состояние тоже могло измениться (например, стакан — пока пользователь заполнял форму). На время перезагрузки цена в форме обновится на текущую — это особенность, описанная в «Тонких местах».

## Вопросы на защиту по обоим файлам

Здесь собраны вопросы, которые связывают оба класса: их удобно задавать, когда преподаватель хочет проверить, что вы понимаете не отдельные строки, а устройство экранов целиком.

**1. Почему в этих классах нет бизнес-логики расчётов и торговли?**
Потому что это ViewModel-и по MVVM: они хранят состояние экрана (коллекции, выбранные элементы, текст полей) и команды, а не считают деньги и не исполняют сделки. Расчёты портфеля вынесены в `PortfolioCalculator` и `PortfolioPosition`, биржевой движок — в `TradingService`, доступ к данным — в `InvestmentDbContext`. Благодаря этому расчёты и сервис можно тестировать без WPF (что и сделано в `InvestmentPortfolio.Tests`), а XAML-представление не знает о БД. ViewModel лишь вызывает нужный сервис, проверяет пользовательский ввод и обновляет свои свойства.

**2. Что произойдёт, если убрать `AsNoTracking()` из запросов на чтение?**
EF Core начнёт отслеживать все загруженные сущности: запоминать их исходные значения, сравнивать при `SaveChanges`, тратить память и время. Для экранов, которые только показывают данные, это лишняя работа. Хуже того, если потом вызвать `SaveChanges` в том же контексте, случайно изменённые отслеживаемые объекты могут попасть в БД. `AsNoTracking()` явно говорит: «эти данные только для чтения». Поэтому в `LoadData` и почти во всех загрузках `TradingViewModel` стоит `AsNoTracking`, а в `SaveTargets` цели, наоборот, читаются **с** отслеживанием — их нужно менять и сохранять.

**3. Почему коллекции — `ObservableCollection<T>`, а не `List<T>`?**
`List<T>` не уведомляет интерфейс об изменениях: после `Clear()`/`Add()` таблица не узнала бы, что данные поменялись. `ObservableCollection<T>` реализует `INotifyCollectionChanged` и сама сообщает WPF о добавлении/удалении элементов, поэтому `DataGrid` и `ComboBox` обновляются автоматически. Свойства коллекций при этом доступны только для чтения и не переприсваиваются — меняется содержимое одной и той же коллекции.

**4. Как работают команды и почему кнопка «Отменить выбранную» становится серой?**
`RelayCommand` хранит делегат действия и, если передан, предикат `CanExecute`. WPF при привязке `Command` спрашивает `CanExecute` и отключает кнопку, если предикат вернул `false`. У `CancelOrderCommand` предикат — `() => SelectedOrder?.IsActive == true`: нет выбранной заявки или она уже исполнена/отменена — кнопка неактивна. `RelayCommand` подписывает `CanExecuteChanged` на `CommandManager.RequerySuggested`, поэтому WPF перепроверяет предикат при обычных событиях интерфейса (клик, изменение выбора, фокус). Команда `PlaceOrder` идёт без предиката — кнопка всегда активна, а ошибки ввода показываются диалогом.

**5. Почему для вычисляемых свойств приходится вручную вызывать `OnPropertyChanged`?**
`SetProperty` умеет уведомлять только о свойстве с собственным полем, которое он меняет. Вычисляемые свойства (`HasUnsavedTargetChanges`, `ReservedCash`, `Spread`, `EstimatedValue`, `EstimatedCommission`, `EstimatedTotal`, `IsLimitOrder`) поля не имеют и пересчитываются при каждом чтении. WPF не знает, от каких других свойств они зависят, поэтому ViewModel обязана сама сообщить об изменении: `UpdateTargets` → `OnPropertyChanged(nameof(HasUnsavedTargetChanges))`, сеттеры `CashBalance`/`AvailableCash` → `OnPropertyChanged(nameof(ReservedCash))`, `LoadOrderBook` → `OnPropertyChanged(nameof(Spread))`, `NotifyEstimateChanged` → три оценки, сеттер типа → `IsLimitOrder`. Забыть такое уведомление — типичная ошибка, при которой число в модели правильное, а на экране старое.

**6. Чем ручная операция с вкладки «Операции» отличается от биржевой сделки для этих экранов?**
Обе хранятся в таблице `Transactions` как `InvestmentTransaction`, и для `DashboardViewModel` это просто операции пользователя: они одинаково участвуют в позициях, `TotalInvested`, `TotalProfit`, доходности и на графике «Вложено». Но биржевая сделка, кроме того, создаёт две записи с общим `TradeGroupId` (покупка покупателю и продажа продавцу), связана с `ExchangeOrder` и меняет `Users.CashBalance`. Поэтому в «Последних сделках» (`LoadRecentTrades`) стоят фильтры `TradeGroupId != null` и `Type == Sell`: ручные операции туда не попадают, а из пары строк показывается одна. Свободные деньги на бирже меняются только от сделок; ручные операции меняют остатки бумаг, но не брокерский счёт (это описано в README).

**7. Что будет, если удалить все операции по активу, для которого был сохранён целевой вес?**
`PortfolioCalculator` пропустит актив, у которого нет покупок пользователя, поэтому позиция исчезнет из `Positions`. А строка `PortfolioTargets` останется — она не связана с операциями и не удаляется вместе с ними. `_savedTargets` при загрузке по-прежнему будет содержать этот вес, а `currentTargets` — нет; `HasUnsavedTargetChanges` вернёт `true`. «Обновить» спросит подтверждение, «Сохранить доли» удалит осиротевшую цель (в цикле по существующим целям она не найдена в `positionsByAsset` → `Remove`). Это не ошибка расчёта, но такое поведение полезно знать.

**8. Что произойдёт, если два пользователя одновременно отправят встречные заявки?**
Обработку ведёт `TradingService`: каждая операция размещения выполняется в транзакции с уровнем изоляции `Serializable`, перед исполнением заново читает стакан и проверяет доступные средства и бумаги. В SQLite одновременно писать может только одна транзакция, поэтому вторая заявка выполняется после первой и при повторном чтении видит уже зафиксированное состояние: либо находит встречную заявку и исполняется (полностью или частично), либо не находит ликвидности и получает ошибку/отмену остатка. Если запись не удалась (`DbUpdateException`), сервис откатывает транзакцию и возвращает `ServiceResult` с ошибкой; ViewModel показывает сообщение и вызывает `Reload()`, чтобы подтянуть актуальный стакан и баланс. Собственных блокировок в ViewModel нет — согласованность обеспечивают транзакция и повторные проверки сервиса; узкое место — один писатель в SQLite (при таймауте блокировки возможна ошибка БД, не входящая в штатный сценарий).

**9. Как бы вы добавили подтверждение перед размещением заявки?**
В начало `PlaceOrder` после проверки входных данных (или до неё) добавить вызов `_dialogService.Confirm("Разместить заявку?", "Подтверждение")`; если пользователь ответил «Нет» — `return`. `IDialogService` уже внедрён, а в тестах его можно подменить заглушкой, как это сделано для `DashboardViewModelTests`. Для сохранения целей такой механизм уже применён в `RefreshData` — там `Confirm` используется перед сбросом несохранённых весов.

**10. Как бы вы добавили новый показатель на экран обзора?**
Если показатель считается по позициям или операциям — вычислить его в `LoadData` (или в `PortfolioCalculator`, если это чистая функция расчёта), завести приватное поле и публичное свойство с `SetProperty` (либо вычисляемое свойство и уведомление вручную), добавить `TextBlock` с привязкой в `DashboardView.xaml`. Если показатель зависит от ввода в форме заявки — сделать его вычисляемым и добавить `OnPropertyChanged` в `NotifyEstimateChanged`. Если данных для расчёта не хватает — предусмотреть значение по умолчанию (0 или `null`), как сделано для `Spread` и оценок.

**11. Почему при каждом действии данные перечитываются целиком, а не обновляются точечно?**
Так проще гарантировать согласованность: после сделки меняются баланс, доступные количества, стакан, заявки, сделки и оценки, а после сохранения целей — позиции, сумма и признак изменений. Полная перезагрузка одним методом (`Reload`/`LoadData`) исключает ситуацию, когда часть экрана обновилась, а часть осталась старой. Для локальной SQLite и небольших объёмов это быстро. Недостатки тоже видны: лишние запросы (двойная загрузка стакана и сделок в `Reload`, N+1 в `LoadAssets`), сброс введённой цены при перезагрузке, потеря несохранённых целей при «Обновить» (поэтому и спрашивается подтверждение).

**12. Что будет, если ввести в поле количества «abc», «-5» или «1,2345678»?**
Оценки (`EstimatedValue`, `EstimatedCommission`, `EstimatedTotal`) станут нулевыми: `TryParsePositive` вернёт `false`, и выражение в `EstimatedValue` выберет ветку «0». При нажатии «Разместить заявку» `PlaceOrder` покажет сообщение о том, что количество должно быть положительным числом не более чем с 6 знаками после запятой и в допустимом диапазоне, и не будет вызывать сервис. Если такую строку как-то передать в сервис в обход ViewModel, `TradingService.PlaceOrder` отклонит её сам — правила продублированы. Аналогично для цены лимитной заявки; для рыночной заявки текст цены не проверяется и не используется.

## Мини-шпаргалка: что нельзя перепутать

| Что сравнивают | Карточка / один экран | Другой экран / график |
|---|---|---|
| «Вложено» в обзоре | `TotalInvested` = сумма **всех покупок** с комиссиями, продажи не вычитаются | последняя точка графика «Вложено» = накопленный денежный поток: покупки «+», продажи «−»; при продажах не равна карточке и может быть отрицательной |
| Прибыль в обзоре | `TotalProfit` = `Σ (MarketValue + SaleAmount − PurchaseAmount)`, включает реализованный и нереализованный результат | `CurrentValue − TotalInvested` при наличии продаж не равно `TotalProfit` (выручка от продаж не входит в `CurrentValue`) |
| Позиции в таблице и на диаграмме | таблица `Positions`: все активы, по которым были покупки, включая полностью проданные (`Quantity = 0`) | `AllocationSeries`: только позиции с `MarketValue > 0` |
| Заявки | стакан `Bids`/`Asks`: активные **лимитные** заявки всех пользователей, агрегированные уровни, топ-8 с каждой стороны | `Orders`: **свои** заявки, любые статусы, последние 50, с `Asset` для тикера |
| Сделки | `RecentTrades`: только `Type == Sell` и `TradeGroupId != null`, последние 12 по активу, все пользователи | ручные операции и строки `Buy` в эту таблицу не попадают |
| Деньги | `CashBalance` — фактический баланс из `Users` | `AvailableCash` = баланс − резерв по активным лимитным покупкам; `ReservedCash` = `CashBalance − AvailableCash` |
| Цена для оценки | лимитная заявка — введённая `PriceText` | рыночная заявка — `BestAsk` при покупке, `BestBid` при продаже; при пустой стороне стакана оценка 0 |
| Итог по заявке | покупка: `EstimatedValue + EstimatedCommission` | продажа: `EstimatedValue − EstimatedCommission`; комиссия 0,05% с округлением до копеек |
| Цели | допустимы 0…100; сумма 100 (±0,001) **или** все нули | при ошибке `DbUpdateException` — `ChangeTracker.Clear()` + `LoadData(preserveTargetEdits: true)`, правки остаются в форме |
| Ребалансировка | `DeviationPercent = AllocationPercent − TargetAllocationPercent` | `RebalanceAmount = PortfolioValue × Target / 100 − MarketValue`: «+» — докупить, «−» — продать; пока целей нет, выводятся прочерки |

[← Оглавление](README.md)

