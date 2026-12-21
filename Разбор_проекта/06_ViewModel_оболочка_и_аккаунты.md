[← Оглавление](README.md)

# 06. ViewModel: оболочка приложения и работа с аккаунтами

Этот раздел объясняет «мозг» приложения: базовый класс ViewModel, главную ViewModel с навигацией, вход и регистрацию, профиль, управление пользователями и справочник активов.

## Минимум теории: MVVM, привязка, уведомления и команды

Прежде чем разбирать код, договоримся о словах, которые будут встречаться в каждом файле этого раздела.

### MVVM: три роли и сервисы

**MVVM (Model — View — ViewModel)** — способ организовать интерфейсное приложение так, чтобы внешний вид, состояние экрана и данные были разделены.

| Часть | За что отвечает | Где в проекте |
|---|---|---|
| **View (представление)** | То, что видит пользователь: окно, кнопки, поля, таблицы. Рисуется в XAML; в code-behind остаётся только то, что нельзя сделать привязкой (например, работа с `PasswordBox`). | `MainWindow.xaml`, папка `Views` |
| **ViewModel (модель представления)** | Состояние экрана (текст в полях, выбранная строка, сообщение), команды для действий пользователя. Не знает о конкретных кнопках и `TextBox`. | папка `ViewModels` — предмет этого раздела |
| **Model (модель)** | Данные предметной области: актив, пользователь, операция, заявка. | папка `Models` |
| **Сервисы** | Бизнес-логика: вход и пароли, управление пользователями, расчёты, биржа. ViewModel вызывает их и показывает результат. | папка `Services` |

Главная мысль: **View не лезет в базу данных, а ViewModel не лезет в кнопки**. ViewModel — посредник: она держит данные для привязки и по команде пользователя вызывает сервис или `DbContext`, а потом сообщает интерфейсу, что надо перерисоваться.

### DataContext и Binding: как View находит данные

**DataContext** — это объект, к свойствам которого привязывается разметка. В `App.xaml.cs` (строки 52–55) окну назначается:

```csharp
MainWindow = new MainWindow
{
    DataContext = _serviceProvider.GetRequiredService<MainViewModel>()
};
```

Поэтому в `MainWindow.xaml` запись `{Binding CurrentViewModel}` означает «возьми свойство `CurrentViewModel` у `MainViewModel`». А внутри `ContentControl`, которому передали объект `AssetsViewModel`, та же запись `{Binding Ticker}` уже ищет `Ticker` у `AssetsViewModel`: дочерние элементы наследуют `DataContext` родителя.

**Binding (привязка)** — описание, откуда взять значение для свойства элемента управления и куда записать его обратно. Примеры из проекта:

- `Text="{Binding Ticker, UpdateSourceTrigger=PropertyChanged}"` — текст `TextBox` берётся из `Ticker` и записывается обратно **на каждое нажатие клавиши**. Без `UpdateSourceTrigger=PropertyChanged` стандартный `TextBox.Text` обновлял бы источник только при потере фокуса.
- `ItemsSource="{Binding Assets}"` — список строк таблицы берётся из коллекции `Assets`.
- `SelectedItem="{Binding SelectedAsset}"` — выбранная строка записывается обратно в свойство `SelectedAsset`.
- `IsChecked="{Binding IsDashboardActive, Mode=OneWay}"` — подсветка вкладки читается **только из ViewModel**. `OneWay` здесь обязателен: у `IsDashboardActive` нет сеттера, записывать в него из интерфейса некуда.
- `Visibility="{Binding IsAuthenticated, Converter={StaticResource BooleanToVisibilityConverter}}"` — булево значение превращается в `Visible`/`Collapsed`.

Если свойство в ViewModel меняется по коду, а разметка должна это увидеть, ViewModel обязана сообщить об изменении — для этого и существует `INotifyPropertyChanged`.

### INotifyPropertyChanged: как ViewModel сообщает об изменениях

`INotifyPropertyChanged` — стандартный интерфейс .NET с одним членом:

```csharp
public event PropertyChangedEventHandler? PropertyChanged;
```

WPF при создании привязки проверяет, реализует ли `DataContext` этот интерфейс, и подписывается на событие. Когда ViewModel вызывает

```csharp
PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Ticker"));
```

WPF перечитывает у ViewModel указанное свойство и обновляет все элементы, которые к нему привязаны. Если событие не вызвать, значение в поле ViewModel изменится, но на экране останется старое — это самая частая ошибка в MVVM. Знак `?` означает «событие может быть `null`, если подписчиков нет»; тогда вызов просто пропускается.

### SetProperty, OnPropertyChanged и `[CallerMemberName]`

Писать каждый раз `if (_ticker != value) { _ticker = value; PropertyChanged?.Invoke(...); }` долго и легко ошибиться в имени свойства. Поэтому все ViewModel наследуют `ViewModelBase`, где есть два помощника:

```csharp
public string Ticker
{
    get => _ticker;
    set => SetProperty(ref _ticker, value);
}
```

`SetProperty<T>(ref T storage, T value, ...)` сравнивает старое значение с новым; если они равны, возвращает `false` и ничего не уведомляет; если различаются — записывает новое, вызывает `OnPropertyChanged` и возвращает `true`.

Атрибут **`[CallerMemberName]`** стоит у необязательного параметра `propertyName`. Если при вызове не передать имя явно, компилятор сам подставит имя члена, из которого вызван метод. В примере выше вызов находится внутри сеттера свойства `Ticker`, поэтому `propertyName` получит значение `"Ticker"`. Строку `"Ticker"` вручную писать не нужно, и переименование свойства ничего не сломает.

Если у свойства есть **зависимые вычисляемые свойства**, их имена передают явно: `OnPropertyChanged(nameof(SubmitButtonText))`. Сам `SetProperty` о зависимостях ничего не знает.

### Команды: ICommand и RelayCommand

Кнопка WPF умеет вызывать не метод, а **команду** — объект, реализующий `ICommand`:

```csharp
public interface ICommand
{
    event EventHandler? CanExecuteChanged;
    bool CanExecute(object? parameter);
    void Execute(object? parameter);
}
```

- `Execute` — что сделать при нажатии;
- `CanExecute` — можно ли сейчас нажимать; WPF сам делает кнопку недоступной, если метод вернул `false`;
- `CanExecuteChanged` — событие «перепроверь доступность».

Вместо того чтобы писать класс команды под каждую кнопку, в проекте есть один универсальный **`RelayCommand`** (`Commands\RelayCommand.cs`): он принимает делегаты `Action` (что выполнить) и необязательный `Func<bool>` (можно ли выполнить). В ViewModel это выглядит так:

```csharp
DeleteAssetCommand = new RelayCommand(DeleteAsset, () => SelectedAsset is not null);
```

Кнопка в XAML привязывается через `Command="{Binding DeleteAssetCommand}"`. `RelayCommand` переадресует `CanExecuteChanged` глобальному событию WPF `CommandManager.RequerySuggested`, которое срабатывает при смене фокуса, нажатиях клавиш и мыши. Благодаря этому кнопка сама перепроверяет условие, и вручную вызывать «обнови доступность» обычно не нужно. Если предикат не передан, команда считается доступной всегда.

### ObservableCollection: коллекция, которая сама сообщает об изменениях

`ObservableCollection<T>` — список, который при `Add`, `Remove`, `Clear` посылает уведомления `CollectionChanged`, а при изменении количества — ещё и `PropertyChanged` для `Count`. Поэтому:

```csharp
public ObservableCollection<User> Users { get; } = [];
```

привязывается к `DataGrid` через `ItemsSource`, а добавление `Users.Add(user)` сразу отрисовывает новую строку. Обычный `List<T>` об этом не сообщает, и таблица осталась бы пустой. Свойство при этом объявлено только для чтения (`{ get; }`): коллекцию не заменяют целиком, её очищают и наполняют заново. Поэтому привязка не теряется.

### События вместо прямых ссылок

В разделе встретятся три события:

- **`LoginSucceeded`** (в `LoginViewModel`) — «вход или регистрация прошли успешно». На него подписан `MainViewModel`, который переключает экран на «Обзор». Так `LoginViewModel` не знает о `MainViewModel` и не зависит от навигации.
- **`PasswordsClearRequested`** (в `LoginViewModel` и `ProfileViewModel`) и **`PasswordClearRequested`** (в `AdminViewModel`) — «очисти, пожалуйста, поля паролей на экране». Причина в том, что `PasswordBox.Password` не является свойством зависимости: к нему **нельзя** применить `Binding` (так задумано в WPF ради безопасности). Поэтому ViewModel не может сама очистить поле: она поднимает событие, а code-behind представления вызывает `PasswordBox.Clear()`. Обратное направление — из поля в ViewModel — тоже идёт через code-behind: обработчик `PasswordChanged` присваивает `viewModel.Password = PasswordBox.Password`. Подробнее это разбирается ниже.

### Жизненный цикл ViewModel: DI, фабрика и Dispose

В `App.xaml.cs` зарегистрированы:

- **Singleton** (один объект на всё приложение): `MainViewModel`, `UserSession`, `IViewModelFactory`, `IDialogService`;
- **Transient** (новый объект на каждый запрос): `InvestmentDbContext`, сервисы и все ViewModel экранов.

`ViewModelFactory.Create<T>()` — тонкая обёртка над контейнером: `serviceProvider.GetRequiredService<T>()`. Главная ViewModel получает фабрику и `UserSession` в конструкторе; навигация выглядит так: команда вкладки → `Navigate<T>()` → фабрика создаёт **новую** ViewModel нужного экрана → она становится `CurrentViewModel` → `ContentControl` по `DataTemplate` из `App.xaml` выбирает соответствующее представление. Перед заменой у старой ViewModel вызывается `Dispose()` — он освобождает её `DbContext` (соединение с базой). При каждом переходе на вкладку создаётся свежая ViewModel: данные перечитываются из базы, а несохранённые правки формы пропадают. Это сознательное решение для учебного CRUD-приложения.

### Карта раздела

| Файл | Строк | Роль |
|---|---|---|
| `InvestmentPortfolio/ViewModels/ViewModelBase.cs` | 33 | базовый класс: уведомления, `SetProperty`, `Dispose` |
| `InvestmentPortfolio/ViewModels/MainViewModel.cs` | 140 | оболочка: вкладки, вход/выход, текущий экран |
| `InvestmentPortfolio/ViewModels/LoginViewModel.cs` | 109 | вход и регистрация |
| `InvestmentPortfolio/ViewModels/ProfileViewModel.cs` | 74 | смена пароля текущего пользователя |
| `InvestmentPortfolio/ViewModels/AdminViewModel.cs` | 204 | управление пользователями (администратор) |
| `InvestmentPortfolio/ViewModels/AssetsViewModel.cs` | 244 | справочник активов: создание, изменение, удаление |

## `InvestmentPortfolio/ViewModels/ViewModelBase.cs`

**Строк: 33.**

### Назначение и роль

`ViewModelBase` — общий предок всех ViewModel проекта. Он реализует `INotifyPropertyChanged` (чтобы WPF узнавал об изменениях свойств) и `IDisposable` (чтобы экран мог освободить ресурсы при уходе с него), а также даёт наследникам готовые `OnPropertyChanged`, `SetProperty`, виртуальные `Title` и `Dispose`. Сам по себе он ничего не показывает: его смысл — убрать дублирование из остальных ViewModel. От него наследуются остальные пять классов этого раздела и ViewModel других экранов.

### Построчный разбор

```csharp
1  using System.ComponentModel;
2  using System.Runtime.CompilerServices;
3
4  namespace InvestmentPortfolio.ViewModels;
5
6  public abstract class ViewModelBase : INotifyPropertyChanged, IDisposable
7  {
8      public event PropertyChangedEventHandler? PropertyChanged;
9
10      public virtual string Title => string.Empty;
11
12      protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
13      {
14          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
15      }
16
17      protected bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)
18      {
19          if (EqualityComparer<T>.Default.Equals(storage, value))
20          {
21              return false;
22          }
23
24          storage = value;
25          OnPropertyChanged(propertyName);
26          return true;
27      }
28
29      public virtual void Dispose()
30      {
31          GC.SuppressFinalize(this);
32      }
33  }
```

**Строки 1–4. Подключения и пространство имён.**
- **1** — `using System.ComponentModel;` подключает пространство имён .NET, в котором объявлены `INotifyPropertyChanged` и `PropertyChangedEventHandler`. Без этой строки компилятор не поймёт, что такое `INotifyPropertyChanged`.
- **2** — `using System.Runtime.CompilerServices;` подключает атрибут `CallerMemberNameAttribute`; он нужен для `[CallerMemberName]` в методах ниже.
- **3** — пустая строка-разделитель.
- **4** — объявление файлового пространства имён `InvestmentPortfolio.ViewModels`. Точка с запятой вместо фигурных скобок означает, что весь файл целиком находится в этом пространстве имён; благодаря ему остальные классы проекта видят `ViewModelBase` без дополнительного `using`.

**Строки 5–8. Объявление класса и события.**
- **5** — пустая строка.
- **6** — `public abstract class ViewModelBase : INotifyPropertyChanged, IDisposable`. `public` — класс доступен из других сборок и пространств имён; `abstract` — экземпляр `ViewModelBase` создать нельзя, класс предназначен только для наследования; после двоеточия через запятую перечислены два реализуемых интерфейса: `INotifyPropertyChanged` (уведомления для привязок) и `IDisposable` (освобождение ресурсов). Абстрактность здесь логична: «просто ViewModel» не бывает, бывает конкретный экран.
- **7** — `{` открывает тело класса.
- **8** — `public event PropertyChangedEventHandler? PropertyChanged;` — событие, на которое WPF подписывается при создании привязки. `event` запрещает внешнему коду вызывать событие напрямую: снаружи можно только подписаться (`+=`) или отписаться (`-=`). Знак `?` у типа делегата говорит, что подписчиков может не быть и событие тогда равно `null`.

**Строки 9–10. Заголовок экрана.**
- **9** — пустая строка.
- **10** — `public virtual string Title => string.Empty;` — виртуальное свойство только для чтения; `=>` — сокращённая запись метода, возвращающего `string.Empty` (пустую строку). `MainWindow.xaml` выводит `CurrentViewModel.Title` заголовком над содержимым, поэтому каждая конкретная ViewModel переопределяет `Title` (`"Активы"`, `"Профиль"` и т. д.). `virtual` как раз и разрешает переопределение; если его убрать, наследники не смогут задать свой заголовок.

**Строки 12–15. Метод уведомления.**
- **11** — пустая строка.
- **12** — `protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)`. `protected` — доступен только самому классу и наследникам; `void` — ничего не возвращает. Параметр `propertyName` необязателен (значение по умолчанию `null`), а `[CallerMemberName]` просит компилятор при вызове без аргумента подставить имя члена, из которого метод вызван. Тип `string?` допускает `null`; WPF корректно обрабатывает и такое уведомление — перечитывает привязки.
- **13** — `{` открывает тело метода.
- **14** — `PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));`. Если подписчики есть, вызываем их синхронно: `this` — отправитель, `PropertyChangedEventArgs` несёт имя изменившегося свойства. WPF получает имя, находит привязки к этому свойству и перечитывает значение. Если подписчиков нет, `?.` просто пропускает вызов — ошибки не будет.
- **15** — `}` закрывает метод.

**Строки 16–27. `SetProperty` — сердце уведомлений.**
- **16** — пустая строка.
- **17** — `protected bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)`. Метод универсальный (`<T>` — тип свойства), поэтому подходит и для `string`, и для `bool`, и для ссылок на сущности. `ref T storage` — ссылка на **поле** ViewModel, а не на его копию: только через `ref` метод может записать новое значение в поле вызывающего свойства. `value` — новое значение. Имя свойства снова подставляет компилятор. Возвращаемое `bool` говорит, изменилось ли значение: `true` — изменилось и уведомление отправлено, `false` — значения совпали.
- **18** — `{` открывает тело метода.
- **19** — `if (EqualityComparer<T>.Default.Equals(storage, value))` — сравнение старого и нового значений. Нельзя написать `storage == value`: тип `T` заранее неизвестен и может не поддерживать оператор `==`. `EqualityComparer<T>.Default` умеет сравнивать любые типы: для `string` — по содержимому, для чисел и `bool` — по значению, для ссылок — через `Equals`. Для строк это сравнение с учётом регистра: `"RUB"` и `"rub"` считаются разными значениями.
- **20** — `{` открывает ветку «значения равны».
- **21** — `return false;` — ничего не присваиваем и не уведомляем: интерфейсу нечего обновлять. Это экономит перерисовку и, что важнее, не даёт лишним уведомлениям запустить цепочки обработчиков.
- **22** — `}` закрывает ветку.
- **23** — пустая строка.
- **24** — `storage = value;` — записываем новое значение в поле через `ref`.
- **25** — `OnPropertyChanged(propertyName);` — уведомляем WPF. Имя сюда передано явно (аргумент), поэтому `CallerMemberName` в этом вызове не участвует: имя уже было подставлено компилятором при вызове `SetProperty` из сеттера свойства.
- **26** — `return true;` — сообщаем вызывающему сеттеру, что значение действительно изменилось; в `LoginViewModel`, `AdminViewModel` и `AssetsViewModel` на этом результате строятся дополнительные действия и уведомления.
- **27** — `}` закрывает метод.

**Строки 28–33. `Dispose` и закрытие класса.**
- **28** — пустая строка.
- **29** — `public virtual void Dispose()` — реализация метода интерфейса `IDisposable`. `virtual` позволяет наследникам переопределить его и освободить свои ресурсы (например, `DbContext`), вызвав затем `base.Dispose()`. Базовому классу освобождать нечего, поэтому его версия почти пустая.
- **30** — `{` открывает тело метода.
- **31** — `GC.SuppressFinalize(this);` — просьба к сборщику мусора не вызывать финализатор объекта. В `ViewModelBase` финализатор не объявлен, так что строка формальная (стандартный шаблон `Dispose`). Вреда от неё нет.
- **32** — `}` закрывает метод.
- **33** — `}` закрывает класс.

### Тонкие места

- `SetProperty` уведомляет только о том свойстве, имя которого ему передали. Если от одного поля зависят другие (например, `IsRegistrationMode` → `SubmitButtonText`), наследник обязан сам вызвать `OnPropertyChanged(nameof(...))`. Автоматического отслеживания зависимостей здесь нет.
- `GC.SuppressFinalize(this)` в классе без финализатора безвреден, но пользы не приносит; это дань стандартному шаблону.
- Уведомления синхронные и должны вызываться в потоке UI. В проекте все команды и обработчики работают в UI-потоке, поэтому `Dispatcher` не используется. Если сделать операции асинхронными, обновлять свойства из фонового потока будет нельзя без маршалинга в UI-поток.
- Сущности (`Asset`, `User`) не реализуют `INotifyPropertyChanged`: изменение их свойств само по себе интерфейс не обновит. Поэтому списки перечитываются из базы, а коллекции `ObservableCollection` уведомляют только о добавлении/удалении строк.
- Если наследник забыл переопределить `Title`, заголовок экрана будет пустым: так задумано, но легко упустить.

### Что спросят на защите

1. **Зачем нужен `ViewModelBase`?** — Чтобы все ViewModel одинаково реализовывали `INotifyPropertyChanged` и `IDisposable` и не дублировали `SetProperty`/`OnPropertyChanged`; это также единая точка для общих членов вроде `Title`.
2. **Что будет, если в сеттере свойства не вызвать `OnPropertyChanged`?** — Значение в ViewModel изменится, но WPF не узнает об этом и на экране останется старое значение; привязка «застынет».
3. **Как работает `SetProperty` и зачем ему `[CallerMemberName]`?** — Сравнивает старое и новое значения, при различии записывает новое и вызывает `OnPropertyChanged`; атрибут позволяет не писать имя свойства строкой — компилятор подставит его из имени члена, где вызван `SetProperty`. `bool` сообщает, было ли изменение.
4. **Почему `EqualityComparer<T>.Default.Equals`, а не `==`?** — `T` — произвольный тип, к нему нельзя применить `==`; универсальный компаратор корректно сравнивает строки, числа, `bool` и ссылки.
5. **Зачем классу интерфейс `IDisposable`?** — Наследники освобождают `DbContext` при уходе с экрана; `MainViewModel` вызывает `Dispose` у старой ViewModel при навигации. `GC.SuppressFinalize` — формальность, финализатора здесь нет.
6. **Почему `Title` и `Dispose` объявлены `virtual`?** — Чтобы наследники могли переопределить заголовок и освобождение ресурсов; без `virtual` переопределение невозможно.

## `InvestmentPortfolio/ViewModels/MainViewModel.cs`

**Строк: 140.**

### Назначение и роль

`MainViewModel` — диспетчер главного окна. Она знает, какая ViewModel показана сейчас (`CurrentViewModel`), создаёт экраны через фабрику и освобождает старые, хранит команды вкладок и выхода, а также решает, показать форму входа или рабочую область. Через singleton-сессию `UserSession` она понимает, кто вошёл в систему и является ли он администратором. В `App.xaml.cs` именно она назначается `DataContext` окна `MainWindow`, поэтому все привязки `MainWindow.xaml` обращаются к её свойствам. Бизнес-логики конкретных экранов здесь нет — только навигация и состояние оболочки.

### Построчный разбор

```csharp
1  using System.Windows.Input;
2  using InvestmentPortfolio.Commands;
3  using InvestmentPortfolio.Services;
4
5  namespace InvestmentPortfolio.ViewModels;
6
7  public class MainViewModel : ViewModelBase
8  {
9      private readonly IViewModelFactory _viewModelFactory;
10      private readonly UserSession _session;
11      private ViewModelBase? _currentViewModel;
12      private LoginViewModel? _loginViewModel;
13      private bool _isAuthenticated;
14
```

**Строки 1–14. Подключения, класс и поля.**
- **1** — `using System.Windows.Input;` нужен для типа `ICommand` — интерфейса команд, которые будут привязаны к кнопкам и вкладкам.
- **2** — `using InvestmentPortfolio.Commands;` подключает `RelayCommand` — готовую реализацию `ICommand`.
- **3** — `using InvestmentPortfolio.Services;` подключает `IViewModelFactory` (фабрика ViewModel) и `UserSession` (сессия пользователя).
- **4** — пустая строка-разделитель.
- **5** — файловое пространство имён `InvestmentPortfolio.ViewModels`.
- **6** — пустая строка.
- **7** — `public class MainViewModel : ViewModelBase` — класс наследует базовый, чтобы получить `SetProperty`, `OnPropertyChanged` и `Dispose`; `sealed` не стоит, но наследников у него нет.
- **8** — `{` открывает тело класса.
- **9** — `private readonly IViewModelFactory _viewModelFactory;` — ссылка на фабрику, через которую создаются экраны. `readonly` — поле задаётся только в конструкторе; `private` — не часть интерфейса. Зависимость от интерфейса, а не от конкретного класса, позволяет подменить фабрику (например, в тестах).
- **10** — `private readonly UserSession _session;` — общая сессия: из неё берутся текущий пользователь, признак входа и признак администратора. Тот же объект получают сервисы аутентификации и управления пользователями, поэтому вход в одном месте виден во всех.
- **11** — `private ViewModelBase? _currentViewModel;` — «полка» для ViewModel текущего экрана; `null`, пока показана форма входа. Тип `ViewModelBase?` — базовый для всех экранов, поэтому здесь может лежать любая из них.
- **12** — `private LoginViewModel? _loginViewModel;` — отдельная «полка» для ViewModel формы входа. Она не входит в `CurrentViewModel`, потому что форма входа показывается одновременно с пустой рабочей областью.
- **13** — `private bool _isAuthenticated;` — вошёл ли пользователь; по умолчанию `false` (значение по умолчанию для `bool`). Это свойство управляет видимостью большой части интерфейса.
- **14** — пустая строка перед конструктором.

```csharp
15      public MainViewModel(IViewModelFactory viewModelFactory, UserSession session)
16      {
17          _viewModelFactory = viewModelFactory;
18          _session = session;
19
20          ShowDashboardCommand = new RelayCommand(() => Navigate<DashboardViewModel>());
21          ShowAssetsCommand = new RelayCommand(() => Navigate<AssetsViewModel>());
22          ShowTransactionsCommand = new RelayCommand(() => Navigate<TransactionsViewModel>());
23          ShowTradingCommand = new RelayCommand(() => Navigate<TradingViewModel>());
24          ShowProfileCommand = new RelayCommand(() => Navigate<ProfileViewModel>());
25          ShowAdministrationCommand = new RelayCommand(() =>
26          {
27              if (IsAdministrator)
28              {
29                  Navigate<AdminViewModel>();
30              }
31          });
32          LogoutCommand = new RelayCommand(ShowLogin);
33
34          ShowLogin();
35      }
36
```

**Строки 15–36. Конструктор: команды и стартовый экран.**
- **15** — `public MainViewModel(IViewModelFactory viewModelFactory, UserSession session)` — конструктор принимает две зависимости; их передаст DI-контейнер (`App.xaml.cs`). Это называется внедрением зависимостей: класс не создаёт `new ViewModelFactory()` сам.
- **16** — `{` открывает тело конструктора.
- **17** — `_viewModelFactory = viewModelFactory;` — сохраняем фабрику в поле. В `readonly`-поле можно присваивать только из конструктора.
- **18** — `_session = session;` — сохраняем сессию.
- **19** — пустая строка.
- **20** — `ShowDashboardCommand = new RelayCommand(() => Navigate<DashboardViewModel>());` — команда вкладки «Обзор». Лямбда `() => ...` — это `Action`: при выполнении вызывается `Navigate<DashboardViewModel>()`, который создаст и покажет нужный экран. `RelayCommand` без второго аргумента может выполняться всегда; ограничения проверяются внутри `Navigate`.
- **21** — `ShowAssetsCommand = new RelayCommand(() => Navigate<AssetsViewModel>());` — то же для вкладки «Активы».
- **22** — `ShowTransactionsCommand = new RelayCommand(() => Navigate<TransactionsViewModel>());` — для вкладки «Операции».
- **23** — `ShowTradingCommand = new RelayCommand(() => Navigate<TradingViewModel>());` — для вкладки «Биржа».
- **24** — `ShowProfileCommand = new RelayCommand(() => Navigate<ProfileViewModel>());` — для вкладки «Профиль».
- **25** — `ShowAdministrationCommand = new RelayCommand(() =>` — начало команды вкладки «Пользователи»; лямбда занимает несколько строк, поэтому открыта скобка.
- **26** — `{` открывает тело лямбды.
- **27** — `if (IsAdministrator)` — проверка: команда что-то делает только для администратора. Это защита на уровне логики, даже если кнопку вкладки можно было бы как-то активировать в обход скрытия.
- **28** — `{` открывает ветку администратора.
- **29** — `Navigate<AdminViewModel>();` — открыть экран управления пользователями.
- **30** — `}` закрывает ветку `if`; ветки `else` нет — для обычного пользователя команда молча ничего не делает.
- **31** — `});` закрывает лямбду и вызов конструктора `RelayCommand`.
- **32** — `LogoutCommand = new RelayCommand(ShowLogin);` — команда «Выйти». Здесь вместо лямбды передана ссылка на метод `ShowLogin`; она тоже подходит под `Action` (метод без параметров и без результата).
- **33** — пустая строка.
- **34** — `ShowLogin();` — при запуске приложения сразу показываем форму входа. Конструктор не только создаёт команды, но и приводит объект в начальное состояние (в том числе подписывается на событие успешного входа).
- **35** — `}` закрывает конструктор.
- **36** — пустая строка перед свойствами.

```csharp
37      public ViewModelBase? CurrentViewModel
38      {
39          get => _currentViewModel;
40          private set => SetProperty(ref _currentViewModel, value);
41      }
42
43      public LoginViewModel? LoginViewModel
44      {
45          get => _loginViewModel;
46          private set => SetProperty(ref _loginViewModel, value);
47      }
48
49      public bool IsAuthenticated
50      {
51          get => _isAuthenticated;
52          private set => SetProperty(ref _isAuthenticated, value);
53      }
54
55      public bool IsDashboardActive => CurrentViewModel is DashboardViewModel;
56
57      public bool IsAssetsActive => CurrentViewModel is AssetsViewModel;
58
59      public bool IsTransactionsActive => CurrentViewModel is TransactionsViewModel;
60
61      public bool IsTradingActive => CurrentViewModel is TradingViewModel;
62
63      public bool IsProfileActive => CurrentViewModel is ProfileViewModel;
64
65      public bool IsAdministrationActive => CurrentViewModel is AdminViewModel;
66
67      public bool IsAdministrator => _session.CurrentUser?.IsAdministrator == true;
68
69      public string CurrentUserCaption => _session.CurrentUser is null
70          ? string.Empty
71          : IsAdministrator
72              ? $"{_session.CurrentUser.Username} · администратор"
73              : _session.CurrentUser.Username;
74
```

**Строки 37–54. Три свойства состояния.**
- **37** — `public ViewModelBase? CurrentViewModel` — свойство, доступное для привязки: именно его читает `ContentControl` в `MainWindow.xaml` (`Content="{Binding CurrentViewModel}"`), чтобы показать текущий экран. Тип допускает `null`.
- **38** — `{` открывает тело свойства.
- **39** — `get => _currentViewModel;` — чтение возвращает значение поля.
- **40** — `private set => SetProperty(ref _currentViewModel, value);` — запись закрыта от внешнего кода (`private`): менять текущий экран могут только методы самой `MainViewModel`. `SetProperty` записывает поле и поднимает `PropertyChanged` для `CurrentViewModel`, поэтому WPF меняет содержимое и заголовок. Если бы сеттер был публичным, любой желающий мог бы подменить экран в обход `Dispose` и фабрики.
- **41** — `}` закрывает свойство.
- **42** — пустая строка.
- **43** — `public LoginViewModel? LoginViewModel` — свойство для формы входа; привязывается к `Content="{Binding LoginViewModel}"` в `MainWindow.xaml`.
- **44** — `{` открывает тело свойства.
- **45** — `get => _loginViewModel;` — чтение поля.
- **46** — `private set => SetProperty(ref _loginViewModel, value);` — закрытая запись с уведомлением; `null` означает «формы входа нет» (пользователь уже вошёл).
- **47** — `}` закрывает свойство.
- **48** — пустая строка.
- **49** — `public bool IsAuthenticated` — признак «пользователь вошёл»; по нему `MainWindow.xaml` скрывает форму входа, показывает вкладки, шапку с именем и кнопку «Выйти».
- **50** — `{` открывает тело свойства.
- **51** — `get => _isAuthenticated;` — чтение поля.
- **52** — `private set => SetProperty(ref _isAuthenticated, value);` — запись только изнутри, с уведомлением. Свойство меняется в двух местах: `false` при выходе/старте и `true` после успешного входа.
- **53** — `}` закрывает свойство.
- **54** — пустая строка перед флагами вкладок.

**Строки 55–66. Флаги активной вкладки.**
- **55** — `public bool IsDashboardActive => CurrentViewModel is DashboardViewModel;` — вычисляемое свойство без поля: `true`, если текущая ViewModel имеет тип `DashboardViewModel` (проверка типа `is`). К нему привязано `IsChecked` вкладки «Обзор».
- **56** — пустая строка.
- **57** — `public bool IsAssetsActive => CurrentViewModel is AssetsViewModel;` — подсветка вкладки «Активы».
- **58** — пустая строка.
- **59** — `public bool IsTransactionsActive => CurrentViewModel is TransactionsViewModel;` — подсветка вкладки «Операции».
- **60** — пустая строка.
- **61** — `public bool IsTradingActive => CurrentViewModel is TradingViewModel;` — подсветка вкладки «Биржа».
- **62** — пустая строка.
- **63** — `public bool IsProfileActive => CurrentViewModel is ProfileViewModel;` — подсветка вкладки «Профиль».
- **64** — пустая строка.
- **65** — `public bool IsAdministrationActive => CurrentViewModel is AdminViewModel;` — подсветка вкладки «Пользователи»; сама вкладка дополнительно скрыта для не-администратора.
- **66** — пустая строка.
- **67** — `public bool IsAdministrator => _session.CurrentUser?.IsAdministrator == true;` — «текущий пользователь — администратор». `_session.CurrentUser?.IsAdministrator` даёт `bool?`: если пользователя нет — `null`; сравнение `== true` превращает `null` в `false`. Свойство вычисляется из сессии каждый раз, поэтому не может разойтись с реальным пользователем. Используется для видимости вкладки и как условие в команде.
- **68** — пустая строка.
- **69** — `public string CurrentUserCaption => _session.CurrentUser is null` — начало вычисляемой подписи в шапке: если пользователя нет, будет пустая строка; иначе — имя или имя с ролью. Текст показывается в `MainWindow.xaml` рядом с кнопкой «Выйти».
- **70** — `? string.Empty` — ветка «пользователь не вошёл»: пустая строка.
- **71** — `: IsAdministrator` — иначе проверяем, администратор ли это.
- **72** — `? $"{_session.CurrentUser.Username} · администратор"` — для администратора: имя и через среднюю точку (`·`) слово «администратор».
- **73** — `: _session.CurrentUser.Username;` — для обычного пользователя: только имя.
- **74** — пустая строка перед командами.

```csharp
75      public ICommand ShowDashboardCommand { get; }
76
77      public ICommand ShowAssetsCommand { get; }
78
79      public ICommand ShowTransactionsCommand { get; }
80
81      public ICommand ShowTradingCommand { get; }
82
83      public ICommand ShowProfileCommand { get; }
84
85      public ICommand ShowAdministrationCommand { get; }
86
87      public ICommand LogoutCommand { get; }
88
```

**Строки 75–88. Свойства-команды.**
- **75** — `public ICommand ShowDashboardCommand { get; }` — команда вкладки «Обзор»; только для чтения, потому что присваивается один раз в конструкторе. Тип `ICommand`, а не `RelayCommand`: разметке и вызывающему коду достаточно интерфейса, детали реализации скрыты.
- **76** — пустая строка.
- **77** — `ShowAssetsCommand` — команда вкладки «Активы».
- **78** — пустая строка.
- **79** — `ShowTransactionsCommand` — команда вкладки «Операции».
- **80** — пустая строка.
- **81** — `ShowTradingCommand` — команда вкладки «Биржа».
- **82** — пустая строка.
- **83** — `ShowProfileCommand` — команда вкладки «Профиль».
- **84** — пустая строка.
- **85** — `ShowAdministrationCommand` — команда вкладки «Пользователи»; в XAML она привязана к вкладке, которая видна только администратору.
- **86** — пустая строка.
- **87** — `LogoutCommand` — команда кнопки «Выйти».
- **88** — пустая строка перед навигацией.

В `MainWindow.xaml` эти свойства используются так: `Command="{Binding ShowAssetsCommand}"` у `RadioButton` и `Command="{Binding LogoutCommand}"` у кнопки. При нажатии WPF вызывает `Execute`, а `CanExecute` (у всех этих команд предиката нет) всегда возвращает `true`; настоящие ограничения — внутри методов.

```csharp
89      private void Navigate<T>() where T : ViewModelBase
90      {
91          if (!_session.IsAuthenticated)
92          {
93              return;
94          }
95
96          CurrentViewModel?.Dispose();
97          CurrentViewModel = _viewModelFactory.Create<T>();
98          NotifyNavigationChanged();
99      }
100
```

**Строки 89–100. `Navigate<T>` — переключение экрана.**
- **89** — `private void Navigate<T>() where T : ViewModelBase` — универсальный метод навигации. Параметр типа `T` задаётся при вызове (`Navigate<AssetsViewModel>()`), а ограничение `where T : ViewModelBase` позволяет вызывать у результата `Dispose` и передать тип в `IViewModelFactory.Create<T>` (у фабрики такое же ограничение).
- **90** — `{` открывает тело метода.
- **91** — `if (!_session.IsAuthenticated)` — проверка по сессии, а не по свойству `IsAuthenticated`: сессия — первоисточник состояния. Если пользователь не вошёл, навигация не выполняется.
- **92** — `{` открывает ветку «не авторизован».
- **93** — `return;` — выходим, ничего не меняя; поэтому команды вкладок безопасно нажимать даже после выхода.
- **94** — `}` закрывает ветку.
- **95** — пустая строка.
- **96** — `CurrentViewModel?.Dispose();` — освобождаем ресурсы предыдущего экрана (его `DbContext`), прежде чем заменить его. `?.` нужен на случай, когда текущего экрана ещё нет.
- **97** — `CurrentViewModel = _viewModelFactory.Create<T>();` — фабрика через DI создаёт новый экземпляр `T`; конструктор экрана загружает данные. Присваивание свойству поднимает `PropertyChanged`, и `ContentControl` по `DataTemplate` показывает соответствующее представление. Каждый переход создаёт новую ViewModel — это и есть причина, по которой данные на вкладке всегда свежие.
- **98** — `NotifyNavigationChanged();` — обновляем вычисляемые флаги вкладок; без этого подсветка осталась бы на прежней вкладке.
- **99** — `}` закрывает метод.
- **100** — пустая строка.

```csharp
101      private void ShowLogin()
102      {
103          CurrentViewModel?.Dispose();
104          CurrentViewModel = null;
105          LoginViewModel?.Dispose();
106          _session.SignOut();
107          IsAuthenticated = false;
108          var loginViewModel = _viewModelFactory.Create<LoginViewModel>();
109          loginViewModel.LoginSucceeded += OnLoginSucceeded;
110          LoginViewModel = loginViewModel;
111          NotifyNavigationChanged();
112      }
113
```

**Строки 101–113. `ShowLogin` — выход в форму входа.**
- **101** — `private void ShowLogin()` — метод используется и как команда «Выйти», и для начального экрана. Он приводит оболочку в состояние «никто не вошёл».
- **102** — `{` открывает тело метода.
- **103** — `CurrentViewModel?.Dispose();` — освобождаем текущий рабочий экран (например, `AssetsViewModel` с его `DbContext`).
- **104** — `CurrentViewModel = null;` — убираем рабочий экран; `PropertyChanged` заставит `ContentControl` очиститься.
- **105** — `LoginViewModel?.Dispose();` — если предыдущая форма входа ещё почему-то существует, освобождаем и её. Обычно здесь `null`, но повторный вызов метода не должен ломаться.
- **106** — `_session.SignOut();` — очищаем текущего пользователя в сессии: после этого сервисы считают, что никто не вошёл, а `IsAdministrator` при следующем чтении даст `false`.
- **107** — `IsAuthenticated = false;` — уведомление интерфейсу: скрыть вкладки и шапку, показать область входа.
- **108** — `var loginViewModel = _viewModelFactory.Create<LoginViewModel>();` — фабрика создаёт новую ViewModel входа (с её командами и сервисом аутентификации).
- **109** — `loginViewModel.LoginSucceeded += OnLoginSucceeded;` — подписываемся на событие успешного входа. Это единственная связь между экраном входа и оболочкой: `LoginViewModel` не хранит ссылку на `MainViewModel`.
- **110** — `LoginViewModel = loginViewModel;` — свойство уведомляет WPF, и в области входа появляется `LoginView` (по `DataTemplate`), а её `DataContext` становится созданная ViewModel. В этот момент code-behind `LoginView` подписывается на `PasswordsClearRequested`.
- **111** — `NotifyNavigationChanged();` — после переключения на вход все флаги `Is*Active` должны стать `false`; уведомления рассылаются вручную.
- **112** — `}` закрывает метод.
- **113** — пустая строка.

```csharp
114      private void NotifyNavigationChanged()
115      {
116          OnPropertyChanged(nameof(IsDashboardActive));
117          OnPropertyChanged(nameof(IsAssetsActive));
118          OnPropertyChanged(nameof(IsTransactionsActive));
119          OnPropertyChanged(nameof(IsTradingActive));
120          OnPropertyChanged(nameof(IsProfileActive));
121          OnPropertyChanged(nameof(IsAdministrationActive));
122      }
123
```

**Строки 114–123. `NotifyNavigationChanged` — ручное уведомление вычисляемых флагов.**
- **114** — `private void NotifyNavigationChanged()` — вспомогательный метод, который сообщает WPF, что надо перечитать все шесть флагов активных вкладок.
- **115** — `{` открывает тело метода.
- **116** — `OnPropertyChanged(nameof(IsDashboardActive));` — сообщаем об изменении флага «Обзор». `nameof` подставляет строку `"IsDashboardActive"` на этапе компиляции, поэтому переименование свойства не сломает уведомление.
- **117** — `OnPropertyChanged(nameof(IsAssetsActive));` — флаг вкладки «Активы».
- **118** — `OnPropertyChanged(nameof(IsTransactionsActive));` — флаг вкладки «Операции».
- **119** — `OnPropertyChanged(nameof(IsTradingActive));` — флаг вкладки «Биржа».
- **120** — `OnPropertyChanged(nameof(IsProfileActive));` — флаг вкладки «Профиль».
- **121** — `OnPropertyChanged(nameof(IsAdministrationActive));` — флаг вкладки «Пользователи».
- **122** — `}` закрывает метод.
- **123** — пустая строка.

Почему нельзя обойтись без этого метода? Свойства `Is*Active` вычисляются из `CurrentViewModel`, но WPF не анализирует код и не знает, что они зависят от `CurrentViewModel`. Изменение `CurrentViewModel` автоматически уведомляет только о нём самом, а флаги нужно перечислить вручную. Если убрать вызов `NotifyNavigationChanged`, вкладка переключится, но подсветка останется на старой.

```csharp
124      private void OnLoginSucceeded(object? sender, EventArgs e)
125      {
126          IsAuthenticated = true;
127          OnPropertyChanged(nameof(IsAdministrator));
128          OnPropertyChanged(nameof(CurrentUserCaption));
129          LoginViewModel?.Dispose();
130          LoginViewModel = null;
131          Navigate<DashboardViewModel>();
132      }
133
```

**Строки 124–133. `OnLoginSucceeded` — обработчик успешного входа.**
- **124** — `private void OnLoginSucceeded(object? sender, EventArgs e)` — обработчик события `LoginSucceeded`. Сигнатура обязательна для `EventHandler`: отправитель (`object?`, может быть `null`) и аргументы (`EventArgs`; здесь пустые, ведь данных нет). Метод вызывается из `LoginViewModel.Submit` после того, как сервис успешно вошёл или зарегистрировал пользователя.
- **125** — `{` открывает тело обработчика.
- **126** — `IsAuthenticated = true;` — пользователь вошёл. К этому моменту `AuthenticationService` уже вызвал `session.SignIn(user)`, поэтому сессия заполнена; `SetProperty` уведомляет WPF, и интерфейс переключается с формы входа на рабочую область.
- **127** — `OnPropertyChanged(nameof(IsAdministrator));` — `IsAdministrator` — вычисляемое свойство; уведомляем о нём, чтобы вкладка «Пользователи» появилась или скрылась по роли нового пользователя.
- **128** — `OnPropertyChanged(nameof(CurrentUserCaption));` — обновляем подпись в шапке (имя и роль).
- **129** — `LoginViewModel?.Dispose();` — освобождаем ViewModel формы входа: она больше не нужна. Для неё `Dispose` унаследованный, без собственных ресурсов, но вызывать его правильно.
- **130** — `LoginViewModel = null;` — убираем форму входа из привязки; она и так скрыта, но свойство приводится к согласованному состоянию.
- **131** — `Navigate<DashboardViewModel>();` — открываем «Обзор» сразу после входа. Проверка `_session.IsAuthenticated` внутри `Navigate` проходит, потому что сервис уже выполнил `SignIn`.
- **132** — `}` закрывает обработчик.
- **133** — пустая строка.

```csharp
134      public override void Dispose()
135      {
136          CurrentViewModel?.Dispose();
137          LoginViewModel?.Dispose();
138          base.Dispose();
139      }
140  }
```

**Строки 134–140. `Dispose` — освобождение ресурсов оболочки.**
- **134** — `public override void Dispose()` — переопределяем виртуальный метод базового класса. `App.OnExit` проверяет, реализует ли `MainWindow.DataContext` интерфейс `IDisposable`, и вызывает этот метод при закрытии приложения.
- **135** — `{` открывает тело метода.
- **136** — `CurrentViewModel?.Dispose();` — освобождаем текущий экран и его `DbContext`, если он есть.
- **137** — `LoginViewModel?.Dispose();` — освобождаем форму входа, если она сейчас показана.
- **138** — `base.Dispose();` — вызываем реализацию базового класса (`GC.SuppressFinalize`); по правилам `Dispose` базовую версию надо вызывать.
- **139** — `}` закрывает метод.
- **140** — `}` закрывает класс.

### Тонкие места

- `IsAdministrator` и `CurrentUserCaption` уведомляются только в `OnLoginSucceeded`. В `ShowLogin` после `_session.SignOut()` уведомлений для них нет, поэтому до следующего входа эти свойства могут формально хранить старые значения. На экране это не видно: шапка и вкладки скрыты по `IsAuthenticated`, а при следующем успешном входе уведомления снова рассылаются. Если добавить привязку к этим свойствам на форме входа, она может показать устаревшие данные.
- `Navigate<T>` проверяет только факт входа, но не роль. Ограничение «только администратор» стоит в команде `ShowAdministrationCommand` и в видимости вкладки. Этого достаточно для интерфейса, но не является «границей безопасности»: если вызвать `Navigate<AdminViewModel>()` из кода в обход команды, экран откроется. Настоящая защита — проверки `IsAdministrator()` в каждом методе `UserManagementService`, которые вернут ошибку обычному пользователю.
- Команды вкладок не имеют предиката `CanExecute` и формально всегда доступны; от навигации без входа защищает проверка в `Navigate`. Кнопка вкладки «Пользователи» скрыта для не-администратора, а команда дополнительно проверяет `IsAdministrator`.
- При каждом переходе создаётся новая ViewModel: несохранённые данные формы теряются, зато экран всегда читает свежие данные из БД. Это осознанный выбор для простого CRUD-приложения.
- `OnLoginSucceeded` вызывает `Dispose()` у `LoginViewModel`, которая в этот момент находится внутри своего `Submit` (событие синхронное). В `Submit` после `Invoke` уже нет кода, поэтому всё корректно; если дописать туда обращения к свойствам после события, можно получить работу с уже «освобождённым» объектом.
- При закрытии приложения `MainViewModel.Dispose()` освобождает контексты экранов, а затем `_serviceProvider.Dispose()` в `App.OnExit` может освободить отслеживаемые контейнером transient-объекты ещё раз. Для `DbContext` повторный `Dispose` безопасен, поэтому это не ошибка.
- Все операции синхронные и выполняются в UI-потоке; для локальной SQLite это приемлемо, но на больших объёмах интерфейс мог бы подтормаживать.

### Что спросят на защите

1. **Как происходит переход на вкладку?** — Нажатие на `RadioButton` вызывает команду (`ShowAssetsCommand` и т. п.) → `Navigate<T>()` → проверка входа → `Dispose` старой ViewModel → фабрика создаёт новую → присваивание `CurrentViewModel` → `NotifyNavigationChanged` → `ContentControl` по `DataTemplate` показывает нужное представление.
2. **Почему при смене `CurrentViewModel` не обновляются флаги вкладок автоматически?** — Это вычисляемые свойства; WPF не знает, что они зависят от `CurrentViewModel`. Поэтому после навигации вручную вызывается `OnPropertyChanged` для каждого из шести флагов.
3. **Зачем освобождать старую ViewModel?** — У экранов есть собственный `DbContext`; `Dispose` освобождает его ресурсы. Если не освобождать, при каждом переходе накапливались бы контексты и соединения.
4. **Как проверяется, что раздел «Пользователи» доступен только администратору?** — Вкладка скрыта привязкой `Visibility` к `IsAdministrator`; команда `ShowAdministrationCommand` дополнительно проверяет `IsAdministrator`; сервис `UserManagementService` проверяет роль при каждой операции. `IsAdministrator` берётся из `UserSession`.
5. **Зачем событие `LoginSucceeded` и что делает обработчик?** — Оно связывает форму входа с оболочкой без прямой ссылки: `MainViewModel` подписывается и после успешного входа выставляет `IsAuthenticated = true`, уведомляет вычисляемые свойства, убирает форму входа и открывает «Обзор».
6. **Что происходит при нажатии «Выйти»?** — `ShowLogin`: освобождается текущий экран, очищается `CurrentViewModel`, освобождается старая форма входа, вызывается `_session.SignOut()`, `IsAuthenticated = false`, создаётся и подписывается новая `LoginViewModel`, обновляются флаги вкладок.

## `InvestmentPortfolio/ViewModels/LoginViewModel.cs`

**Строк: 109.**

### Назначение и роль

`LoginViewModel` обслуживает экран входа и регистрации. Она хранит то, что ввёл пользователь (имя, пароль, подтверждение), текст статуса и режим («вход» или «регистрация»), а также две команды: выполнить вход/регистрацию и переключить режим. Вся проверка данных, хеширование пароля и запись в базу выполняются сервисом `IAuthenticationService`; ViewModel только вызывает его и показывает результат. Об успешном входе или регистрации она сообщает событием `LoginSucceeded`, которое слушает `MainViewModel`, а об очистке полей паролей просит представление событием `PasswordsClearRequested`.

### Построчный разбор

```csharp
1  using System.Windows.Input;
2  using InvestmentPortfolio.Commands;
3  using InvestmentPortfolio.Services;
4
5  namespace InvestmentPortfolio.ViewModels;
6
7  public class LoginViewModel : ViewModelBase
8  {
9      private readonly IAuthenticationService _authenticationService;
10      private string _username = string.Empty;
11      private string _password = string.Empty;
12      private string _confirmation = string.Empty;
13      private string _statusMessage = string.Empty;
14      private bool _isRegistrationMode;
15
```

**Строки 1–15. Подключения, класс и поля.**
- **1** — `using System.Windows.Input;` — нужен для `ICommand` (типы свойств команд).
- **2** — `using InvestmentPortfolio.Commands;` — подключает `RelayCommand`.
- **3** — `using InvestmentPortfolio.Services;` — подключает интерфейс `IAuthenticationService`; результат сервиса `ServiceResult` хранится в переменной `var`, поэтому отдельно его имя в коде не встречается, но тип тоже из этого пространства имён.
- **4** — пустая строка.
- **5** — файловое пространство имён `InvestmentPortfolio.ViewModels`.
- **6** — пустая строка.
- **7** — `public class LoginViewModel : ViewModelBase` — наследник базового класса, получает уведомления и `Dispose`.
- **8** — `{` открывает тело класса.
- **9** — `private readonly IAuthenticationService _authenticationService;` — сервис аутентификации, который умеет `Login`, `Register` и `ChangePassword`. Ссылка на интерфейс, а не на конкретный класс: ViewModel не знает, как именно хранятся пароли и где база, и её можно тестировать с подставным сервисом. Задаётся в конструкторе.
- **10** — `private string _username = string.Empty;` — поле для имени пользователя. Инициализация пустой строкой избавляет от `null` в привязках и при вызове сервиса.
- **11** — `private string _password = string.Empty;` — поле для пароля; значение попадает сюда из `PasswordBox` через code-behind.
- **12** — `private string _confirmation = string.Empty;` — поле для повторного пароля (нужно только в режиме регистрации).
- **13** — `private string _statusMessage = string.Empty;` — текст сообщения о результате последней попытки; показывается под полями.
- **14** — `private bool _isRegistrationMode;` — режим формы: `false` — вход, `true` — регистрация. По умолчанию `false`, то есть при открытии экрана показывается вход.
- **15** — пустая строка перед конструктором.

```csharp
16      public LoginViewModel(IAuthenticationService authenticationService)
17      {
18          _authenticationService = authenticationService;
19          SubmitCommand = new RelayCommand(Submit);
20          SwitchModeCommand = new RelayCommand(SwitchMode);
21      }
22
```

**Строки 16–22. Конструктор.**
- **16** — `public LoginViewModel(IAuthenticationService authenticationService)` — DI-контейнер передаёт сюда экземпляр `AuthenticationService`; вручную `new` нигде не вызывается.
- **17** — `{` открывает тело конструктора.
- **18** — `_authenticationService = authenticationService;` — сохраняем сервис для дальнейших вызовов.
- **19** — `SubmitCommand = new RelayCommand(Submit);` — создаём команду основной кнопки. Передан метод `Submit` без параметров, он подходит под `Action`; второй аргумент (предикат доступности) не указан, поэтому `CanExecute` всегда возвращает `true`. Так сделано сознательно: проверки (пустые поля, короткий пароль, совпадение паролей) выполняет сервис, и он же возвращает понятное сообщение. Если бы команда была отключена при пустых полях, пользователь не увидел бы, что именно не так.
- **20** — `SwitchModeCommand = new RelayCommand(SwitchMode);` — команда переключения между входом и регистрацией; тоже всегда доступна.
- **21** — `}` закрывает конструктор.
- **22** — пустая строка.

```csharp
23      public event EventHandler? LoginSucceeded;
24
25      public event EventHandler? PasswordsClearRequested;
26
27      public override string Title => IsRegistrationMode ? "Регистрация" : "Вход в систему";
28
29      public ICommand SubmitCommand { get; }
30
31      public ICommand SwitchModeCommand { get; }
32
```

**Строки 23–32. События, заголовок и команды.**
- **23** — `public event EventHandler? LoginSucceeded;` — событие «вход или регистрация успешно завершены». `EventHandler` — стандартный делегат вида `(object? sender, EventArgs e)`. Знак `?` у типа события означает, что подписчиков может не быть. Подписан `MainViewModel` (в `ShowLogin`), который в обработчике переключает экран на «Обзор».
- **24** — пустая строка.
- **25** — `public event EventHandler? PasswordsClearRequested;` — событие «очистите поля паролей на экране». Оно нужно потому, что `PasswordBox` не поддерживает привязку: ViewModel не может сама стереть текст из контролов. Представление `LoginView` подписывается на событие и вызывает `PasswordBox.Clear()` и `ConfirmationBox.Clear()`.
- **26** — пустая строка.
- **27** — `public override string Title => IsRegistrationMode ? "Регистрация" : "Вход в систему";` — переопределяет заголовок из базового класса. Он зависит от режима, поэтому при переключении режима нужно уведомить WPF (это делается в сеттере `IsRegistrationMode`). Заголовок выводится в `LoginView` через `{Binding Title}`.
- **28** — пустая строка.
- **29** — `public ICommand SubmitCommand { get; }` — команда основной кнопки; присвоена в конструкторе, снаружи только читается. В XAML: `Command="{Binding SubmitCommand}"`.
- **30** — пустая строка.
- **31** — `public ICommand SwitchModeCommand { get; }` — команда второй кнопки («Создать аккаунт» / «У меня уже есть аккаунт»).
- **32** — пустая строка перед свойствами ввода.

```csharp
33      public string Username
34      {
35          get => _username;
36          set => SetProperty(ref _username, value);
37      }
38
39      public string Password
40      {
41          get => _password;
42          set => SetProperty(ref _password, value);
43      }
44
45      public string Confirmation
46      {
47          get => _confirmation;
48          set => SetProperty(ref _confirmation, value);
49      }
50
51      public string StatusMessage
52      {
53          get => _statusMessage;
54          private set => SetProperty(ref _statusMessage, value);
55      }
56
```

**Строки 33–56. Свойства ввода и статуса.**
- **33** — `public string Username` — имя пользователя; привязано к `TextBox` (`Text="{Binding Username, UpdateSourceTrigger=PropertyChanged}"`).
- **34** — `{` открывает тело свойства.
- **35** — `get => _username;` — чтение поля.
- **36** — `set => SetProperty(ref _username, value);` — запись с уведомлением; компилятор подставит `"Username"` через `[CallerMemberName]`. `SetProperty` возвращает `bool`, но здесь результат не используется — уведомлений-зависимостей у этого свойства нет.
- **37** — `}` закрывает свойство.
- **38** — пустая строка.
- **39** — `public string Password` — пароль. В XAML его **нельзя** привязать к `PasswordBox`; свойство заполняется из code-behind в обработчике `OnPasswordChanged`, а читается в `Submit`.
- **40** — `{` открывает тело свойства.
- **41** — `get => _password;` — чтение поля.
- **42** — `set => SetProperty(ref _password, value);` — запись с уведомлением. Уведомление здесь не обязательно для отображения (`PasswordBox` не привязан), но `SetProperty` обеспечивает единообразие и позволяет коду узнать об изменении.
- **43** — `}` закрывает свойство.
- **44** — пустая строка.
- **45** — `public string Confirmation` — повтор пароля; используется только при регистрации, но существует всегда, чтобы не усложнять код.
- **46** — `{` открывает тело свойства.
- **47** — `get => _confirmation;` — чтение поля.
- **48** — `set => SetProperty(ref _confirmation, value);` — запись с уведомлением.
- **49** — `}` закрывает свойство.
- **50** — пустая строка.
- **51** — `public string StatusMessage` — сообщение о результате: «Неверное имя пользователя или пароль», «Пароли не совпадают» и т. п.
- **52** — `{` открывает тело свойства.
- **53** — `get => _statusMessage;` — чтение; привязано к `TextBlock` под полями.
- **54** — `private set => SetProperty(ref _statusMessage, value);` — сеттер закрыт: текст статуса меняет только сама ViewModel в `Submit` и `SwitchMode`. Благодаря уведомлению сообщение сразу появляется на экране.
- **55** — `}` закрывает свойство.
- **56** — пустая строка.

```csharp
57      public bool IsRegistrationMode
58      {
59          get => _isRegistrationMode;
60          private set
61          {
62              if (SetProperty(ref _isRegistrationMode, value))
63              {
64                  OnPropertyChanged(nameof(Title));
65                  OnPropertyChanged(nameof(SubmitButtonText));
66                  OnPropertyChanged(nameof(SwitchModeButtonText));
67                  OnPropertyChanged(nameof(ModeDescription));
68              }
69          }
70      }
71
72      public string SubmitButtonText => IsRegistrationMode ? "Зарегистрироваться" : "Войти";
73
74      public string SwitchModeButtonText => IsRegistrationMode ? "У меня уже есть аккаунт" : "Создать аккаунт";
75
76      public string ModeDescription => IsRegistrationMode
77          ? "Придумайте имя пользователя и пароль."
78          : "Введите данные своего аккаунта.";
79
```

**Строки 57–79. Режим формы и вычисляемые подписи.**
- **57** — `public bool IsRegistrationMode` — режим: `false` — вход, `true` — регистрация. К нему привязан `DataTrigger` в `LoginView.xaml`, который показывает или скрывает блок «Повторите пароль».
- **58** — `{` открывает тело свойства.
- **59** — `get => _isRegistrationMode;` — чтение поля.
- **60** — `private set` — снаружи режим не меняют; единственное место изменения — `SwitchMode` (плюс начальное значение в поле).
- **61** — `{` открывает тело сеттера.
- **62** — `if (SetProperty(ref _isRegistrationMode, value))` — `SetProperty` записывает значение, уведомляет о `IsRegistrationMode` и возвращает `true`, только если режим действительно сменился. Именно поэтому при повторной установке того же значения лишние уведомления не рассылаются.
- **63** — `{` открывает ветку «режим изменился».
- **64** — `OnPropertyChanged(nameof(Title));` — заголовок «Вход в систему»/«Регистрация» зависит от режима, уведомляем о нём.
- **65** — `OnPropertyChanged(nameof(SubmitButtonText));` — обновляем текст основной кнопки.
- **66** — `OnPropertyChanged(nameof(SwitchModeButtonText));` — обновляем текст кнопки переключения режима.
- **67** — `OnPropertyChanged(nameof(ModeDescription));` — обновляем поясняющую строку под заголовком.
- **68** — `}` закрывает ветку `if`.
- **69** — `}` закрывает сеттер.
- **70** — `}` закрывает свойство.
- **71** — пустая строка.
- **72** — `public string SubmitButtonText => IsRegistrationMode ? "Зарегистрироваться" : "Войти";` — вычисляемый текст основной кнопки: в режиме регистрации «Зарегистрироваться», иначе «Войти». Привязан к `Content` кнопки.
- **73** — пустая строка.
- **74** — `public string SwitchModeButtonText => IsRegistrationMode ? "У меня уже есть аккаунт" : "Создать аккаунт";` — текст второй кнопки: в режиме регистрации предлагает вернуться ко входу, в режиме входа — создать аккаунт.
- **75** — пустая строка.
- **76** — `public string ModeDescription => IsRegistrationMode` — начало вычисляемой поясняющей строки под заголовком.
- **77** — `? "Придумайте имя пользователя и пароль."` — текст для регистрации.
- **78** — `: "Введите данные своего аккаунта.";` — текст для входа.
- **79** — пустая строка.

Обратите внимание: четыре свойства `Title`, `SubmitButtonText`, `SwitchModeButtonText`, `ModeDescription` не имеют собственных полей. Они каждый раз вычисляются из `IsRegistrationMode`, поэтому уведомлять о них нужно вручную — что и делает сеттер строками 64–67. Без этих вызовов текст кнопок и заголовок остались бы прежними после нажатия «Создать аккаунт».

```csharp
80      private void Submit()
81      {
82          var result = IsRegistrationMode
83              ? _authenticationService.Register(Username, Password, Confirmation)
84              : _authenticationService.Login(Username, Password);
85          StatusMessage = result.Message;
86          if (result.Success)
87          {
88              LoginSucceeded?.Invoke(this, EventArgs.Empty);
89          }
90          else
91          {
92              ClearPasswords();
93          }
94      }
95
```

**Строки 80–95. `Submit` — вход или регистрация.**
- **80** — `private void Submit()` — метод, который выполняет команда `SubmitCommand`. Вызывается кнопкой или клавишей Enter (её обрабатывает code-behind `LoginView`, вызывая эту же команду).
- **81** — `{` открывает тело метода.
- **82** — `var result = IsRegistrationMode` — начало условного выражения: выбираем, какой метод сервиса вызвать, в зависимости от режима.
- **83** — `? _authenticationService.Register(Username, Password, Confirmation)` — в режиме регистрации передаём имя, пароль и подтверждение. Сервис сам проверит длину и допустимые символы имени, длину пароля, совпадение подтверждения, уникальность имени, захеширует пароль, создаст пользователя и выполнит `session.SignIn(user)`.
- **84** — `: _authenticationService.Login(Username, Password);` — в режиме входа передаём имя и пароль. Сервис найдёт пользователя по нормализованному имени, проверит хеш пароля, проверит блокировку и при успехе выполнит `session.SignIn(user)`. Оба метода возвращают `ServiceResult` — запись с `Success` и `Message`; `var` выводит этот тип автоматически.
- **85** — `StatusMessage = result.Message;` — показываем сообщение сервиса: при ошибке — причину, при успехе — приветствие или «Регистрация завершена.». Присваивание уведомляет WPF.
- **86** — `if (result.Success)` — если сервис сообщил об успехе (сессия уже заполнена сервисом).
- **87** — `{` открывает ветку успеха.
- **88** — `LoginSucceeded?.Invoke(this, EventArgs.Empty);` — поднимаем событие. `EventArgs.Empty` — пустые аргументы, данных событие не несёт. `MainViewModel.OnLoginSucceeded` синхронно переключит интерфейс на «Обзор». Сама ViewModel ничего не знает о навигации — это и есть развязка через событие.
- **89** — `}` закрывает ветку успеха.
- **90** — `else` — иначе (вход или регистрация не удались).
- **91** — `{` открывает ветку ошибки.
- **92** — `ClearPasswords();` — очищаем введённые пароли (и в свойствах, и в полях на экране). Имя пользователя не трогаем: его удобно поправить и повторить попытку.
- **93** — `}` закрывает ветку ошибки.
- **94** — `}` закрывает метод.
- **95** — пустая строка.

Почему при успехе пароли не очищаются? Форма входа сразу скрывается и заменяется рабочим экраном, а сама `LoginViewModel` освобождается. Очистка в этом случае не нужна; `ClearPasswords` вызывается только при ошибке.

```csharp
96      private void SwitchMode()
97      {
98          IsRegistrationMode = !IsRegistrationMode;
99          StatusMessage = string.Empty;
100          ClearPasswords();
101      }
102
103      private void ClearPasswords()
104      {
105          Password = string.Empty;
106          Confirmation = string.Empty;
107          PasswordsClearRequested?.Invoke(this, EventArgs.Empty);
108      }
109  }
```

**Строки 96–109. `SwitchMode` и `ClearPasswords`.**
- **96** — `private void SwitchMode()` — метод команды переключения режима.
- **97** — `{` открывает тело метода.
- **98** — `IsRegistrationMode = !IsRegistrationMode;` — инвертируем режим. Сеттер уведомит о смене режима и всех вычисляемых подписей, а `DataTrigger` в разметке покажет/скроет поле подтверждения.
- **99** — `StatusMessage = string.Empty;` — старое сообщение об ошибке (например, «Пароли не совпадают») к другому режиму не относится, поэтому стираем его.
- **100** — `ClearPasswords();` — стираем пароль и подтверждение: при переключении режима не хотим случайно отправить старый пароль или оставить скрытое подтверждение.
- **101** — `}` закрывает метод.
- **102** — пустая строка.
- **103** — `private void ClearPasswords()` — общий помощник очистки паролей; вызывается из `Submit` при ошибке и из `SwitchMode`.
- **104** — `{` открывает тело метода.
- **105** — `Password = string.Empty;` — обнуляем пароль в ViewModel. Через `SetProperty` это уведомляет WPF, но `PasswordBox` к свойству не привязан, поэтому видимый текст в поле сам не исчезнет.
- **106** — `Confirmation = string.Empty;` — то же для подтверждения.
- **107** — `PasswordsClearRequested?.Invoke(this, EventArgs.Empty);` — просим представление очистить сами `PasswordBox`. `LoginView` в обработчике вызывает `PasswordBox.Clear()` и `ConfirmationBox.Clear()`. Эти вызовы снова поднимут `PasswordChanged`, который присвоит в свойства пустые строки; `SetProperty` увидит, что значения уже равны, и лишних уведомлений не будет — рекурсии нет.
- **108** — `}` закрывает метод.
- **109** — `}` закрывает класс.

### Тонкие места

- `PasswordBox.Password` не является свойством зависимости, поэтому привязать его к `Password` нельзя. Отсюда два «мостика» в code-behind `LoginView`: `PasswordChanged` → свойство ViewModel и событие `PasswordsClearRequested` → `PasswordBox.Clear()`. Это стандартный приём WPF. Представление подписывается на событие при смене `DataContext` и отписывается от старой ViewModel: так старый экземпляр не дёргает обработчик и не удерживает представление через событие, а если один и тот же экземпляр ViewModel когда-нибудь переиспользуют, без отписки обработчик бы задублировался.
- Пароль — обычная строка C#. Очистка полей и свойств уменьшает время жизни открытого текста, но строки в .NET неизменяемы, и гарантировать «затирание» памяти нельзя. Для учебного проекта это нормально; в реальной системе стоит минимизировать хранение пароля в управляемых строках.
- Сообщение об успехе (`StatusMessage`) в `LoginView` всегда рисуется цветом `DangerBrush`, то есть красным. На практике его никто не увидит: при успехе экран сразу скрывается. Но если бы форму оставили открытой, успешный текст выглядел бы как ошибка.
- При успехе пароли не очищаются через `ClearPasswords`: экран закрывается, ViewModel освобождается. Если добавить в `Submit` код после `LoginSucceeded?.Invoke`, нужно помнить, что `MainViewModel` в этот момент уже вызвал `Dispose` этой ViewModel.
- `PasswordsClearRequested` поднимается после очистки свойств. Если подписчиков нет (форма ещё не отрисована), `?.Invoke` просто ничего не делает — исключения не будет.
- Валидация целиком в `AuthenticationService`, а ViewModel не содержит проверок длины/совпадения паролей. Это хорошо для разделения ответственности и тестирования, но означает, что при изменении правил сообщения и ограничения меняются в сервисе, а не здесь. Проверка пустых полей и блокировки пользователя тоже в сервисе.
- `Username` не очищается ни при ошибке, ни при смене режима — это осознанное удобство. Если нужно скрывать имя, это надо делать отдельно.

### Что спросят на защите

1. **Почему пароль не привязан к `PasswordBox` через `Binding` и как он попадает в ViewModel?** — `PasswordBox.Password` не свойство зависимости, привязка к нему не работает. В `LoginView.xaml.cs` на событие `PasswordChanged` присваивается `viewModel.Password = PasswordBox.Password` (и аналогично для подтверждения).
2. **Зачем событие `PasswordsClearRequested`, если свойства уже очищены?** — Очистка свойств не меняет видимый текст `PasswordBox`, потому что привязки нет. Событие заставляет code-behind вызвать `Clear()` у контролов, чтобы поле на экране тоже опустело.
3. **Что делает `Submit` и когда поднимается `LoginSucceeded`?** — В зависимости от режима вызывает `Register` или `Login` сервиса, сохраняет `result.Message` в `StatusMessage`; при успехе поднимает `LoginSucceeded` (его обрабатывает `MainViewModel`), при ошибке очищает пароли.
4. **Почему при ошибке очищаются пароли, а имя пользователя — нет?** — Пароль не должен висеть в полях после неудачной попытки и при смене режима; имя нужно, чтобы исправить опечатку и повторить вход.
5. **Зачем в сеттере `IsRegistrationMode` столько `OnPropertyChanged`?** — `Title`, `SubmitButtonText`, `SwitchModeButtonText` и `ModeDescription` — вычисляемые свойства, WPF сам не узнает, что они изменились; их имена нужно объявить вручную.
6. **Кто отвечает за проверку корректности логина и пароля?** — `AuthenticationService` (`Login`/`Register`): он проверяет поля, совпадение паролей, уникальность имени, хеш и блокировку; ViewModel только отображает `ServiceResult.Message`.

## `InvestmentPortfolio/ViewModels/ProfileViewModel.cs`

**Строк: 74.**

### Назначение и роль

`ProfileViewModel` обслуживает вкладку «Профиль»: показывает имя текущего пользователя и позволяет сменить пароль. Она хранит три поля (текущий пароль, новый, подтверждение), текст статуса и признак ошибки, а также одну команду `ChangePasswordCommand`. Проверку текущего пароля, требований к новому и запись нового хеша выполняет `IAuthenticationService.ChangePassword`. Как и на форме входа, пароли вводятся через `PasswordBox`, поэтому ViewModel связана с представлением событиями `PasswordsClearRequested` и свойствами, которые заполняет code-behind.

### Построчный разбор

```csharp
1  using System.Windows.Input;
2  using InvestmentPortfolio.Commands;
3  using InvestmentPortfolio.Services;
4
5  namespace InvestmentPortfolio.ViewModels;
6
7  public class ProfileViewModel : ViewModelBase
8  {
9      private readonly IAuthenticationService _authenticationService;
10      private string _currentPassword = string.Empty;
11      private string _newPassword = string.Empty;
12      private string _confirmation = string.Empty;
13      private string _statusMessage = string.Empty;
14      private bool _isStatusError;
15
```

**Строки 1–15. Подключения, класс и поля.**
- **1** — `using System.Windows.Input;` — нужен для `ICommand`.
- **2** — `using InvestmentPortfolio.Commands;` — подключает `RelayCommand`.
- **3** — `using InvestmentPortfolio.Services;` — подключает `IAuthenticationService` и `UserSession`.
- **4** — пустая строка.
- **5** — файловое пространство имён `InvestmentPortfolio.ViewModels`.
- **6** — пустая строка.
- **7** — `public class ProfileViewModel : ViewModelBase` — наследник базового класса.
- **8** — `{` открывает тело класса.
- **9** — `private readonly IAuthenticationService _authenticationService;` — сервис, который проверяет текущий пароль и сохраняет новый хеш. Получен в конструкторе, хранится в `readonly`-поле.
- **10** — `private string _currentPassword = string.Empty;` — поле для текущего пароля (вводится в `CurrentPasswordBox`).
- **11** — `private string _newPassword = string.Empty;` — поле для нового пароля.
- **12** — `private string _confirmation = string.Empty;` — поле для повторного ввода нового пароля.
- **13** — `private string _statusMessage = string.Empty;` — текст сообщения о результате («Пароль успешно изменён.» или причина ошибки).
- **14** — `private bool _isStatusError;` — признак «последнее сообщение — ошибка»; по умолчанию `false`. На него реагирует стиль текста статуса: при `true` цвет меняется на красный.
- **15** — пустая строка перед конструктором.

```csharp
16      public ProfileViewModel(IAuthenticationService authenticationService, UserSession session)
17      {
18          _authenticationService = authenticationService;
19          Username = session.CurrentUser?.Username ?? string.Empty;
20          ChangePasswordCommand = new RelayCommand(ChangePassword);
21      }
22
```

**Строки 16–22. Конструктор.**
- **16** — `public ProfileViewModel(IAuthenticationService authenticationService, UserSession session)` — две зависимости: сервис аутентификации и сессия. Обе передаёт DI-контейнер.
- **17** — `{` открывает тело конструктора.
- **18** — `_authenticationService = authenticationService;` — сохраняем сервис.
- **19** — `Username = session.CurrentUser?.Username ?? string.Empty;` — берём имя у текущего пользователя сессии. `?.` даёт `null`, если пользователь почему-то не вошёл; `??` заменяет `null` на пустую строку. Значение записывается один раз в конструкторе, поэтому свойство `Username` можно сделать доступным только для чтения.
- **20** — `ChangePasswordCommand = new RelayCommand(ChangePassword);` — команда кнопки «Изменить пароль»; предиката нет, команда всегда доступна, проверки — в сервисе.
- **21** — `}` закрывает конструктор.
- **22** — пустая строка.

```csharp
23      public override string Title => "Профиль";
24
25      public event EventHandler? PasswordsClearRequested;
26
27      public string Username { get; }
28
29      public ICommand ChangePasswordCommand { get; }
30
```

**Строки 23–30. Заголовок, событие, имя и команда.**
- **23** — `public override string Title => "Профиль";` — заголовок вкладки для `MainWindow.xaml` (свойство `CurrentViewModel.Title`); константа, уведомлять о ней не нужно.
- **24** — пустая строка.
- **25** — `public event EventHandler? PasswordsClearRequested;` — событие для представления: «очисти `PasswordBox`». `ProfileView` подписывается на него в `OnDataContextChanged` и в обработчике вызывает `Clear()` у трёх полей. Без этого события свойства ViewModel очистились бы, а видимый текст остался.
- **26** — пустая строка.
- **27** — `public string Username { get; }` — имя пользователя только для чтения; заполняется в конструкторе (строка 19). Привязано к `TextBlock` в `ProfileView.xaml`. Уведомление не нужно: значение не меняется, пока жива ViewModel, а при каждом новом заходе на вкладку создаётся новая ViewModel.
- **28** — пустая строка.
- **29** — `public ICommand ChangePasswordCommand { get; }` — команда кнопки смены пароля, присвоена в конструкторе.
- **30** — пустая строка перед свойствами паролей.

```csharp
31      public string CurrentPassword
32      {
33          get => _currentPassword;
34          set => SetProperty(ref _currentPassword, value);
35      }
36
37      public string NewPassword
38      {
39          get => _newPassword;
40          set => SetProperty(ref _newPassword, value);
41      }
42
43      public string Confirmation
44      {
45          get => _confirmation;
46          set => SetProperty(ref _confirmation, value);
47      }
48
```

**Строки 31–48. Три свойства паролей.**
- **31** — `public string CurrentPassword` — текущий пароль; заполняется из `CurrentPasswordBox` через code-behind `OnCurrentPasswordChanged`.
- **32** — `{` открывает тело свойства.
- **33** — `get => _currentPassword;` — чтение поля.
- **34** — `set => SetProperty(ref _currentPassword, value);` — запись с уведомлением; имя `"CurrentPassword"` подставит компилятор.
- **35** — `}` закрывает свойство.
- **36** — пустая строка.
- **37** — `public string NewPassword` — новый пароль; заполняется из `NewPasswordBox`.
- **38** — `{` открывает тело свойства.
- **39** — `get => _newPassword;` — чтение поля.
- **40** — `set => SetProperty(ref _newPassword, value);` — запись с уведомлением.
- **41** — `}` закрывает свойство.
- **42** — пустая строка.
- **43** — `public string Confirmation` — повтор нового пароля; заполняется из `ConfirmationBox`.
- **44** — `{` открывает тело свойства.
- **45** — `get => _confirmation;` — чтение поля.
- **46** — `set => SetProperty(ref _confirmation, value);` — запись с уведомлением.
- **47** — `}` закрывает свойство.
- **48** — пустая строка.

Все три свойства публичные для записи, потому что code-behind представления присваивает им значения по мере ввода. В XAML они не привязаны к `PasswordBox` — по той же причине, что и на форме входа.

```csharp
49      public string StatusMessage
50      {
51          get => _statusMessage;
52          private set => SetProperty(ref _statusMessage, value);
53      }
54
55      public bool IsStatusError
56      {
57          get => _isStatusError;
58          private set => SetProperty(ref _isStatusError, value);
59      }
60
```

**Строки 49–60. Статус и признак ошибки.**
- **49** — `public string StatusMessage` — текст результата; привязан к `TextBlock` в `ProfileView`.
- **50** — `{` открывает тело свойства.
- **51** — `get => _statusMessage;` — чтение поля.
- **52** — `private set => SetProperty(ref _statusMessage, value);` — запись только изнутри ViewModel, с уведомлением. Значение выставляется в `ChangePassword` из `result.Message`.
- **53** — `}` закрывает свойство.
- **54** — пустая строка.
- **55** — `public bool IsStatusError` — признак «сообщение является ошибкой»; привязан не напрямую, а через `DataTrigger` в глобальном стиле `StatusTextStyle` (`App.xaml`): при `True` цвет текста становится `DangerBrush`, иначе — `AccentBrush`.
- **56** — `{` открывает тело свойства.
- **57** — `get => _isStatusError;` — чтение поля.
- **58** — `private set => SetProperty(ref _isStatusError, value);` — закрытая запись с уведомлением, чтобы цвет текста обновился сразу.
- **59** — `}` закрывает свойство.
- **60** — пустая строка.

```csharp
61      private void ChangePassword()
62      {
63          var result = _authenticationService.ChangePassword(CurrentPassword, NewPassword, Confirmation);
64          StatusMessage = result.Message;
65          IsStatusError = !result.Success;
66          if (result.Success)
67          {
68              CurrentPassword = string.Empty;
69              NewPassword = string.Empty;
70              Confirmation = string.Empty;
71              PasswordsClearRequested?.Invoke(this, EventArgs.Empty);
72          }
73      }
74  }
```

**Строки 61–74. `ChangePassword` — смена пароля.**
- **61** — `private void ChangePassword()` — метод команды `ChangePasswordCommand`.
- **62** — `{` открывает тело метода.
- **63** — `var result = _authenticationService.ChangePassword(CurrentPassword, NewPassword, Confirmation);` — передаём все три значения сервису. Сервис проверяет, что пользователь вошёл, что текущий пароль верен, что новый пароль удовлетворяет требованиям (6–128 символов), что подтверждение совпадает и что новый пароль отличается от текущего; затем хеширует новый пароль, сохраняет соль и хеш в базу. Наружу возвращается `ServiceResult`.
- **64** — `StatusMessage = result.Message;` — показываем сообщение сервиса: при успехе — «Пароль успешно изменён.», при ошибке — конкретную причину.
- **65** — `IsStatusError = !result.Success;` — выставляем признак ошибки **при каждой попытке**. Если предыдущая попытка была неудачной, а новая успешна, флаг сбрасывается в `false`, и текст снова становится цветом акцента. Если бы строку убрать, красный цвет мог бы остаться после успеха.
- **66** — `if (result.Success)` — дальнейшие действия только при успехе.
- **67** — `{` открывает ветку успеха.
- **68** — `CurrentPassword = string.Empty;` — очищаем текущий пароль в ViewModel.
- **69** — `NewPassword = string.Empty;` — очищаем новый пароль.
- **70** — `Confirmation = string.Empty;` — очищаем подтверждение.
- **71** — `PasswordsClearRequested?.Invoke(this, EventArgs.Empty);` — просим представление очистить три `PasswordBox` (они не привязаны к свойствам). Очистка свойств сама по себе видимый текст не уберёт.
- **72** — `}` закрывает ветку успеха.
- **73** — `}` закрывает метод.
- **74** — `}` закрывает класс.

При ошибке поля **не очищаются**: пользователь видит сообщение, исправляет опечатку и нажимает кнопку снова. Стирать введённое имеет смысл только после успешной смены пароля.

### Тонкие места

- `Username` — снимок имени на момент создания ViewModel. Если бы пользователь как-то сменил имя при открытом профиле, надпись не обновилась бы; но такой функции в приложении нет, а при каждом переходе на вкладку ViewModel создаётся заново. Уведомления у свойства нет, потому что оно не меняется.
- `IsStatusError` выставляется в `ChangePassword` на каждом вызове, поэтому цвет текста всегда соответствует последнему результату. При первом открытии вкладки `StatusMessage` пуст, и цвет не виден.
- При ошибке пароли остаются в полях и в свойствах; при успехе очищаются и там, и на экране. Это сознательная разница: ошибку пользователь исправляет, а после успеха вводить те же пароли повторно не нужно.
- Смена пароля не затрагивает `UserSession` (там нет пароля) и не завершает сессию: пользователь продолжает работать. Других активных сеансов в локальном приложении нет.
- `ProfileView` при смене `DataContext` отписывается от старого `PasswordsClearRequested` и подписывается на новый. Это гигиена подписок: старый экземпляр ViewModel не должен дёргать представление и удерживать его через событие, а при переиспользовании одного экземпляра обработчик не задублируется. Это забота представления, а не ViewModel.
- В отличие от `LoginViewModel`, здесь нет события «успех», потому что после смены пароля никуда переходить не нужно: достаточно показать сообщение. Навигацией занимается только `MainViewModel`.
- Проверки находятся в `AuthenticationService.ChangePassword`, включая проверку «новый пароль не совпадает с текущим»; ViewModel не дублирует их. Если пользователь не вошёл, сервис вернёт ошибку «Необходимо войти в аккаунт.» — хотя в обычном сценарии экран профиля доступен только после входа.

### Что спросят на защите

1. **Откуда `ProfileViewModel` знает имя пользователя?** — В конструкторе читает `session.CurrentUser?.Username`; это снимок на момент создания ViewModel. Свойство доступно только для чтения.
2. **Где проверяются требования к новому паролю?** — В `AuthenticationService.ChangePassword`: текущий пароль, длина нового, совпадение подтверждения, отличие от текущего. ViewModel только передаёт введённые значения и показывает `ServiceResult`.
3. **Зачем свойство `IsStatusError`?** — Чтобы стиль текста статуса выбирал цвет: при ошибке красный, при успехе — цвет акцента. Оно обновляется при каждой попытке, поэтому цвет не «залипает».
4. **Почему при ошибке поля не очищаются, а при успехе — очищаются?** — При ошибке пользователю нужно исправить ввод, терять его нельзя. После успеха пароли больше не нужны, и их очистка — гигиена безопасности.
5. **Зачем событие `PasswordsClearRequested`, если свойства и так обнуляются?** — `PasswordBox` не поддерживает привязку, и очистка свойств не меняет текст в контролах. Событие заставляет `ProfileView` вызвать `Clear()` у трёх полей.
6. **Почему `Username` не уведомляет об изменениях и не имеет сеттера?** — Значение задаётся один раз в конструкторе и дальше не меняется; при новом заходе на вкладку создаётся новая ViewModel, поэтому уведомления не нужны.

## `InvestmentPortfolio/ViewModels/AdminViewModel.cs`

**Строк: 204.**

### Назначение и роль

`AdminViewModel` обслуживает вкладку «Пользователи», доступную администратору. Она показывает список всех пользователей в `ObservableCollection<User>`, хранит выбранную строку, поля «новый логин» и «пароль / новый пароль», статус операции и пять команд: создать, заблокировать/разблокировать, сбросить пароль, удалить и обновить список. Сама ViewModel не меняет пользователей в базе напрямую: для этого она вызывает `IUserManagementService`, который проверяет права администратора, валидирует данные, хеширует пароли и сохраняет изменения. Для чтения списка используется собственный `InvestmentDbContext` этой ViewModel. С помощью `IDialogService` показываются ошибки и запрос подтверждения удаления.

### Построчный разбор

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
11  public class AdminViewModel : ViewModelBase
12  {
13      private readonly InvestmentDbContext _context;
14      private readonly IDialogService _dialogService;
15      private readonly IUserManagementService _userManagementService;
16      private User? _selectedUser;
17      private string _newUsername = string.Empty;
18      private string _newPassword = string.Empty;
19      private string _statusMessage = string.Empty;
20      private bool _isStatusError;
21
```

**Строки 1–21. Подключения, класс и поля.**
- **1** — `using System.Collections.ObjectModel;` — нужен для `ObservableCollection<User>` (коллекция с уведомлениями для `DataGrid`).
- **2** — `using System.Windows.Input;` — для `ICommand`.
- **3** — `using InvestmentPortfolio.Commands;` — для `RelayCommand`.
- **4** — `using InvestmentPortfolio.Data;` — для `InvestmentDbContext`.
- **5** — `using InvestmentPortfolio.Models;` — для сущности `User`.
- **6** — `using InvestmentPortfolio.Services;` — для `IDialogService`, `IUserManagementService` и `ServiceResult`.
- **7** — `using Microsoft.EntityFrameworkCore;` — нужен для методов EF Core, в частности расширения `AsNoTracking()` и работы с `ChangeTracker`. Без этого `using` вызов `AsNoTracking()` не скомпилируется.
- **8** — пустая строка.
- **9** — файловое пространство имён `InvestmentPortfolio.ViewModels`.
- **10** — пустая строка.
- **11** — `public class AdminViewModel : ViewModelBase` — наследник базового класса.
- **12** — `{` открывает тело класса.
- **13** — `private readonly InvestmentDbContext _context;` — контекст базы данных для чтения списка пользователей. Он приходит из DI (при текущей регистрации — новый transient-экземпляр) и освобождается в `Dispose`.
- **14** — `private readonly IDialogService _dialogService;` — сервис диалогов: `ShowError` (модальное сообщение об ошибке) и `Confirm` (вопрос «Да/Нет»). Singleton, поэтому один на всё приложение.
- **15** — `private readonly IUserManagementService _userManagementService;` — сервис управления пользователями: создание, блокировка, сброс пароля, удаление. Внутри он проверяет, что операцию выполняет администратор, и сам работает с базой.
- **16** — `private User? _selectedUser;` — выбранная в таблице строка; `null`, если ничего не выбрано. Это экземпляр `User`, загруженный из базы без отслеживания.
- **17** — `private string _newUsername = string.Empty;` — текст поля «Новый пользователь»; используется только при создании.
- **18** — `private string _newPassword = string.Empty;` — пароль для создания пользователя или новый пароль для сброса. Одно поле обслуживает две операции.
- **19** — `private string _statusMessage = string.Empty;` — текст последнего результата операции.
- **20** — `private bool _isStatusError;` — признак «последний результат — ошибка»; управляет цветом текста статуса.
- **21** — пустая строка перед конструктором.

```csharp
22      public AdminViewModel(
23          InvestmentDbContext context,
24          IDialogService dialogService,
25          IUserManagementService userManagementService)
26      {
27          _context = context;
28          _dialogService = dialogService;
29          _userManagementService = userManagementService;
30          CreateUserCommand = new RelayCommand(CreateUser);
31          ToggleBlockCommand = new RelayCommand(ToggleBlock, () => SelectedUser is not null && !SelectedUser.IsAdministrator);
32          ResetPasswordCommand = new RelayCommand(ResetPassword, () => SelectedUser is not null);
33          DeleteUserCommand = new RelayCommand(DeleteUser, () => SelectedUser is not null && !SelectedUser.IsAdministrator);
34          RefreshCommand = new RelayCommand(LoadUsers);
35          LoadUsers();
36      }
37
```

**Строки 22–37. Конструктор: зависимости, команды, первичная загрузка.**
- **22** — `public AdminViewModel(` — начало объявления конструктора; параметры перенесены на несколько строк для читаемости.
- **23** — `InvestmentDbContext context,` — первый параметр: контекст базы данных.
- **24** — `IDialogService dialogService,` — второй: сервис диалогов.
- **25** — `IUserManagementService userManagementService)` — третий: сервис управления пользователями; закрывающая скобка и открывающая фигурная скобка тела — на следующей строке.
- **26** — `{` открывает тело конструктора.
- **27** — `_context = context;` — сохраняем контекст.
- **28** — `_dialogService = dialogService;` — сохраняем сервис диалогов.
- **29** — `_userManagementService = userManagementService;` — сохраняем сервис управления пользователями.
- **30** — `CreateUserCommand = new RelayCommand(CreateUser);` — команда «Создать пользователя». Предиката нет: команда всегда доступна, а пустые/некорректные логин и пароль отклонит сервис с сообщением.
- **31** — `ToggleBlockCommand = new RelayCommand(ToggleBlock, () => SelectedUser is not null && !SelectedUser.IsAdministrator);` — команда блокировки. Второй аргумент — предикат `CanExecute`: она доступна, только если кто-то выбран **и** это не администратор. Пока условие ложно, кнопка в `AdminView` будет неактивна.
- **32** — `ResetPasswordCommand = new RelayCommand(ResetPassword, () => SelectedUser is not null);` — сброс пароля доступен для любого выбранного пользователя, включая администратора (администратор тоже может забыть пароль; сервис это разрешает). Предикат проверяет только наличие выбора.
- **33** — `DeleteUserCommand = new RelayCommand(DeleteUser, () => SelectedUser is not null && !SelectedUser.IsAdministrator);` — удаление доступно только для выбранного не-администратора. Встроенного администратора удалить нельзя, и кнопка для него будет неактивна.
- **34** — `RefreshCommand = new RelayCommand(LoadUsers);` — команда кнопки «Обновить»: просто перечитывает список; всегда доступна.
- **35** — `LoadUsers();` — сразу загружаем список, чтобы таблица не была пустой при открытии вкладки. Конструктор выполняется в UI-потоке синхронно; к этому моменту база уже создана и миграции применены в `App.OnStartup`.
- **36** — `}` закрывает конструктор.
- **37** — пустая строка.

Предикаты `CanExecute` читают `SelectedUser` в момент проверки. `RelayCommand` переадресует `CanExecuteChanged` событию `CommandManager.RequerySuggested`, поэтому WPF сам перепроверяет предикат при смене фокуса и вводе. При этом методы-команды всё равно проверяют `SelectedUser` на `null`: полагаться только на доступность кнопки нельзя (команду могут вызвать и из кода).

```csharp
38      public override string Title => "Управление пользователями";
39
40      public event EventHandler? PasswordClearRequested;
41
42      public ObservableCollection<User> Users { get; } = [];
43
44      public ICommand CreateUserCommand { get; }
45
46      public ICommand ToggleBlockCommand { get; }
47
48      public ICommand ResetPasswordCommand { get; }
49
50      public ICommand DeleteUserCommand { get; }
51
52      public ICommand RefreshCommand { get; }
53
```

**Строки 38–53. Заголовок, событие, коллекция и команды.**
- **38** — `public override string Title => "Управление пользователями";` — заголовок экрана; выводится в `MainWindow.xaml` через `CurrentViewModel.Title`.
- **39** — пустая строка.
- **40** — `public event EventHandler? PasswordClearRequested;` — событие «очисти поле пароля в `AdminView`». Оно нужно, потому что `PasswordBox` в `AdminView` не привязан к `NewPassword`; code-behind подписывается на событие и вызывает `PasswordBox.Clear()`. Обратите внимание: имя события в единственном числе — в форме только одно поле пароля.
- **41** — пустая строка.
- **42** — `public ObservableCollection<User> Users { get; } = [];` — коллекция пользователей для `DataGrid` (`ItemsSource="{Binding Users}"`). `= []` — коллекция-выражение C# 12, создающая пустую `ObservableCollection<User>`. Свойство только для чтения: коллекцию не заменяют, а очищают и наполняют через `Add`; благодаря уведомлениям `ObservableCollection` таблица и привязка `Users.Count` в заголовке обновляются автоматически.
- **43** — пустая строка.
- **44** — `public ICommand CreateUserCommand { get; }` — команда кнопки «Создать пользователя».
- **45** — пустая строка.
- **46** — `public ICommand ToggleBlockCommand { get; }` — команда кнопки «Заблокировать»/«Разблокировать».
- **47** — пустая строка.
- **48** — `public ICommand ResetPasswordCommand { get; }` — команда кнопки «Сбросить пароль».
- **49** — пустая строка.
- **50** — `public ICommand DeleteUserCommand { get; }` — команда кнопки «Удалить пользователя».
- **51** — пустая строка.
- **52** — `public ICommand RefreshCommand { get; }` — команда кнопки «Обновить».
- **53** — пустая строка перед выбранным пользователем.

Все команды объявлены с пустым сеттером и инициализируются в конструкторе; в `AdminView.xaml` они привязаны через `Command="{Binding ...}"`.

```csharp
54      public User? SelectedUser
55      {
56          get => _selectedUser;
57          set
58          {
59              if (SetProperty(ref _selectedUser, value))
60              {
61                  OnPropertyChanged(nameof(SelectedUserName));
62                  OnPropertyChanged(nameof(BlockButtonText));
63              }
64          }
65      }
66
67      public string SelectedUserName => SelectedUser?.Username ?? "Пользователь не выбран";
68
69      public string BlockButtonText => SelectedUser?.IsBlocked == true ? "Разблокировать" : "Заблокировать";
70
```

**Строки 54–70. Выбранный пользователь и вычисляемые подписи.**
- **54** — `public User? SelectedUser` — выбранная строка; привязано к `SelectedItem` `DataGrid` (`SelectedItem="{Binding SelectedUser}"`).
- **55** — `{` открывает тело свойства.
- **56** — `get => _selectedUser;` — чтение поля.
- **57** — `set` — открытый сеттер: выбор строки в таблице записывается в ViewModel.
- **58** — `{` открывает тело сеттера.
- **59** — `if (SetProperty(ref _selectedUser, value))` — записываем значение и узнаём, действительно ли выбор изменился. Если выбрать ту же строку или сбросить `null` в `null`, уведомления зависимостей не нужны.
- **60** — `{` открывает ветку «выбор изменился».
- **61** — `OnPropertyChanged(nameof(SelectedUserName));` — обновляем подпись «Выбранный аккаунт» в правой панели: она зависит от `SelectedUser`.
- **62** — `OnPropertyChanged(nameof(BlockButtonText));` — обновляем текст кнопки блокировки: для заблокированного пользователя это «Разблокировать», для активного — «Заблокировать».
- **63** — `}` закрывает ветку `if`.
- **64** — `}` закрывает сеттер.
- **65** — `}` закрывает свойство.
- **66** — пустая строка.
- **67** — `public string SelectedUserName => SelectedUser?.Username ?? "Пользователь не выбран";` — вычисляемая подпись: имя выбранного пользователя или текст-заглушка. `?.` защищает от `null`, `??` подставляет заглушку. Уведомляется из строки 61.
- **68** — пустая строка.
- **69** — `public string BlockButtonText => SelectedUser?.IsBlocked == true ? "Разблокировать" : "Заблокировать";` — вычисляемый текст кнопки. Если пользователь выбран и заблокирован (`IsBlocked == true`), предлагаем разблокировать; иначе (активен или никто не выбран) — «Заблокировать». Уведомляется из строки 62.
- **70** — пустая строка.

Свойства `SelectedUserName` и `BlockButtonText` — вычисляемые, поэтому в сеттере `SelectedUser` их имена передаются в `OnPropertyChanged` вручную. О доступности команд (`CanExecute`) заботится `RelayCommand` через `CommandManager.RequerySuggested`; отдельного вызова `CanExecuteChanged` здесь нет.

```csharp
71      public string NewUsername
72      {
73          get => _newUsername;
74          set => SetProperty(ref _newUsername, value);
75      }
76
77      public string NewPassword
78      {
79          get => _newPassword;
80          set => SetProperty(ref _newPassword, value);
81      }
82
83      public string StatusMessage
84      {
85          get => _statusMessage;
86          private set => SetProperty(ref _statusMessage, value);
87      }
88
89      public bool IsStatusError
90      {
91          get => _isStatusError;
92          private set => SetProperty(ref _isStatusError, value);
93      }
94
```

**Строки 71–94. Поля формы, статус и признак ошибки.**
- **71** — `public string NewUsername` — логин нового пользователя; привязан к `TextBox` с `UpdateSourceTrigger=PropertyChanged`.
- **72** — `{` открывает тело свойства.
- **73** — `get => _newUsername;` — чтение поля.
- **74** — `set => SetProperty(ref _newUsername, value);` — запись с уведомлением.
- **75** — `}` закрывает свойство.
- **76** — пустая строка.
- **77** — `public string NewPassword` — пароль, который используется и при создании пользователя, и при сбросе пароля выбранному. В XAML к нему **нет** привязки: `PasswordBox` в `AdminView.xaml` связан с ним через code-behind (`OnPasswordChanged` → `viewModel.NewPassword = PasswordBox.Password`).
- **78** — `{` открывает тело свойства.
- **79** — `get => _newPassword;` — чтение поля.
- **80** — `set => SetProperty(ref _newPassword, value);` — запись с уведомлением. Хотя контрол не привязан, установка свойства из code-behind должна уведомлять; это же позволяет `ClearPassword` обнулить значение.
- **81** — `}` закрывает свойство.
- **82** — пустая строка.
- **83** — `public string StatusMessage` — сообщение о результате операции; показывается внизу правой панели.
- **84** — `{` открывает тело свойства.
- **85** — `get => _statusMessage;` — чтение поля.
- **86** — `private set => SetProperty(ref _statusMessage, value);` — закрытая запись с уведомлением; меняется только в `ShowResult`.
- **87** — `}` закрывает свойство.
- **88** — пустая строка.
- **89** — `public bool IsStatusError` — признак «сообщение об ошибке»; через `DataTrigger` в стиле `StatusTextStyle` (`App.xaml`) делает текст красным при `true`.
- **90** — `{` открывает тело свойства.
- **91** — `get => _isStatusError;` — чтение поля.
- **92** — `private set => SetProperty(ref _isStatusError, value);` — закрытая запись с уведомлением; меняется только в `ShowResult`.
- **93** — `}` закрывает свойство.
- **94** — пустая строка.

```csharp
95      private void LoadUsers()
96      {
97          var selectedUserId = SelectedUser?.Id;
98          _context.ChangeTracker.Clear();
99          Users.Clear();
100          foreach (var user in _context.Users.AsNoTracking()
101                       .OrderByDescending(user => user.IsAdministrator)
102                       .ThenBy(user => user.Username)
103                       .ToList())
104          {
105              Users.Add(user);
106          }
107
108          SelectedUser = Users.FirstOrDefault(user => user.Id == selectedUserId);
109      }
110
```

**Строки 95–110. `LoadUsers` — загрузка и обновление списка.**
- **95** — `private void LoadUsers()` — метод загрузки; вызывается из конструктора, команды «Обновить» и после успешных операций.
- **96** — `{` открывает тело метода.
- **97** — `var selectedUserId = SelectedUser?.Id;` — запоминаем идентификатор выбранного пользователя до перезагрузки. Тип `int?`: `null`, если никто не выбран. После перезагрузки объекты будут новыми, поэтому сохранять нужно именно `Id`, а не ссылку.
- **98** — `_context.ChangeTracker.Clear();` — очищаем трекер изменений EF Core: все отслеживаемые этим контекстом сущности «отцепляются», перестают кэшироваться и не мешают новому чтению. В `LoadUsers` контекст используется только для чтения (см. `AsNoTracking` ниже), а изменения сохраняет сервис; очистка — страховка от устаревших отслеживаемых объектов и следов прошлых ошибок. `Clear()` не сохраняет изменения и не очищает базу.
- **99** — `Users.Clear();` — очищаем коллекцию, привязанную к таблице; `ObservableCollection` уведомляет `DataGrid`, и строки исчезают (в этот момент WPF может сбросить `SelectedItem` в `null`).
- **100** — `foreach (var user in _context.Users.AsNoTracking()` — запрашиваем всех пользователей **без отслеживания**: EF Core не будет помнить эти объекты и не станет отслеживать их изменения, что нам и нужно для списка только для чтения.
- **101** — `.OrderByDescending(user => user.IsAdministrator)` — сначала администраторы: `bool` в SQLite хранится как 0/1, сортировка по убыванию ставит `true` первым. Так встроенный администратор всегда наверху.
- **102** — `.ThenBy(user => user.Username)` — внутри группы — по имени по возрастанию (для строк — лексикографически).
- **103** — `.ToList())` — материализуем запрос в список. `foreach` начинает перебирать результат; `ToList` выполняет запрос целиком до того, как мы начнём менять коллекцию.
- **104** — `{` открывает тело цикла.
- **105** — `Users.Add(user);` — добавляем очередного пользователя в `ObservableCollection`; таблица обновляется по мере добавления.
- **106** — `}` закрывает цикл.
- **107** — пустая строка.
- **108** — `SelectedUser = Users.FirstOrDefault(user => user.Id == selectedUserId);` — восстанавливаем выбор по сохранённому `Id`: находим в новом списке новый экземпляр с тем же идентификатором или получаем `null`, если пользователь исчез. Сеттер уведомит `SelectedUserName` и `BlockButtonText`; если `selectedUserId` был `null`, выбор останется пустым.
- **109** — `}` закрывает метод.
- **110** — пустая строка.

```csharp
111      private void CreateUser()
112      {
113          var result = _userManagementService.CreateUser(NewUsername, NewPassword);
114          ShowResult(result);
115          if (result.Success)
116          {
117              NewUsername = string.Empty;
118              ClearPassword();
119              LoadUsers();
120          }
121      }
122
```

**Строки 111–122. `CreateUser` — создание пользователя.**
- **111** — `private void CreateUser()` — метод команды создания.
- **112** — `{` открывает тело метода.
- **113** — `var result = _userManagementService.CreateUser(NewUsername, NewPassword);` — передаём логин и пароль сервису. Он сам обрежет пробелы, проверит длину и допустимые символы имени, длину пароля, уникальность имени с учётом регистра, сгенерирует соль и хеш, добавит пользователя и сохранит изменения. Возвращается `ServiceResult` с сообщением «Пользователь … создан.» или причиной ошибки.
- **114** — `ShowResult(result);` — выводим сообщение в статус; при ошибке дополнительно показываем модальное окно (см. `ShowResult`).
- **115** — `if (result.Success)` — очистку и перезагрузку делаем только при успехе.
- **116** — `{` открывает ветку успеха.
- **117** — `NewUsername = string.Empty;` — поле логина снова пустое, чтобы можно было вводить следующего пользователя.
- **118** — `ClearPassword();` — очищаем `NewPassword` и просим представление очистить `PasswordBox` событием `PasswordClearRequested`.
- **119** — `LoadUsers();` — перечитываем список: в нём появляется новый пользователь, администраторы по-прежнему сверху. `SelectedUser` после перезагрузки восстанавливается по прежнему `Id` (или остаётся `null`).
- **120** — `}` закрывает ветку успеха.
- **121** — `}` закрывает метод.
- **122** — пустая строка.

При ошибке (например, логин занят или пароль короче 6 символов) введённые значения не очищаются: пользователь видит сообщение и может исправить данные.

```csharp
123      private void ToggleBlock()
124      {
125          if (SelectedUser is null)
126          {
127              _dialogService.ShowError("Выберите пользователя в списке.");
128              return;
129          }
130
131          var result = _userManagementService.SetBlocked(SelectedUser.Id, !SelectedUser.IsBlocked);
132          ShowResult(result);
133          if (result.Success)
134          {
135              LoadUsers();
136          }
137      }
138
```

**Строки 123–138. `ToggleBlock` — блокировка и разблокировка.**
- **123** — `private void ToggleBlock()` — метод команды блокировки.
- **124** — `{` открывает тело метода.
- **125** — `if (SelectedUser is null)` — защитная проверка: без выбранного пользователя операция бессмысленна. Кнопка в этот момент неактивна, но команду могут вызвать программно или состояние доступности могло не успеть пересчитаться.
- **126** — `{` открывает ветку «никто не выбран».
- **127** — `_dialogService.ShowError("Выберите пользователя в списке.");` — показываем модальное предупреждение с этим текстом.
- **128** — `return;` — выходим из метода, ничего не меняя.
- **129** — `}` закрывает ветку.
- **130** — пустая строка.
- **131** — `var result = _userManagementService.SetBlocked(SelectedUser.Id, !SelectedUser.IsBlocked);` — передаём `Id` выбранного пользователя (а не сам объект) и **противоположное** текущему состояние: если пользователь активен (`false`), блокируем (`true`), и наоборот. Почему `Id`: сервис сам загрузит свежую отслеживаемую сущность из своего контекста. Сервис проверит права администратора, запретит блокировать администратора, при блокировке отменит его активные заявки на бирже (`Open` и `PartiallyFilled`), сохранит изменения и вернёт сообщение.
- **132** — `ShowResult(result);` — показываем результат; при ошибке — ещё и диалог.
- **133** — `if (result.Success)` — обновляем список только при успехе.
- **134** — `{` открывает ветку успеха.
- **135** — `LoadUsers();` — перечитываем пользователей: меняется `IsBlocked` (а значит, `StatusName` в таблице), выбирается новый экземпляр того же пользователя по `Id`, и `BlockButtonText` показывает уже противоположное действие.
- **136** — `}` закрывает ветку успеха.
- **137** — `}` закрывает метод.
- **138** — пустая строка.

Почему нельзя просто изменить `SelectedUser.IsBlocked` и ждать, что таблица обновится? Сущность `User` не реализует `INotifyPropertyChanged`, а её свойства `StatusName` и `RoleName` — вычисляемые. Поэтому ViewModel не правит объект «на месте», а после операции перечитывает список из базы, получая новые экземпляры с актуальными значениями. Явной проверки «выбранный — администратор» в этом методе нет: кнопка отключена предикатом, а сервис вернёт ошибку «Встроенного администратора нельзя заблокировать.» даже при прямом вызове.

```csharp
139      private void ResetPassword()
140      {
141          if (SelectedUser is null)
142          {
143              _dialogService.ShowError("Выберите пользователя в списке.");
144              return;
145          }
146
147          var result = _userManagementService.ResetPassword(SelectedUser.Id, NewPassword);
148          ShowResult(result);
149          if (result.Success)
150          {
151              ClearPassword();
152          }
153      }
154
```

**Строки 139–154. `ResetPassword` — сброс пароля выбранного пользователя.**
- **139** — `private void ResetPassword()` — метод команды сброса пароля.
- **140** — `{` открывает тело метода.
- **141** — `if (SelectedUser is null)` — защитная проверка наличия выбранного пользователя.
- **142** — `{` открывает ветку.
- **143** — `_dialogService.ShowError("Выберите пользователя в списке.");` — то же сообщение, что и в блокировке.
- **144** — `return;` — выходим.
- **145** — `}` закрывает ветку.
- **146** — пустая строка.
- **147** — `var result = _userManagementService.ResetPassword(SelectedUser.Id, NewPassword);` — сервис проверяет, что операцию выполняет администратор, что новый пароль удовлетворяет требованиям (6–128 символов), находит пользователя по `Id`, генерирует новые соль и хеш и сохраняет. Сбросить пароль можно и администратору — это не запрещено (в отличие от блокировки/удаления).
- **148** — `ShowResult(result);` — показываем результат.
- **149** — `if (result.Success)` — при успехе очищаем поле пароля.
- **150** — `{` открывает ветку успеха.
- **151** — `ClearPassword();` — обнуляет `NewPassword` и поднимает `PasswordClearRequested`, чтобы `AdminView` очистил `PasswordBox`. Поле `NewUsername` не трогается: оно относится к созданию пользователя. Список не перезагружается: пароль в таблице не отображается, а выбранный пользователь не меняется.
- **152** — `}` закрывает ветку успеха.
- **153** — `}` закрывает метод.
- **154** — пустая строка.

```csharp
155      private void DeleteUser()
156      {
157          if (SelectedUser is null)
158          {
159              _dialogService.ShowError("Выберите пользователя в списке.");
160              return;
161          }
162
163          if (SelectedUser.IsAdministrator)
164          {
165              _dialogService.ShowError("Встроенного администратора нельзя удалить.");
166              return;
167          }
168
169          if (!_dialogService.Confirm($"Удалить пользователя {SelectedUser.Username}?", "Удаление пользователя"))
170          {
171              return;
172          }
173
174          var result = _userManagementService.DeleteUser(SelectedUser.Id);
175          ShowResult(result);
176          if (result.Success)
177          {
178              SelectedUser = null;
179              LoadUsers();
180          }
181      }
182
```

**Строки 155–182. `DeleteUser` — удаление пользователя с подтверждением.**
- **155** — `private void DeleteUser()` — метод команды удаления.
- **156** — `{` открывает тело метода.
- **157** — `if (SelectedUser is null)` — первая защитная проверка: должен быть выбор.
- **158** — `{` открывает ветку.
- **159** — `_dialogService.ShowError("Выберите пользователя в списке.");` — сообщение пользователю.
- **160** — `return;` — выходим.
- **161** — `}` закрывает ветку.
- **162** — пустая строка.
- **163** — `if (SelectedUser.IsAdministrator)` — вторая проверка: встроенного администратора удалять нельзя. Она дублирует предикат команды, но нужна для случая вызова метода в обход недоступной кнопки. Сервис также проверяет это самостоятельно.
- **164** — `{` открывает ветку.
- **165** — `_dialogService.ShowError("Встроенного администратора нельзя удалить.");` — понятное объяснение, почему операция не выполнена.
- **166** — `return;` — выходим.
- **167** — `}` закрывает ветку.
- **168** — пустая строка.
- **169** — `if (!_dialogService.Confirm($"Удалить пользователя {SelectedUser.Username}?", "Удаление пользователя"))` — спрашиваем подтверждение. `Confirm` показывает окно с кнопками «Да/Нет» и возвращает `true` только при «Да»; заголовок окна — «Удаление пользователя». Имя пользователя подставляется в вопрос, чтобы администратор понимал, кого удаляет. Восклицательный знак инвертирует результат: если пользователь нажал «Нет» или закрыл окно, условие истинно.
- **170** — `{` открывает ветку отказа.
- **171** — `return;` — ничего не удаляем.
- **172** — `}` закрывает ветку отказа.
- **173** — пустая строка.
- **174** — `var result = _userManagementService.DeleteUser(SelectedUser.Id);` — сервис проверяет права, находит пользователя, запрещает удалять администратора и пользователей, у которых есть операции или заявки (чтобы не потерять историю; для таких пользователей предлагается блокировка), затем удаляет и сохраняет. Возвращает `ServiceResult` с сообщением об успехе или причиной отказа.
- **175** — `ShowResult(result);` — выводим сообщение в статус; при ошибке — модальное окно.
- **176** — `if (result.Success)` — успешное удаление.
- **177** — `{` открывает ветку успеха.
- **178** — `SelectedUser = null;` — снимаем выбор до перезагрузки. Это гарантирует, что `LoadUsers` не будет пытаться восстановить удалённую строку, а правая панель сразу покажет «Пользователь не выбран» и неактивные команды. Даже без этой строки `FirstOrDefault` не нашёл бы удалённого пользователя, но явный сброс делает намерение понятнее и сразу обновляет зависимые подписи.
- **179** — `LoadUsers();` — перечитываем список уже без удалённого пользователя.
- **180** — `}` закрывает ветку успеха.
- **181** — `}` закрывает метод.
- **182** — пустая строка.

Обратите внимание: при отказе от подтверждения (строка 171) никакие поля не очищаются и список не перечитывается — операция просто отменяется. При ошибке сервиса (например, у пользователя есть операции) `ShowResult` покажет сообщение в статусе и в модальном окне, а список останется прежним.

```csharp
183      private void ShowResult(ServiceResult result)
184      {
185          StatusMessage = result.Message;
186          IsStatusError = !result.Success;
187          if (!result.Success)
188          {
189              _dialogService.ShowError(result.Message);
190          }
191      }
192
193      private void ClearPassword()
194      {
195          NewPassword = string.Empty;
196          PasswordClearRequested?.Invoke(this, EventArgs.Empty);
197      }
198
```

**Строки 183–198. `ShowResult` и `ClearPassword`.**
- **183** — `private void ShowResult(ServiceResult result)` — общий помощник для вывода результата любой операции. `ServiceResult` — запись с двумя свойствами: `Success` (`bool`) и `Message` (`string`).
- **184** — `{` открывает тело метода.
- **185** — `StatusMessage = result.Message;` — сохраняем текст в статус; он остаётся на экране, чтобы администратор мог перечитать результат.
- **186** — `IsStatusError = !result.Success;` — при ошибке текст станет красным, при успехе — цветом акцента. Присваивается на каждом вызове, поэтому цвет не «залипает».
- **187** — `if (!result.Success)` — если операция не удалась, дополнительно привлекаем внимание модальным окном.
- **188** — `{` открывает ветку ошибки.
- **189** — `_dialogService.ShowError(result.Message);` — показываем сообщение в окне с предупреждением (заголовок «Проверьте данные» задан в `DialogService`). На успехе модального окна нет.
- **190** — `}` закрывает ветку.
- **191** — `}` закрывает метод.
- **192** — пустая строка.
- **193** — `private void ClearPassword()` — помощник очистки поля пароля; вызывается после успешного создания пользователя (строка 118) и успешного сброса пароля (строка 151).
- **194** — `{` открывает тело метода.
- **195** — `NewPassword = string.Empty;` — обнуляем пароль в ViewModel.
- **196** — `PasswordClearRequested?.Invoke(this, EventArgs.Empty);` — просим `AdminView` очистить `PasswordBox`; без события свойства опустели бы, а звёздочки в поле остались. Как и в форме входа, `PasswordBox.Clear()` вызовет `PasswordChanged` → `NewPassword = ""`; повторное присваивание не изменит значение, и рекурсии не будет.
- **197** — `}` закрывает метод.
- **198** — пустая строка.

```csharp
199      public override void Dispose()
200      {
201          _context.Dispose();
202          base.Dispose();
203      }
204  }
```

**Строки 199–204. `Dispose` — освобождение контекста.**
- **199** — `public override void Dispose()` — переопределение метода базового класса; вызывается из `MainViewModel.Navigate` при уходе с вкладки «Пользователи» (а также при выходе из системы/закрытии приложения).
- **200** — `{` открывает тело метода.
- **201** — `_context.Dispose();` — освобождаем `InvestmentDbContext` этой ViewModel и связанные с ним ресурсы. При следующем заходе на вкладку будет создана новая ViewModel с новым контекстом.
- **202** — `base.Dispose();` — вызываем базовую реализацию (`GC.SuppressFinalize`).
- **203** — `}` закрывает метод.
- **204** — `}` закрывает класс.

### Тонкие места

- **Два контекста.** В `App.xaml.cs` `InvestmentDbContext` зарегистрирован как transient, а `UserManagementService` тоже transient. Поэтому при создании `AdminViewModel` контейнер передаёт ей **один** экземпляр контекста (для чтения списка), а сервис получает **свой** экземпляр (для изменения пользователей). `ChangeTracker.Clear()` в `LoadUsers` очищает трекер только контекста ViewModel; сервисный контекст он не затрагивает. Свежесть списка обеспечивается тем, что сервис сохраняет изменения в ту же SQLite-базу, а `LoadUsers` заново читает её (`AsNoTracking` + `ToList`). `Dispose` этой ViewModel освобождает только её собственный контекст; контекст сервиса освободит DI-контейнер при выходе из приложения. При каждом новом заходе на вкладку создаётся новый сервис со своим контекстом, поэтому такие контексты живут до закрытия приложения — для учебного проекта это допустимо, но является особенностью текущей регистрации.
- **Обновление доступности кнопок.** Предикаты `CanExecute` перепроверяются через `CommandManager.RequerySuggested`. После выбора строки пользователем WPF обычно сам инициирует перепроверку; если же `SelectedUser` меняется программно (например, при восстановлении выбора в `LoadUsers`), кнопка может остаться в прежнем визуальном состоянии до следующего ввода. На корректность это не влияет: методы проверяют `SelectedUser` на `null`, а сервис — права и ограничения.
- **Асимметрия проверок.** В `ToggleBlock` нет явной проверки «выбранный — администратор»: её роль выполняют предикат команды и сервис. В `DeleteUser` такая проверка продублирована в самом методе, чтобы показать понятное сообщение даже при вызове в обход кнопки. Полагаться только на неактивную кнопку в WPF нельзя — команду можно вызвать из кода.
- **Одно поле пароля на две операции.** `NewPassword` используется и при создании, и при сбросе пароля. После успешного создания очищаются и логин, и пароль; после успешного сброса — только пароль. `NewUsername`, если администратор что-то в него вводил, остаётся; это не ошибка, но может удивить. Подсказка в `AdminView` так и говорит: «Для сброса введите новый пароль в поле выше».
- **`LoadUsers` без обработки ошибок.** Если чтение из базы неожиданно упадёт, исключение выйдет наружу: `try/catch` здесь нет (в отличие от операций сервиса и сохранения актива). Для локальной SQLite, которая создаётся и мигрирует при старте, это редкий сценарий, но как ограничение его стоит знать.
- **Сброс пароля не перезагружает список.** Пароль в таблице не показывается, поэтому `LoadUsers` после сброса не нужен. Если бы в таблицу добавили столбец «когда изменён пароль», его пришлось бы обновлять.
- **Пароль в памяти.** `NewPassword` — обычная строка; после успешной операции свойство и контрол очищаются, но гарантировать затирание памяти .NET нельзя. Это стандартное ограничение учебного WPF-приложения.
- **Проверки прав — в сервисе.** Видимость вкладки, предикаты команд и даже проверки в методах ViewModel — удобство и ранняя обратная связь. Настоящая защита — `IsAdministrator()` в каждом методе `UserManagementService`, который возвращает ошибку, если операцию пытается выполнить обычный пользователь.

### Что спросят на защите

1. **Как защищён раздел управления пользователями?** — Вкладка скрыта для не-администратора (`IsAdministrator` в `MainWindow.xaml`), команда открытия проверяет `IsAdministrator`, кнопки блокировки/удаления отключены для администратора, а каждый метод `UserManagementService` дополнительно проверяет роль по `UserSession`. То есть защита не только в интерфейсе.
2. **Зачем `ObservableCollection<User>` и `_context.ChangeTracker.Clear()` в `LoadUsers`?** — `ObservableCollection` уведомляет `DataGrid` о добавлении/удалении строк и об изменении `Count`. `ChangeTracker.Clear()` отцепляет отслеживаемые сущности от контекста, чтобы список читался заново без старых объектов; сам запрос идёт с `AsNoTracking()` и заново обращается к базе.
3. **Почему после блокировки и удаления вызывается `LoadUsers`, а после сброса пароля — нет?** — После блокировки меняется отображаемый статус и текст кнопки, после удаления — состав списка; `User` не уведомляет об изменениях свойств, поэтому список перечитывается и выбор восстанавливается по `Id`. Пароль в таблице не отображается, поэтому после сброса список не меняется.
4. **Как работают предикаты `CanExecute` у кнопок?** — В `RelayCommand` передан `Func<bool>`: для блокировки и удаления — «выбран пользователь и это не администратор», для сброса пароля — «кто-то выбран». WPF опрашивает предикат при перепроверке команд (`CommandManager.RequerySuggested`) и отключает кнопку; методы дополнительно проверяют `SelectedUser` на `null`.
5. **Что происходит при удалении: какова последовательность проверок?** — Проверка выбора → запрет удаления администратора → диалог подтверждения (`Confirm`; при «Нет» выход) → `_userManagementService.DeleteUser(Id)` (там проверяются права, администратор и связанные операции/заявки) → `ShowResult` → при успехе `SelectedUser = null` и `LoadUsers()`.
6. **Зачем событие `PasswordClearRequested` и как пароль попадает в `NewPassword`?** — `PasswordBox` не поддерживает привязку, поэтому code-behind `AdminView` при `PasswordChanged` присваивает `viewModel.NewPassword`, а по событию вызывает `PasswordBox.Clear()`. После успешного создания/сброса `ClearPassword` обнуляет свойство и поднимает событие.

## `InvestmentPortfolio/ViewModels/AssetsViewModel.cs`

**Строк: 244.**

### Назначение и роль

`AssetsViewModel` обслуживает вкладку «Активы»: показывает справочник активов в таблице и позволяет создавать, изменять и удалять их через форму справа. Она хранит выбранный актив, выбранный тип, текст полей формы и сообщение об успехе, а также три команды: сохранить, начать новый актив и удалить. В отличие от `AdminViewModel`, здесь ViewModel работает с `InvestmentDbContext` напрямую и сама содержит проверки ввода и проверку дубликата тикера; бизнес-логики помимо этого у справочника нет. Выбор строки в таблице автоматически заполняет форму (`FillForm`), а кнопка «Новый актив» очищает её (`ClearForm`). Ошибки ввода и сохранения показываются через `IDialogService`.

### Построчный разбор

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
11  public class AssetsViewModel : ViewModelBase
12  {
13      private readonly InvestmentDbContext _context;
14      private readonly IDialogService _dialogService;
15      private Asset? _selectedAsset;
16      private AssetTypeItem _selectedAssetType;
17      private string _ticker = string.Empty;
18      private string _name = string.Empty;
19      private string _currency = "RUB";
20      private string _currentPriceText = "0";
21      private string _statusMessage = string.Empty;
22
```

**Строки 1–22. Подключения, класс и поля.**
- **1** — `using System.Collections.ObjectModel;` — для `ObservableCollection<Asset>`.
- **2** — `using System.Windows.Input;` — для `ICommand`.
- **3** — `using InvestmentPortfolio.Commands;` — для `RelayCommand`.
- **4** — `using InvestmentPortfolio.Data;` — для `InvestmentDbContext`.
- **5** — `using InvestmentPortfolio.Models;` — для `Asset`, перечисления `AssetType` и элемента списка `AssetTypeItem`.
- **6** — `using InvestmentPortfolio.Services;` — для `IDialogService` и `DecimalInput` (разбор цены).
- **7** — `using Microsoft.EntityFrameworkCore;` — для `AsNoTracking()`, `ChangeTracker` и `DbUpdateException`; без него расширения EF Core не будут видны.
- **8** — пустая строка.
- **9** — файловое пространство имён `InvestmentPortfolio.ViewModels`.
- **10** — пустая строка.
- **11** — `public class AssetsViewModel : ViewModelBase` — наследник базового класса.
- **12** — `{` открывает тело класса.
- **13** — `private readonly InvestmentDbContext _context;` — контекст базы данных; приходит из DI и освобождается в `Dispose`. Через него ViewModel читает, добавляет, изменяет и удаляет активы.
- **14** — `private readonly IDialogService _dialogService;` — сервис диалогов: ошибки ввода и подтверждение удаления.
- **15** — `private Asset? _selectedAsset;` — выбранный в таблице актив; `null` означает режим «новый актив». Это ключевое поле: по нему `SaveAsset` решает, создавать запись или обновлять.
- **16** — `private AssetTypeItem _selectedAssetType;` — выбранный в `ComboBox` тип актива; инициализируется в конструкторе (строка 30), поэтому у поля нет значения по умолчанию при объявлении.
- **17** — `private string _ticker = string.Empty;` — текст поля «Тикер».
- **18** — `private string _name = string.Empty;` — текст поля «Название».
- **19** — `private string _currency = "RUB";` — код валюты; для нового актива по умолчанию «RUB».
- **20** — `private string _currentPriceText = "0";` — текущая цена в виде строки; по умолчанию «0». Строка, а не `decimal`, потому что пользователь может ввести что угодно, и это надо сначала проверить.
- **21** — `private string _statusMessage = string.Empty;` — сообщение об успешном сохранении или удалении; ошибки показываются диалогами, а не здесь.
- **22** — пустая строка перед конструктором.

```csharp
23      public AssetsViewModel(InvestmentDbContext context, IDialogService dialogService)
24      {
25          _context = context;
26          _dialogService = dialogService;
27          AssetTypes = Enum.GetValues<AssetType>()
28              .Select(type => new AssetTypeItem(type, type.ToDisplayName()))
29              .ToList();
30          _selectedAssetType = AssetTypes[0];
31
32          SaveAssetCommand = new RelayCommand(SaveAsset);
33          NewAssetCommand = new RelayCommand(ClearForm);
34          DeleteAssetCommand = new RelayCommand(DeleteAsset, () => SelectedAsset is not null);
35
36          LoadAssets();
37      }
38
```

**Строки 23–38. Конструктор: список типов, команды, загрузка активов.**
- **23** — `public AssetsViewModel(InvestmentDbContext context, IDialogService dialogService)` — DI передаёт контекст и сервис диалогов.
- **24** — `{` открывает тело конструктора.
- **25** — `_context = context;` — сохраняем контекст.
- **26** — `_dialogService = dialogService;` — сохраняем сервис диалогов.
- **27** — `AssetTypes = Enum.GetValues<AssetType>()` — получаем все значения перечисления `AssetType` (`Stock`, `Bond`, `Fund`, `Currency`, `Cryptocurrency`, `Other`). Обобщённый `Enum.GetValues<T>()` возвращает массив значений.
- **28** — `.Select(type => new AssetTypeItem(type, type.ToDisplayName()))` — для каждого значения создаём элемент списка: в `Value` кладём само значение перечисления, в `Name` — русское название, которое возвращает метод-расширение `ToDisplayName()` из `AssetType.cs` («Акция», «Облигация», …). `AssetTypeItem` — запись (`record`) с переопределённым `ToString()`, который возвращает `Name`, поэтому `ComboBox` может показывать русские названия, а хранить значение перечисления.
- **29** — `.ToList();` — материализуем результат в список и сохраняем в свойство `AssetTypes` (тип `IReadOnlyList<AssetTypeItem>`). Список создаётся один раз и дальше не меняется.
- **30** — `_selectedAssetType = AssetTypes[0];` — по умолчанию выбран первый тип — `Stock`, то есть «Акция». Присваиваем полю напрямую, а не через свойство: уведомлять некого, привязки ещё не созданы.
- **31** — пустая строка.
- **32** — `SaveAssetCommand = new RelayCommand(SaveAsset);` — команда «Сохранить»; всегда доступна, проверки — внутри `SaveAsset`.
- **33** — `NewAssetCommand = new RelayCommand(ClearForm);` — команда «Новый актив»: очищает форму и снимает выбор, переводя её в режим создания.
- **34** — `DeleteAssetCommand = new RelayCommand(DeleteAsset, () => SelectedAsset is not null);` — команда «Удалить»: доступна, только когда в таблице выбрана строка. Предикат читает `SelectedAsset` при каждой проверке; `RelayCommand` перепроверяет его через `CommandManager.RequerySuggested`.
- **35** — пустая строка.
- **36** — `LoadAssets();` — загружаем активы из базы, чтобы таблица была заполнена при открытии вкладки.
- **37** — `}` закрывает конструктор.
- **38** — пустая строка.

```csharp
39      public override string Title => "Активы";
40
41      public ObservableCollection<Asset> Assets { get; } = [];
42
43      public IReadOnlyList<AssetTypeItem> AssetTypes { get; }
44
45      public ICommand SaveAssetCommand { get; }
46
47      public ICommand NewAssetCommand { get; }
48
49      public ICommand DeleteAssetCommand { get; }
50
```

**Строки 39–50. Заголовок, коллекции и команды.**
- **39** — `public override string Title => "Активы";` — заголовок экрана для `MainWindow.xaml`.
- **40** — пустая строка.
- **41** — `public ObservableCollection<Asset> Assets { get; } = [];` — коллекция активов для `DataGrid` (`ItemsSource="{Binding Assets}"`); `= []` создаёт пустую коллекцию. Свойство только для чтения: коллекцию очищают и наполняют через `Add`, а `ObservableCollection` уведомляет таблицу и привязку `Assets.Count` в заголовке.
- **42** — пустая строка.
- **43** — `public IReadOnlyList<AssetTypeItem> AssetTypes { get; }` — неизменяемый снаружи список типов для `ComboBox`; заполняется один раз в конструкторе. `IReadOnlyList` не даёт коду представления случайно изменить список.
- **44** — пустая строка.
- **45** — `public ICommand SaveAssetCommand { get; }` — команда кнопки «Сохранить».
- **46** — пустая строка.
- **47** — `public ICommand NewAssetCommand { get; }` — команда кнопки «Новый актив».
- **48** — пустая строка.
- **49** — `public ICommand DeleteAssetCommand { get; }` — команда кнопки «Удалить».
- **50** — пустая строка.

```csharp
51      public Asset? SelectedAsset
52      {
53          get => _selectedAsset;
54          set
55          {
56              if (SetProperty(ref _selectedAsset, value))
57              {
58                  FillForm(value);
59              }
60          }
61      }
62
63      public AssetTypeItem SelectedAssetType
64      {
65          get => _selectedAssetType;
66          set => SetProperty(ref _selectedAssetType, value);
67      }
68
```

**Строки 51–68. Выбор актива и типа.**
- **51** — `public Asset? SelectedAsset` — выбранная строка; привязано к `SelectedItem` таблицы.
- **52** — `{` открывает тело свойства.
- **53** — `get => _selectedAsset;` — чтение поля.
- **54** — `set` — открытый сеттер: выбор в таблице записывается сюда.
- **55** — `{` открывает тело сеттера.
- **56** — `if (SetProperty(ref _selectedAsset, value))` — записываем новое значение и проверяем, изменилось ли оно. Если пользователь щёлкнул по той же строке, `FillForm` повторно не вызывается.
- **57** — `{` открывает ветку «выбор изменился».
- **58** — `FillForm(value);` — заполняем форму данными выбранного актива. Это связка «выбрал строку → увидел её в форме для редактирования». Если `value` равен `null` (выбор снят), `FillForm` сразу выйдет и поля не тронет.
- **59** — `}` закрывает ветку `if`.
- **60** — `}` закрывает сеттер.
- **61** — `}` закрывает свойство.
- **62** — пустая строка.
- **63** — `public AssetTypeItem SelectedAssetType` — выбранный тип актива для `ComboBox` (`SelectedItem="{Binding SelectedAssetType}"`, `ItemsSource="{Binding AssetTypes}"`).
- **64** — `{` открывает тело свойства.
- **65** — `get => _selectedAssetType;` — чтение поля.
- **66** — `set => SetProperty(ref _selectedAssetType, value);` — запись с уведомлением. Пользователь может выбрать тип в выпадающем списке; при сохранении значение берётся из этого свойства (`SelectedAssetType.Value`). `FillForm` тоже устанавливает его из выбранного актива.
- **67** — `}` закрывает свойство.
- **68** — пустая строка.

```csharp
69      public string Ticker
70      {
71          get => _ticker;
72          set => SetProperty(ref _ticker, value);
73      }
74
75      public string Name
76      {
77          get => _name;
78          set => SetProperty(ref _name, value);
79      }
80
81      public string Currency
82      {
83          get => _currency;
84          set => SetProperty(ref _currency, value);
85      }
86
87      public string CurrentPriceText
88      {
89          get => _currentPriceText;
90          set => SetProperty(ref _currentPriceText, value);
91      }
92
93      public string StatusMessage
94      {
95          get => _statusMessage;
96          private set => SetProperty(ref _statusMessage, value);
97      }
98
```

**Строки 69–98. Поля формы и статус.**
- **69** — `public string Ticker` — тикер; привязан к `TextBox` с `UpdateSourceTrigger=PropertyChanged` и `MaxLength="20"`.
- **70** — `{` открывает тело свойства.
- **71** — `get => _ticker;` — чтение поля.
- **72** — `set => SetProperty(ref _ticker, value);` — запись с уведомлением; имя свойства подставит компилятор.
- **73** — `}` закрывает свойство.
- **74** — пустая строка.
- **75** — `public string Name` — название актива; `TextBox` с `MaxLength="150"`.
- **76** — `{` открывает тело свойства.
- **77** — `get => _name;` — чтение поля.
- **78** — `set => SetProperty(ref _name, value);` — запись с уведомлением.
- **79** — `}` закрывает свойство.
- **80** — пустая строка.
- **81** — `public string Currency` — код валюты; `TextBox` с `MaxLength="3"`.
- **82** — `{` открывает тело свойства.
- **83** — `get => _currency;` — чтение поля.
- **84** — `set => SetProperty(ref _currency, value);` — запись с уведомлением.
- **85** — `}` закрывает свойство.
- **86** — пустая строка.
- **87** — `public string CurrentPriceText` — текущая цена в виде текста; `TextBox` без `MaxLength`, потому что длину и формат проверяет `DecimalInput` при сохранении.
- **88** — `{` открывает тело свойства.
- **89** — `get => _currentPriceText;` — чтение поля.
- **90** — `set => SetProperty(ref _currentPriceText, value);` — запись с уведомлением.
- **91** — `}` закрывает свойство.
- **92** — пустая строка.
- **93** — `public string StatusMessage` — сообщение об успехе («Актив … сохранён.» / «Актив … удалён.»); ошибки ввода и сохранения показываются модальными диалогами и в это свойство не пишутся.
- **94** — `{` открывает тело свойства.
- **95** — `get => _statusMessage;` — чтение поля.
- **96** — `private set => SetProperty(ref _statusMessage, value);` — закрытая запись с уведомлением; меняется только из `SaveAsset`, `DeleteAsset` и `ClearForm`. В `AssetsView` текст привязан к `TextBlock` цвета акцента.
- **97** — `}` закрывает свойство.
- **98** — пустая строка.

Ограничения `MaxLength` в XAML (20, 150, 3) не заменяют проверки в `SaveAsset`: текст можно изменить и программно, а правила должны соблюдаться при любом способе сохранения. Поэтому в методе они продублированы.

```csharp
99      private void LoadAssets()
100      {
101          _context.ChangeTracker.Clear();
102          Assets.Clear();
103          foreach (var asset in _context.Assets.AsNoTracking().OrderBy(asset => asset.Ticker).ToList())
104          {
105              Assets.Add(asset);
106          }
107      }
108
```

**Строки 99–108. `LoadAssets` — чтение списка из базы.**
- **99** — `private void LoadAssets()` — метод загрузки; вызывается из конструктора, после успешного сохранения и после удаления.
- **100** — `{` открывает тело метода.
- **101** — `_context.ChangeTracker.Clear();` — отцепляем от контекста все отслеживаемые сущности. Например, после `SaveChanges` сохранённый актив отслеживается; очистка позволяет перечитать список заново и получить свежие объекты, не смешивая их со старыми.
- **102** — `Assets.Clear();` — очищаем коллекцию, привязанную к таблице. `ObservableCollection` уведомляет `DataGrid`; WPF при этом сбрасывает `SelectedItem`, и `SelectedAsset` через привязку становится `null`. Сеттер вызовет `FillForm(null)`, который сразу вернётся, поэтому текст в полях не стирается.
- **103** — `foreach (var asset in _context.Assets.AsNoTracking().OrderBy(asset => asset.Ticker).ToList())` — читаем все активы **без отслеживания** (`AsNoTracking`), сортируем по тикеру по возрастанию и материализуем в список через `ToList()`. Сортировка по тикеру делает таблицу предсказуемой; тикеры хранятся в верхнем регистре, поэтому порядок алфавитный. `ToList()` выполняет запрос до начала изменения коллекции.
- **104** — `{` открывает тело цикла.
- **105** — `Assets.Add(asset);` — добавляем очередной актив в `ObservableCollection`; таблица обновляется. После загрузки объекты в списке — отсоединённые (detached) копии, которые не отслеживаются контекстом.
- **106** — `}` закрывает цикл.
- **107** — `}` закрывает метод.
- **108** — пустая строка.

`LoadAssets` сама по себе не восстанавливает выбор: после очистки коллекции `SelectedAsset` становится `null`, и форма остаётся с прежним текстом (если только вызывающий код не выставит выбор заново). После успешного сохранения это делается явно (строка 168), а после удаления форма очищается через `ClearForm`.

```csharp
109      private void SaveAsset()
110      {
111          var ticker = Ticker.Trim().ToUpperInvariant();
112          var name = Name.Trim();
113          var currency = Currency.Trim().ToUpperInvariant();
114
115          if (string.IsNullOrWhiteSpace(ticker) || string.IsNullOrWhiteSpace(name))
116          {
117              _dialogService.ShowError("Укажите тикер и название актива.");
118              return;
119          }
120
121          if (ticker.Length > 20 || name.Length > 150)
122          {
123              _dialogService.ShowError("Тикер не должен превышать 20 символов, название — 150 символов.");
124              return;
125          }
126
127          if (currency.Length != 3 || !currency.All(char.IsAsciiLetter))
128          {
129              _dialogService.ShowError("Код валюты должен состоять из трёх букв, например RUB или USD.");
130              return;
131          }
132
133          if (!DecimalInput.TryParseNonNegative(CurrentPriceText, out var currentPrice))
134          {
135              _dialogService.ShowError(
136                  "Текущая цена должна быть неотрицательным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");
137              return;
138          }
139
140          var selectedId = SelectedAsset?.Id ?? 0;
141          if (_context.Assets.AsNoTracking().Any(asset => asset.Ticker == ticker && asset.Id != selectedId))
142          {
143              _dialogService.ShowError($"Актив с тикером {ticker} уже существует.");
144              return;
145          }
146
```

**Строки 109–146. `SaveAsset`: нормализация и проверки.**
- **109** — `private void SaveAsset()` — метод команды «Сохранить». Сначала проверяет ввод, затем создаёт или обновляет запись.
- **110** — `{` открывает тело метода.
- **111** — `var ticker = Ticker.Trim().ToUpperInvariant();` — берём тикер из формы, обрезаем пробелы по краям и переводим в верхний регистр **инвариантно к культуре** (`ToUpperInvariant`, а не `ToUpper`, чтобы турецкая `i` и подобные случаи не давали сюрпризов). В базу и в сравнения попадает уже нормализованный тикер: `" aapl "` превращается в `"AAPL"`.
- **112** — `var name = Name.Trim();` — название обрезаем, но регистр сохраняем: это отображаемое человеком значение, а не идентификатор.
- **113** — `var currency = Currency.Trim().ToUpperInvariant();` — код валюты тоже нормализуем: `" usd "` станет `"USD"`, чтобы `RUB` и `rub` не считались разными кодами.
- **114** — пустая строка.
- **115** — `if (string.IsNullOrWhiteSpace(ticker) || string.IsNullOrWhiteSpace(name))` — проверяем, что и тикер, и название не пусты и не состоят из одних пробелов. `IsNullOrWhiteSpace` учитывает `null`, пустую строку и пробельные символы; после `Trim` это то же, что проверка на пустоту, но безопаснее.
- **116** — `{` открывает ветку ошибки.
- **117** — `_dialogService.ShowError("Укажите тикер и название актива.");` — показываем модальное сообщение с этим текстом.
- **118** — `return;` — прерываем сохранение, ничего не записывая в базу.
- **119** — `}` закрывает ветку.
- **120** — пустая строка.
- **121** — `if (ticker.Length > 20 || name.Length > 150)` — проверяем максимальные длины **после** обрезки: тикер — не более 20 символов, название — не более 150. Это совпадает с ограничениями колонок в `InvestmentDbContext` (`HasMaxLength(20)`, `HasMaxLength(150)`).
- **122** — `{` открывает ветку.
- **123** — `_dialogService.ShowError("Тикер не должен превышать 20 символов, название — 150 символов.");` — сообщение с обоими лимитами.
- **124** — `return;` — прерываем.
- **125** — `}` закрывает ветку.
- **126** — пустая строка.
- **127** — `if (currency.Length != 3 || !currency.All(char.IsAsciiLetter))` — код валюты должен состоять ровно из трёх символов, и каждый символ должен быть латинской буквой (`char.IsAsciiLetter`, проверка `A–Z`/`a–z`). Цифры, кириллица или два/четыре символа не подходят; после нормализации все буквы заглавные. Код не сверяется со списком реальных валют — принимается любая комбинация из трёх латинских букв.
- **128** — `{` открывает ветку.
- **129** — `_dialogService.ShowError("Код валюты должен состоять из трёх букв, например RUB или USD.");` — поясняем правило с примерами.
- **130** — `return;` — прерываем.
- **131** — `}` закрывает ветку.
- **132** — пустая строка.
- **133** — `if (!DecimalInput.TryParseNonNegative(CurrentPriceText, out var currentPrice))` — разбираем цену из строки. `DecimalInput` (`Services\DecimalInput.cs`) убирает обычные и неразрывные пробелы, пробует разобрать число в формате ru-RU (запятая) и в инвариантном (точка). `TryParseNonNegative` возвращает `false`, если это не число, если оно отрицательное, если превышает `MaxAmount` (999 999 999 999,999999) или если после разделителя (запятой или точки) больше 6 знаков (`decimal.Round(value, 6) != value`). Ноль допустим. При успехе в `out var currentPrice` оказывается `decimal` — уже готовое число, а не строка.
- **134** — `{` открывает ветку ошибки.
- **135** — `_dialogService.ShowError(` — начало вызова; строка сообщения не помещается в одну строку исходника.
- **136** — `"Текущая цена должна быть неотрицательным числом не более чем с 6 знаками после запятой и в допустимом диапазоне.");` — текст ошибки: неотрицательное число, до 6 знаков после запятой, в допустимом диапазоне. Слова «в допустимом диапазоне» — это как раз ограничение `DecimalInput.MaxAmount`.
- **137** — `return;` — прерываем.
- **138** — `}` закрывает ветку.
- **139** — пустая строка.
- **140** — `var selectedId = SelectedAsset?.Id ?? 0;` — определяем, редактируем ли мы выбранный актив. Если строка выбрана, берём её `Id`; если нет — `0`. В этом проекте идентификаторы начинаются с 1, поэтому `0` — безопасный признак «нового актива». Это и есть развилка «создание или редактирование».
- **141** — `if (_context.Assets.AsNoTracking().Any(asset => asset.Ticker == ticker && asset.Id != selectedId))` — проверяем дубликат тикера: есть ли в базе актив с таким же (уже нормализованным) тикером, кроме самого редактируемого. `asset.Id != selectedId` как раз исключает текущий актив: иначе при редактировании без смены тикера он всегда «конфликтовал» бы сам с собой. `AsNoTracking()` — только проверка существования, отслеживать строки не нужно; `Any` превращается в SQL-запрос `EXISTS`.
- **142** — `{` открывает ветку дубликата.
- **143** — `_dialogService.ShowError($"Актив с тикером {ticker} уже существует.");` — сообщение с нормализованным тикером. Интерполяция `$"..."` подставляет значение переменной.
- **144** — `return;` — прерываем до записи.
- **145** — `}` закрывает ветку.
- **146** — пустая строка.

Проверка дубликата здесь «дружелюбная»: она выдаёт понятное сообщение до попытки сохранения. Окончательная защита — уникальный индекс по `Ticker` в базе (`InvestmentDbContext`, `HasIndex(asset => asset.Ticker).IsUnique()`). Если параллельно с этим кто-то ещё вставит такой же тикер (например, второй экземпляр приложения), проверка `Any` этого не заметит, но `SaveChanges` получит ошибку ограничения, и её поймает `catch (DbUpdateException)` ниже.

```csharp
147          Asset asset;
148          if (selectedId == 0)
149          {
150              asset = new Asset();
151              _context.Assets.Add(asset);
152          }
153          else
154          {
155              asset = _context.Assets.Single(item => item.Id == selectedId);
156          }
157
158          asset.Ticker = ticker;
159          asset.Name = name;
160          asset.Type = SelectedAssetType.Value;
161          asset.Currency = currency;
162          asset.CurrentPrice = currentPrice;
163
164          try
165          {
166              _context.SaveChanges();
167              LoadAssets();
168              SelectedAsset = Assets.Single(item => item.Id == asset.Id);
169              StatusMessage = $"Актив {asset.Ticker} сохранён.";
170          }
171          catch (DbUpdateException)
172          {
173              _context.ChangeTracker.Clear();
174              _dialogService.ShowError("Не удалось сохранить актив. Проверьте введённые данные.");
175          }
176      }
177
```

**Строки 147–177. `SaveAsset`: создание или изменение и сохранение.**
- **147** — `Asset asset;` — объявляем переменную, в которую попадёт либо новый, либо изменяемый актив. Объявление без инициализации допустимо, потому что обе ветви `if/else` ниже присваивают значение.
- **148** — `if (selectedId == 0)` — если выбранного актива нет, это создание нового.
- **149** — `{` открывает ветку создания.
- **150** — `asset = new Asset();` — создаём новый объект-сущность; `Id` пока 0, свойства по умолчанию.
- **151** — `_context.Assets.Add(asset);` — добавляем сущность в `DbSet` и просим EF Core отслеживать её как новую. При `SaveChanges` она будет вставлена (`INSERT`), а после сохранения EF Core подставит сгенерированный `Id`.
- **152** — `}` закрывает ветку создания.
- **153** — `else` — иначе редактируем существующий.
- **154** — `{` открывает ветку редактирования.
- **155** — `asset = _context.Assets.Single(item => item.Id == selectedId);` — загружаем из базы **отслеживаемый** экземпляр актива по `Id`. Почему не изменять `SelectedAsset` напрямую? Объект в списке загружен с `AsNoTracking`, то есть отсоединён; сохранять изменения нужно у отслеживаемой сущности. `Single` ожидает ровно одну строку и выбрасывает исключение, если её нет (например, актив удалили в другом окне между загрузкой списка и сохранением — этот случай здесь не перехватывается).
- **156** — `}` закрывает ветку редактирования.
- **157** — пустая строка.
- **158** — `asset.Ticker = ticker;` — записываем нормализованный тикер. Для нового актива это заполнение полей; для отслеживаемого EF Core при `SaveChanges` сам заметит изменение.
- **159** — `asset.Name = name;` — название (обрезанное, регистр сохранён).
- **160** — `asset.Type = SelectedAssetType.Value;` — тип берём из выбранного элемента `ComboBox`: `AssetTypeItem.Value` — это значение перечисления `AssetType`, а `.Name` — только русская подпись. В базу попадёт значение перечисления (в `DbContext` оно хранится строкой через `HasConversion<string>()`).
- **161** — `asset.Currency = currency;` — нормализованный код валюты.
- **162** — `asset.CurrentPrice = currentPrice;` — разобранная цена `decimal`.
- **163** — пустая строка.
- **164** — `try` — начинаем блок, в котором ошибки EF Core будут перехвачены. Проверки выше уже отсеяли большинство проблем, но ограничения базы могут сработать, например, при гонке дубликатов.
- **165** — `{` открывает `try`.
- **166** — `_context.SaveChanges();` — EF Core сам решает, что делать: для нового актива — `INSERT`, для отслеживаемого существующего — `UPDATE` изменившихся полей. Изменения и проверки ограничений выполняются в транзакции.
- **167** — `LoadAssets();` — очищаем трекер и коллекцию и перечитываем список из базы. Так таблица получает актуальные строки, новый актив — сгенерированный `Id`, а порядок — по тикеру. Заодно создаётся новый отсоединённый экземпляр для списка.
- **168** — `SelectedAsset = Assets.Single(item => item.Id == asset.Id);` — находим в свежем списке новый экземпляр только что сохранённого актива и выбираем его. Сеттер вызывает `FillForm`, поэтому форма показывает нормализованные значения (например, тикер в верхнем регистре), а `SelectedAsset` снова не `null` — следующее нажатие «Сохранить» будет редактированием, а не созданием дубликата. Для нового актива именно здесь появляется его `Id`.
- **169** — `StatusMessage = $"Актив {asset.Ticker} сохранён.";` — сообщение об успехе. Его надо присвоить **после** строки 168: `FillForm` в строке 236 очищает `StatusMessage`, и если поставить сообщение раньше, оно бы стёрлось. Переменная `asset` продолжает ссылаться на сохранённый объект (после `LoadAssets` он отсоединён, но его свойства доступны).
- **170** — `}` закрывает `try`.
- **171** — `catch (DbUpdateException)` — перехватываем ошибки EF Core, возникшие при сохранении в базу: нарушение уникальности, `NOT NULL`, ограничения длины, ошибки конкурентного доступа и т. п. Другие исключения (например, `InvalidOperationException` из `Single` в строке 155) здесь не перехватываются.
- **172** — `{` открывает `catch`.
- **173** — `_context.ChangeTracker.Clear();` — отцепляем от контекста неудачно добавленную или изменённую сущность. Иначе «грязное» состояние могло бы помешать следующим операциям: например, при повторной попытке `Single` или `Add` конфликтовал бы с уже отслеживаемым объектом.
- **174** — `_dialogService.ShowError("Не удалось сохранить актив. Проверьте введённые данные.");` — показываем общее сообщение об ошибке сохранения. Список и форма остаются как были; пользователь может исправить данные и повторить.
- **175** — `}` закрывает `catch`.
- **176** — `}` закрывает метод.
- **177** — пустая строка.

Почему сообщение об ошибке не содержит конкретики? `DbUpdateException` не даёт удобного для пользователя текста о том, какое именно ограничение нарушено; ожидаемые ошибки уже отсеяны проверками выше, поэтому здесь достаточно общего сообщения. Если же нужно показать точную причину, пришлось бы разбирать внутреннее исключение, что для учебного проекта избыточно.

```csharp
178      private void DeleteAsset()
179      {
180          if (SelectedAsset is null)
181          {
182              return;
183          }
184
185          if (_context.Transactions.Any(transaction => transaction.AssetId == SelectedAsset.Id)
186              || _context.ExchangeOrders.Any(order => order.AssetId == SelectedAsset.Id))
187          {
188              _dialogService.ShowError("Нельзя удалить актив, по которому есть операции или заявки. Сначала удалите связанные записи.");
189              return;
190          }
191
192          if (!_dialogService.Confirm($"Удалить актив {SelectedAsset.Ticker}?", "Удаление актива"))
193          {
194              return;
195          }
196
197          try
198          {
199              _context.Assets.Remove(SelectedAsset);
200              _context.SaveChanges();
201              var ticker = SelectedAsset.Ticker;
202              ClearForm();
203              LoadAssets();
204              StatusMessage = $"Актив {ticker} удалён.";
205          }
206          catch (DbUpdateException)
207          {
208              _context.ChangeTracker.Clear();
209              _dialogService.ShowError("Не удалось удалить актив. Обновите список и повторите попытку.");
210          }
211      }
212
```

**Строки 178–212. `DeleteAsset` — удаление с проверкой связей и подтверждением.**
- **178** — `private void DeleteAsset()` — метод команды «Удалить».
- **179** — `{` открывает тело метода.
- **180** — `if (SelectedAsset is null)` — защитная проверка: удалять нечего. Кнопка отключена предикатом `CanExecute`, но метод может быть вызван и напрямую.
- **181** — `{` открывает ветку.
- **182** — `return;` — выходим без сообщения: отсутствие выбора — не ошибка пользователя, а просто неактуальное состояние.
- **183** — `}` закрывает ветку.
- **184** — пустая строка.
- **185** — `if (_context.Transactions.Any(transaction => transaction.AssetId == SelectedAsset.Id)` — проверяем, есть ли по активу хотя бы одна операция (`InvestmentTransaction`). `Any` выполняется как SQL-запрос и сразу возвращает `true`, если такая запись есть.
- **186** — `|| _context.ExchangeOrders.Any(order => order.AssetId == SelectedAsset.Id))` — или есть хотя бы одна биржевая заявка (`ExchangeOrder`) по этому активу. Условие на двух строках объединено логическим «или».
- **187** — `{` открывает ветку «есть связи».
- **188** — `_dialogService.ShowError("Нельзя удалить актив, по которому есть операции или заявки. Сначала удалите связанные записи.");` — объясняем причину и что делать. Удаление актива с историей операций разрушило бы историю портфеля, а внешние ключи в базе настроены как `Restrict` (запрет удаления связанной строки), поэтому без проверки `SaveChanges` всё равно бросил бы исключение.
- **189** — `return;` — прерываем удаление.
- **190** — `}` закрывает ветку.
- **191** — пустая строка.
- **192** — `if (!_dialogService.Confirm($"Удалить актив {SelectedAsset.Ticker}?", "Удаление актива"))` — спрашиваем подтверждение. `Confirm` показывает окно с кнопками «Да/Нет», возвращает `true` только при «Да»; заголовок — «Удаление актива». Если пользователь выбрал «Нет» или закрыл окно, условие с `!` истинно.
- **193** — `{` открывает ветку отказа.
- **194** — `return;` — ничего не удаляем.
- **195** — `}` закрывает ветку.
- **196** — пустая строка.
- **197** — `try` — начинаем блок перехвата ошибок сохранения.
- **198** — `{` открывает `try`.
- **199** — `_context.Assets.Remove(SelectedAsset);` — помечаем актив на удаление. Объект `SelectedAsset` был загружен с `AsNoTracking` (отсоединён), но `Remove` подключает его к контексту и помечает как `Deleted`; при `SaveChanges` EF Core выполнит `DELETE ... WHERE Id = ...`.
- **200** — `_context.SaveChanges();` — выполняем удаление из базы. Заодно EF Core проверит внешние ключи: если между проверкой (строки 185–186) и этим моментом появились связанные записи, база запретит удаление и возникнет `DbUpdateException`.
- **201** — `var ticker = SelectedAsset.Ticker;` — запоминаем тикер **до** очистки формы: `ClearForm` в строке 202 обнулит `SelectedAsset`, и позже обратиться к нему было бы нельзя (NullReferenceException). Тикер нужен только для текста сообщения.
- **202** — `ClearForm();` — очищаем форму и снимаем выбор. Это переводит экран в режим «новый актив» и отключает кнопку «Удалить» (предикат `SelectedAsset is not null` станет ложным). `ClearForm` также очищает `StatusMessage`.
- **203** — `LoadAssets();` — перечитываем список, в котором удалённого актива уже нет.
- **204** — `StatusMessage = $"Актив {ticker} удалён.";` — сообщение об успехе; ставится после `ClearForm`, потому что тот очищает статус. Если поставить раньше, текст бы исчез.
- **205** — `}` закрывает `try`.
- **206** — `catch (DbUpdateException)` — перехватываем ошибку сохранения; типичный сценарий — связанная операция или заявка появилась после предварительной проверки, либо запись уже удалена в другом окне.
- **207** — `{` открывает `catch`.
- **208** — `_context.ChangeTracker.Clear();` — отцепляем помеченный на удаление объект, чтобы контекст не остался в противоречивом состоянии.
- **209** — `_dialogService.ShowError("Не удалось удалить актив. Обновите список и повторите попытку.");` — сообщение с советом обновить список. Список после ошибки не перечитывается автоматически; пользователь может повторить попытку или заново открыть вкладку.
- **210** — `}` закрывает `catch`.
- **211** — `}` закрывает метод.
- **212** — пустая строка.

Связанные цели `PortfolioTarget` (целевые доли) в `InvestmentDbContext` настроены с `DeleteBehavior.Cascade`, поэтому они не блокируют удаление актива и удаляются вместе с ним. А вот операции и заявки настроены с `DeleteBehavior.Restrict` — именно про них говорит проверка и сообщение.

```csharp
213      private void ClearForm()
214      {
215          SelectedAsset = null;
216          Ticker = string.Empty;
217          Name = string.Empty;
218          SelectedAssetType = AssetTypes[0];
219          Currency = "RUB";
220          CurrentPriceText = "0";
221          StatusMessage = string.Empty;
222      }
223
```

**Строки 213–223. `ClearForm` — подготовка формы к новому активу.**
- **213** — `private void ClearForm()` — метод команды «Новый актив»; также вызывается после успешного удаления.
- **214** — `{` открывает тело метода.
- **215** — `SelectedAsset = null;` — снимаем выбор. Через двустороннюю привязку `DataGrid` сбрасывает выделение; сеттер `SelectedAsset` при этом вызывает `FillForm(null)`, который сразу выходит и поля не трогает. Главное: теперь `selectedId` при следующем сохранении будет равен `0`, и запись создастся как новая.
- **216** — `Ticker = string.Empty;` — очищаем тикер.
- **217** — `Name = string.Empty;` — очищаем название.
- **218** — `SelectedAssetType = AssetTypes[0];` — возвращаем тип по умолчанию — «Акция».
- **219** — `Currency = "RUB";` — валюта по умолчанию.
- **220** — `CurrentPriceText = "0";` — цена по умолчанию.
- **221** — `StatusMessage = string.Empty;` — стираем сообщение о прошлом сохранении/удалении, чтобы оно не путало при новом вводе.
- **222** — `}` закрывает метод.
- **223** — пустая строка.

`ClearForm` не обращается к базе и не очищает коллекцию `Assets`: она меняет только состояние формы. Метод ничего не возвращает и не вызывает `LoadAssets`. Логика такая: сначала снимаем выбор (и тем самым выходим из режима редактирования), потом заполняем поля значениями по умолчанию.

```csharp
224      private void FillForm(Asset? asset)
225      {
226          if (asset is null)
227          {
228              return;
229          }
230
231          Ticker = asset.Ticker;
232          Name = asset.Name;
233          SelectedAssetType = AssetTypes.Single(item => item.Value == asset.Type);
234          Currency = asset.Currency;
235          CurrentPriceText = asset.CurrentPrice.ToString("0.######");
236          StatusMessage = string.Empty;
237      }
238
```

**Строки 224–238. `FillForm` — заполнение формы выбранным активом.**
- **224** — `private void FillForm(Asset? asset)` — метод заполнения формы; вызывается из сеттера `SelectedAsset` при выборе строки.
- **225** — `{` открывает тело метода.
- **226** — `if (asset is null)` — если выбор снят (передан `null`), заполнять нечем.
- **227** — `{` открывает ветку.
- **228** — `return;` — выходим, **не очищая** поля. Это важно: при очистке коллекции `Assets.Clear()` привязка может временно установить `SelectedAsset = null`; если бы `FillForm` стирала поля, они бы пропадали при каждой перезагрузке списка. Очисткой занимается только `ClearForm`.
- **229** — `}` закрывает ветку.
- **230** — пустая строка.
- **231** — `Ticker = asset.Ticker;` — переносим тикер в поле формы; `SetProperty` уведомляет `TextBox`.
- **232** — `Name = asset.Name;` — название.
- **233** — `SelectedAssetType = AssetTypes.Single(item => item.Value == asset.Type);` — ищем в списке типов элемент, соответствующий типу актива, и выбираем его в `ComboBox`. `Single` сработает, потому что список построен из всех значений `AssetType` и каждому значению соответствует ровно один элемент.
- **234** — `Currency = asset.Currency;` — код валюты.
- **235** — `CurrentPriceText = asset.CurrentPrice.ToString("0.######");` — превращаем `decimal` в строку для `TextBox`. Формат `"0.######"` означает: целая часть минимум из одной цифры, после разделителя — до шести цифр, незначащие нули справа отбрасываются, разделитель групп не ставится. Например, `1234.50m` станет `"1234,5"` в русской культуре или `"1234.5"` в английской. `DecimalInput` при сохранении принимает и запятую, и точку, поэтому обратное чтение работает.
- **236** — `StatusMessage = string.Empty;` — при выборе другого актива старое сообщение об успехе уже не относится к тому, что видно в форме, поэтому стираем его.
- **237** — `}` закрывает метод.
- **238** — пустая строка.

`FillForm` не присваивает `SelectedAsset` — он уже установлен сеттером, и такое присваивание вызвало бы рекурсию. Метод только читает свойства актива и заполняет поля формы; сам объект актива он не изменяет. Редактирование становится «настоящим» только при нажатии «Сохранить»: тогда `SaveAsset` загрузит отслеживаемый экземпляр и запишет в него значения из формы.

```csharp
239      public override void Dispose()
240      {
241          _context.Dispose();
242          base.Dispose();
243      }
244  }
```

**Строки 239–244. `Dispose` — освобождение контекста.**
- **239** — `public override void Dispose()` — переопределение `IDisposable`; вызывается из `MainViewModel.Navigate` при уходе с вкладки «Активы».
- **240** — `{` открывает тело метода.
- **241** — `_context.Dispose();` — освобождаем `InvestmentDbContext` и связанные с ним ресурсы. Следующий заход на вкладку создаст новую ViewModel с новым контекстом.
- **242** — `base.Dispose();` — вызываем базовую реализацию.
- **243** — `}` закрывает метод.
- **244** — `}` закрывает класс.

### Тонкие места

- **Валидация и доступ к данным — во ViewModel.** В отличие от `AdminViewModel` (бизнес-правила в `UserManagementService`), здесь проверки ввода, проверка дубликата, работа с `DbContext` и `SaveChanges` находятся прямо в `AssetsViewModel`. Для небольшого учебного CRUD это допустимо и наглядно, но тестировать такие правила без базы сложнее, а слой ViewModel оказывается связан с EF Core. Слой сервисов здесь не используется.
- **Проверка дубликата не атомарна.** Между `Any` (строка 141) и `SaveChanges` (строка 166) другой процесс может вставить такой же тикер. Окончательно спасает уникальный индекс в базе, но сообщение в этом случае будет общим: «Не удалось сохранить актив. Проверьте введённые данные.». Для учебного проекта этого достаточно.
- **`Single` при редактировании не защищён.** Если актив исчез из базы между загрузкой списка и нажатием «Сохранить», строка 155 бросит `InvalidOperationException`, которое не перехватывается `catch (DbUpdateException)`. Аналогично `Assets.Single(...)` в строке 168 теоретически может не найти строку, если её удалили сразу после сохранения. В обычной работе с одним пользователем это маловероятно.
- **`SelectedAssetType` не допускает `null`, но сеттер публичный.** `ComboBox` в штатной ситуации всегда выбирает один из элементов `AssetTypes`, и список не меняется. Но если бы привязка передала `null`, то в строке 160 обращение `SelectedAssetType.Value` бросило бы `NullReferenceException`. Надёжнее было бы проверять это явно; в текущем сценарии проблема не проявляется.
- **Нет кнопки «Обновить».** Сообщение при ошибке удаления советует «Обновите список», но в `AssetsView` нет команды обновления: список перечитывается после успешного сохранения/удаления или при повторном заходе на вкладку. Это небольшое несоответствие текста интерфейсу.
- **Несохранённые правки теряются при смене строки.** Если пользователь изменил поля, а затем выбрал другую строку, `FillForm` перезапишет форму данными нового актива без предупреждения. Механизма отслеживания «грязной» формы нет — для простого справочника это приемлемо, но на защите стоит знать.
- **Формат цены зависит от текущей культуры.** `ToString("0.######")` использует разделитель текущей культуры (в ru-RU — запятая). `DecimalInput` сначала пробует ru-RU, затем инвариантную культуру, поэтому в обычных локалях значение читается обратно. Нюанс: строка `"1,234"` в ru-RU будет понята как число 1,234 (одна целая, три десятых), а не как тысяча двести тридцать четыре; разделитель групп `DecimalInput` тоже допускает. На защите стоит говорить, что цена хранится в `decimal`, а строковое поле — только для ввода.
- **Ошибки показываются только диалогами.** В `AssetsViewModel` нет `IsStatusError`: `StatusMessage` используется только для успешных сообщений, а все ошибки идут через `_dialogService.ShowError`. Поэтому после ошибки в поле статуса остаётся старая надпись (если была) — ошибка видна в модальном окне.
- **`ChangeTracker.Clear()` не сохраняет и не откатывает данные.** Он лишь отцепляет сущности от контекста. В `LoadAssets` это нужно, чтобы перечитать список с чистыми объектами; в `catch` — чтобы избавиться от неудачно добавленной/изменённой сущности перед следующей попыткой.

### Что спросят на защите

1. **Как ViewModel различает создание нового актива и редактирование существующего?** — По `SelectedAsset`: в `SaveAsset` вычисляется `selectedId = SelectedAsset?.Id ?? 0`. Если `0`, создаётся `new Asset()`, вызывается `Add` и при сохранении выполняется `INSERT`; иначе из базы загружается отслеживаемый экземпляр по `Id`, заполняются поля и выполняется `UPDATE`. После сохранения выбирается перечитанный актив, поэтому повторное сохранение становится редактированием.
2. **Какие проверки проходит форма перед сохранением?** — Тикер и название не пустые (после `Trim`); длины не более 20 и 150; валюта — ровно три латинские буквы; цена — неотрицательное число через `DecimalInput.TryParseNonNegative` (не более 6 знаков после запятой, не больше `MaxAmount`); тикер не занят другим активом (проверка `Any` с исключением собственного `Id`). Все проверки — до `SaveChanges`.
3. **Почему цена хранится строкой и что делает `DecimalInput`?** — `TextBox.Text` — строка; пользователь может ввести нечисловое значение, и это нужно обработать без исключения. `DecimalInput` убирает пробелы, принимает запятую и точку, проверяет неотрицательность, диапазон и масштаб до 6 знаков; результат `decimal` используется при записи в сущность.
4. **Зачем `AsNoTracking` и `ChangeTracker.Clear` в `LoadAssets`?** — Список только показывается и не редактируется через объекты; `AsNoTracking` не заставляет EF Core отслеживать прочитанные строки. `Clear` отцепляет всё, что могло остаться отслеживаемым (после сохранения), чтобы `LoadAssets` получил свежие объекты и не конфликтовал со старыми; сам по себе он ничего не сохраняет.
5. **Почему нельзя удалить актив с операциями или заявками?** — В базе внешние ключи этих таблиц настроены как `DeleteBehavior.Restrict`; удаление разрушило бы историю. `DeleteAsset` заранее проверяет `Transactions.Any` и `ExchangeOrders.Any`, показывает понятное сообщение и только потом спрашивает подтверждение. Цели `PortfolioTarget` настроены на каскадное удаление и не мешают.
6. **Зачем после сохранения снова вызываются `LoadAssets` и выбор актива?** — Чтобы таблица и форма отражали то, что реально записано в базу: новый актив получает `Id`, порядок строк соответствует сортировке по тикеру, а форма заполняется нормализованными значениями (тикер в верхнем регистре). Присваивание `SelectedAsset` запускает `FillForm`; сообщение об успехе ставится уже после него, иначе `FillForm` бы его стёр.

## Общие вопросы на защиту по всем ViewModel

1. **Проведите путь от нажатия кнопки до изменения базы и обновления интерфейса.**
   Пример — кнопка «Сохранить» в разделе «Активы». В XAML у неё `Command="{Binding SaveAssetCommand}"`; WPF вызывает `RelayCommand.Execute`, тот — метод `SaveAsset`. Метод нормализует и проверяет ввод, через `_context` создаёт или загружает сущность, меняет её свойства и вызывает `SaveChanges` (EF Core выполняет `INSERT` или `UPDATE` в SQLite). Затем `LoadAssets` перечитывает список, `SelectedAsset` запускает `FillForm`, выставляется `StatusMessage`. Каждое присваивание свойств с `SetProperty` поднимает `PropertyChanged`; WPF перечитывает привязанные свойства и обновляет таблицу, поля и сообщение. В `AdminViewModel` посередине есть ещё звено — сервис `IUserManagementService`, который проверяет права, валидирует данные и сам вызывает `SaveChanges`, а ViewModel показывает `ServiceResult`.

2. **Что произойдёт, если в свойстве ViewModel изменить поле, но не вызвать `OnPropertyChanged`?**
   Значение в объекте изменится, но WPF не узнает об этом: привязка хранит последнее прочитанное значение и перечитает его только по уведомлению. На экране останется старое. Поэтому в проекте все сеттеры идут через `SetProperty`, а вычисляемые свойства (`Is*Active`, `Title`, `SubmitButtonText`, `SelectedUserName`, `BlockButtonText`, `ModeDescription` и др.) явно перечисляются в `OnPropertyChanged(nameof(...))`. `SetProperty` сам уведомляет только то свойство, чьё имя ему передали (через `[CallerMemberName]`).

3. **Как устроена навигация и жизненный цикл экранов?**
   `MainViewModel` — singleton и `DataContext` главного окна. Команды вкладок вызывают `Navigate<T>()`: проверка `IsAuthenticated`, `Dispose` старой ViewModel, создание новой через `IViewModelFactory` (DI-контейнер, transient), присваивание `CurrentViewModel`, ручное уведомление шести флагов вкладок. `ContentControl` по `DataTemplate` из `App.xaml` выбирает `UserControl` для типа ViewModel. `Dispose` экранов освобождает их `DbContext`, поэтому при каждом переходе данные читаются заново, а несохранённые правки теряются. Вход и выход проходят через отдельное свойство `LoginViewModel`, событие `LoginSucceeded` и команду `LogoutCommand`.

4. **Почему пароли не привязаны к `PasswordBox` и как это решено?**
   `PasswordBox.Password` не является свойством зависимости и не поддерживает `Binding` (так задумано в WPF). Поэтому в `LoginViewModel`, `ProfileViewModel` и `AdminViewModel` пароль хранится в обычном строковом свойстве, которое заполняет code-behind представления в обработчике `PasswordChanged`. Обратно, чтобы очистить поля после успеха, ошибки или смены режима, ViewModel поднимает событие (`PasswordsClearRequested` или `PasswordClearRequested`), а code-behind вызывает `Clear()` у `PasswordBox`. Представление подписывается на событие при смене `DataContext` и отписывается от старой ViewModel. Всё остальное — обычные привязки; исключение сделано только для паролей.

5. **Где проверяются права и корректность данных: в интерфейсе, ViewModel или сервисах?**
   Везде, но с разной ролью. Видимость вкладки «Пользователи» и неактивные кнопки — удобство для пользователя, а не защита. В `AdminViewModel` методы блокировки, сброса пароля и удаления дополнительно проверяют `SelectedUser` на `null`, а `DeleteUser` — ещё и что это не администратор. Настоящие проверки прав и бизнес-правила — в `UserManagementService`: администратор ли выполняет операцию, можно ли блокировать/удалять администратора, нет ли у пользователя операций/заявок; в `AuthenticationService` — пароль, уникальность имени, блокировка. В `AssetsViewModel` проверки ввода и дубликата тикера находятся прямо во ViewModel, а окончательная защита уникальности — уникальный индекс в базе. То есть интерфейс помогает не ошибиться, ViewModel отсеивает заведомо неверный ввод, а сервис/база гарантируют правила.

6. **Зачем в проекте `ObservableCollection`, события и внедрение зависимостей?**
   `ObservableCollection<T>` (`Assets`, `Users`) сообщает `DataGrid` о добавлении, удалении и очистке строк, поэтому таблица обновляется без замены коллекции; обычный `List<T>` так не умеет. События развязывают ViewModel: `LoginSucceeded` сообщает оболочке об успешном входе, `PasswordsClearRequested`/`PasswordClearRequested` просят представление очистить поля, которое нельзя привязать. Внедрение зависимостей (DI) в `App.xaml.cs` и `ViewModelFactory` позволяет не создавать сервисы и контексты вручную: ViewModel получает готовые интерфейсы в конструкторе, а transient-регистрация даёт каждому экрану свой `DbContext`, который освобождается в `Dispose` экранной ViewModel. Благодаря этому код экранов не зависит от конкретных классов сервисов и базы, и его проще менять и тестировать.

[← Оглавление](README.md)
