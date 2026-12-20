using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using PeerSync.Data.Entities;
using PeerSync.Models;
using PeerSync.Services;
using PeerSync.ViewModels;
using Serilog;
using System.Collections.ObjectModel;
using System.Reflection;

// Главное окно

// Пункт бокового меню
public partial class NavItem : ObservableObject
{
    // Создание пункта меню с названием и ключом страницы
    public NavItem(string title, string key)
    {
        Title = title;
        Key = key;
    }

    // Название пункта и идентификатор страницы
    public string Title { get; }
    public string Key { get; }

    // Состояние выбора пункта меню
    [ObservableProperty] private bool _isSelected;
}

// Главное окно: управление навигацией, авторизацией и уведомлениями
public partial class MainViewModel : ObservableObject
{
    // Сервисы приложения и данные текущей пользовательской сессии
    private readonly IServiceProvider _services;
    private readonly UserSession _session;
    private readonly IProfileService _profiles;
    private readonly VersionCheckClient _versionClient;

    public MainViewModel(IServiceProvider services, UserSession session, IProfileService profiles, VersionCheckClient versionClient)
    {
        _services = services;
        _session = session;
        _profiles = profiles;
        _versionClient = versionClient;

        // Первоначальное отображение окна авторизации
        ShowAuth();
    }

    // Коллекция пунктов бокового меню
    public ObservableCollection<NavItem> NavItems { get; } = [];

    // Текущая страница и данные состояния авторизации
    [ObservableProperty] private ObservableObject? _currentPage;
    [ObservableProperty] private bool _isLoggedIn;
    [ObservableProperty] private string _userName = "";
    [ObservableProperty] private string _userRoleText = "";
    [ObservableProperty] private string? _versionNotice;

    // Проверка наличия новой версии приложения при запуске
    public async Task CheckVersionAsync()
    {
        // Получение текущей версии приложения
        var current = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0);
        var info = await _versionClient.CheckAsync(current);

        // Если информация о версии недоступна, уведомление не отображается
        if (info is null) return;

        // Формирование текста уведомления о версии
        VersionNotice = info.IsNewer
            ? $"Доступна новая версия {info.LatestVersion}. {info.Notice}".Trim()
            : info.Notice;
    }

    // Команда закрытия уведомления о версии
    [RelayCommand]
    private void CloseNotice() => VersionNotice = null;

    // ---------- вход и выход ----------

    // Отображение окна авторизации и сброс состояния пользователя
    private void ShowAuth()
    {
        var auth = _services.GetRequiredService<AuthViewModel>();

        // Подписка на событие успешной авторизации
        auth.LoggedIn += user => _ = OnLoggedInAsync(user);

        NavItems.Clear();
        IsLoggedIn = false;
        SetPage(auth);
    }

    // Обработка успешного входа пользователя
    private async Task OnLoggedInAsync(UserInfo user)
    {
        // Сохранение пользователя в текущей сессии
        _session.SignIn(user);
        IsLoggedIn = true;
        UserName = user.FullName;

        // Определение отображаемого названия роли
        UserRoleText = user.Role switch
        {
            UserRole.Admin => "Администратор",
            UserRole.Teacher => "Преподаватель",
            _ => "Студент"
        };

        // Очистка меню перед созданием пунктов для новой роли
        NavItems.Clear();
        string firstKey;

        // Формирование меню в зависимости от роли пользователя
        switch (user.Role)
        {
            case UserRole.Admin:
                NavItems.Add(new NavItem("Пользователи", "admin-users"));
                NavItems.Add(new NavItem("Справочники", "admin-refs"));
                firstKey = "admin-users";
                break;

            case UserRole.Teacher:
                NavItems.Add(new NavItem("Студенты и группы", "teacher"));
                firstKey = "teacher";
                break;

            default:
                // Формирование меню студента
                NavItems.Add(new NavItem("Главная", "home"));
                NavItems.Add(new NavItem("Профиль", "profile"));
                NavItems.Add(new NavItem("Расписание", "schedule"));
                NavItems.Add(new NavItem("Напарники", "feed"));
                NavItems.Add(new NavItem("Запросы", "requests"));
                NavItems.Add(new NavItem("Чаты", "chats"));
                firstKey = "profile";

                try
                {
                    // Проверка наличия профиля для выбора начальной страницы
                    if (await _profiles.GetAsync(user.Id) is not null) firstKey = "home";
                }
                catch (Exception ex)
                {
                    // Запись ошибки проверки профиля в журнал
                    Log.Error(ex, "Не удалось проверить профиль студента");
                }
                break;
        }

        // Переход на начальную страницу пользователя
        await ShowAsync(firstKey);
    }

    // Команда выхода из аккаунта
    [RelayCommand]
    private void Logout()
    {
        _session.SignOut();
        ShowAuth();
    }

    // ---------- навигация ----------

    // Обработка выбора пункта бокового меню
    [RelayCommand]
    private Task NavigateAsync(NavItem? item) => item is null ? Task.CompletedTask : ShowAsync(item.Key);

    // Создание и отображение выбранной страницы
    private async Task ShowAsync(string key)
    {
        ViewModelBase page;

        // Получение ViewModel нужной страницы через DI-контейнер
        switch (key)
        {
            case "home":
                var home = _services.GetRequiredService<HomeViewModel>();
                home.NavigateRequested += k => _ = ShowAsync(k);
                page = home;
                break;

            case "profile": page = _services.GetRequiredService<ProfileViewModel>(); break;
            case "schedule": page = _services.GetRequiredService<ScheduleViewModel>(); break;

            case "chats":
                var chats = _services.GetRequiredService<ChatsViewModel>();
                chats.OpenChatRequested += r => OpenChat(r, "chats");
                page = chats;
                break;

            case "feed": page = _services.GetRequiredService<FeedViewModel>(); break;

            case "requests":
                var requests = _services.GetRequiredService<RequestsViewModel>();
                requests.OpenChatRequested += r => OpenChat(r, "requests");
                page = requests;
                break;

            case "teacher": page = _services.GetRequiredService<TeacherViewModel>(); break;
            case "admin-users": page = _services.GetRequiredService<AdminUsersViewModel>(); break;
            case "admin-refs": page = _services.GetRequiredService<AdminReferencesViewModel>(); break;

            default: return;
        }

        // Обновление выделенного пункта меню
        foreach (var n in NavItems) n.IsSelected = n.Key == key;

        // Отображение страницы и загрузка её данных
        SetPage(page);
        await page.LoadAsync();
    }

    // Открытие чата с возможностью возврата на предыдущую страницу
    private void OpenChat(RequestItem request, string returnKey)
    {
        var chat = _services.GetRequiredService<ChatViewModel>();

        // Передача выбранного запроса в окно чата
        chat.Open(request);

        // Подписка на событие возврата из чата
        chat.BackRequested += () => _ = ShowAsync(returnKey);

        // Сохранение выделения соответствующего пункта меню
        foreach (var n in NavItems) n.IsSelected = n.Key == returnKey;

        // Отображение чата и запуск загрузки данных
        SetPage(chat);
        _ = chat.LoadAsync();
    }

    // Установка текущей страницы и освобождение ресурсов предыдущей
    private void SetPage(ObservableObject page)
    {
        // При уходе со страницы чата останавливаем фоновый опрос
        if (CurrentPage is IDisposable old) old.Dispose();

        CurrentPage = page;
    }
}