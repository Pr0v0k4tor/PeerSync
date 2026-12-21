using System.Net.Http;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PeerSync.Services;
using PeerSync.Data;
using PeerSync.ViewModels;
using Serilog;
namespace PeerSync;

// язык
// журнал
// защита от падений
// настройки - подключение к БД
// контейнер с сервисами (DI);
// открытие главного окна
public partial class App : Application
{
    // контейнер зависимостей DI
    private ServiceProvider? _provider;

    // чат-сервер
    private ChatRelayServer? _chatServer;

    // автоматический вызов
    protected override void OnStartup(StartupEventArgs e)
    {
        // вызов логики WPF
        base.OnStartup(e);   

        // русский язык 
        var ru = new CultureInfo("ru-RU");
        CultureInfo.DefaultThreadCurrentCulture = ru;   // для всех новых потоков
        CultureInfo.CurrentCulture = ru;                // для текущего потока

        // отдельная настройка для WPF-элементов
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("ru-RU")));

        // журнал NF-07
        // папка с логами AppData\Local\PeerSync\logs
        var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PeerSync", "logs");
        LogCleaner.Clean(logDir, 7);   // удаление логов после 7 суток
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()   // информация, предупреждения, ошибки
            .WriteTo.File(Path.Combine(logDir, "peersync-.log"),   // "-" заменится датой
                rollingInterval: RollingInterval.Day,              // новый файл каждые сутки
                retainedFileCountLimit: 7,                         // хранить не больше 7 файлов
                shared: true)                                      // файл можно открыть, пока приложение работает
            .CreateLogger();
        Log.Information("PeerSync запущен");

        // Защита от аварийного закрытия NF-07
        // Вызов обработчика, не закрывая приложение
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        // Обработчик ошибок в фоновых задачах
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error(args.Exception, "Необработанная ошибка в фоновой задаче"); // запись в логи
            args.SetObserved();   // сообщение об обработке ошибки
        };

        // настройки 
        // чтение appsettings.json
        var config = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)                    // папка с PeerSync.exe
            .AddJsonFile("appsettings.json", optional: false)         // обязательный файл
            .AddJsonFile("appsettings.local.json", optional: true)    // заранее созданный сервер бд
            .Build();

        // строка подключения и создание контейнера сервисов
        _provider = BuildServices(config.GetConnectionString("PeerSync")
            ?? throw new InvalidOperationException("Не задана строка подключения PeerSync."));

        // главное окно
        var mainVm = _provider.GetRequiredService<MainViewModel>();
        var window = new MainWindow { DataContext = mainVm };   // DataContext связывает окно с ViewModel
        MainWindow = window;
        window.Show();

        // TCP-чат: сервер и клиент
        var chatHost = config["Chat:Host"] ?? "127.0.0.1";
        var chatPort = int.TryParse(config["Chat:Port"], out var port) ? port : 5050;
        if (chatHost is "127.0.0.1" or "localhost")
        {
            var server = new ChatRelayServer();
            if (server.TryStart(chatPort)) _chatServer = server;   // порт занят - сервер уже запущен в другом окне
            else server.Dispose();
        }
        _provider.GetRequiredService<ChatClient>().Start(chatHost, chatPort);

        // Проверка версии приложения
        _ = mainVm.CheckVersionAsync();
    }

    // регистрация всех сервисов в контейнере зависимостей DI
    // Singleton - один объект на всё приложение;
    // Transient - новый объект при каждом запросе.
    private static ServiceProvider BuildServices(string connectionString)
    {
        var services = new ServiceCollection();

        // База данных
        services.AddDbContextFactory<PeerSyncDbContext>(options => options
            .UseSqlServer(connectionString, sql => sql.CommandTimeout(30))               // таймаут SQL-команды 30с (NF-07)
            .LogTo(message => Log.Information("{Sql}", message), LogLevel.Information)); // SQL-запросы в журнал (NF-05)

        // Служебные объекты
        services.AddSingleton<Serilog.ILogger>(Log.Logger);   // чтобы сервисы могли писать в журнал
        services.AddSingleton<UserSession>();                 // кто сейчас вошел в приложение 

        // Сервисы бизнес-логики
        services.AddSingleton<IAuthService, AuthService>();           // регистрация и вход, хеш пароля
        services.AddSingleton<IReferenceService, ReferenceService>(); // справочники: предметы, цели, группы
        services.AddSingleton<IProfileService, ProfileService>();     // профиль и расписание
        services.AddSingleton<IMatchingService, MatchingService>();   // расчет процента совпадения и лента
        services.AddSingleton<IChatService, ChatService>();           // запросы, чат, работа выполнена
        services.AddSingleton<ITeacherService, TeacherService>();     // экран преподавателя
        services.AddSingleton<IAdminService, AdminService>();         // экраны администратора

        // Сетевой компонент
        services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(5) });   // сетевой таймаут 5 с (NF-07)

        // TCP-клиент чата
        services.AddSingleton<ChatClient>();

        // Клиент проверки версии получает HttpClient и логгер из контейнера
        services.AddSingleton(sp => new VersionCheckClient(sp.GetRequiredService<HttpClient>(), Log.Logger));

        // Модели представления ViewModel
        services.AddSingleton<MainViewModel>();            // главное окно 
        services.AddTransient<AuthViewModel>();            // вход и регистрация
        services.AddTransient<HomeViewModel>();            // главная
        services.AddTransient<ProfileViewModel>();         // профиль
        services.AddTransient<ScheduleViewModel>();        // расписание (календарь)
        services.AddTransient<ChatsViewModel>();           // список чатов
        services.AddTransient<FeedViewModel>();            // напарники (лента с процентом)
        services.AddTransient<RequestsViewModel>();        // запросы
        services.AddTransient<ChatViewModel>();            // окно чата
        services.AddTransient<TeacherViewModel>();         // преподаватель
        services.AddTransient<AdminUsersViewModel>();      // админ: пользователи
        services.AddTransient<AdminReferencesViewModel>(); // админ: справочники
        return services.BuildServiceProvider();            // сборка контейнера
    }

    // Обработчик ошибок интерфейса
    // запись в лог 
    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Необработанная ошибка интерфейса");
        MessageBox.Show("Произошла непредвиденная ошибка. Подробности записаны в журнал", "PeerSync", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;   // приложение продолжает работу
    }

    // Закрытие приложения
    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("PeerSync остановлен");
        Log.CloseAndFlush();    // запись остатков в журнал и закрытие
        _provider?.GetService<ChatClient>()?.Dispose();   // закрытие TCP-клиента
        _chatServer?.Dispose();                           // остановка чат-сервера
        _provider?.Dispose();   // освобождение сервисов
        base.OnExit(e);
    }
}