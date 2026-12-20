using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PeerSync.Models;
using PeerSync.Services;
using PeerSync.Data.Entities;

namespace PeerSync.ViewModels;

// Строка таблицы пользователей в панели администратора.
public sealed class AdminUserVm
{
    // Получает данные пользователя из модели.
    public AdminUserVm(AdminUserRow row) => Row = row;

    // Исходные данные пользователя.
    public AdminUserRow Row { get; }

    // Полное имя пользователя.
    public string FullName => Row.FullName;

    // Электронная почта пользователя.
    public string Email => Row.Email;

    // Примечание о профиле пользователя.
    public string Note => Row.ProfileNote;

    // Текст статуса пользователя.
    public string StatusText => Row.IsBlocked ? "Заблокирован" : "Активен";

    // Текст кнопки блокировки или разблокировки.
    public string BlockButtonText => Row.IsBlocked ? "Разблокировать" : "Заблокировать";

    // Запрещает изменять статус блокировки администратора.
    public bool CanToggle => Row.Role != UserRole.Admin;

    // Преобразует роль пользователя в текст для интерфейса.
    public string RoleText => Row.Role switch
    {
        UserRole.Admin => "Админ",
        UserRole.Teacher => "Преподаватель",
        _ => "Студент"
    };
}

// Администратор: список пользователей, блокировка, контроль актуальности анкет.
public partial class AdminUsersViewModel : ViewModelBase
{
    // Сервис для получения списка пользователей и управления ими.
    private readonly IAdminService _admin;

    // Текущая пользовательская сессия администратора.
    private readonly UserSession _session;

    // Получает необходимые сервисы и пользовательскую сессию.
    public AdminUsersViewModel(IAdminService admin, UserSession session)
    {
        _admin = admin;
        _session = session;
    }

    // Коллекция пользователей для отображения в таблице.
    public ObservableCollection<AdminUserVm> Users { get; } = [];

    // Сводная информация о количестве пользователей и их статусах.
    [ObservableProperty] private string _summary = "";

    // Загружает данные пользователей при открытии страницы.
    public override Task LoadAsync() => RunAsync(ReloadCoreAsync);

    // Получает актуальный список пользователей и обновляет сводную информацию.
    private async Task ReloadCoreAsync()
    {
        // Загружает пользователей через административный сервис.
        var rows = await _admin.GetUsersAsync();

        // Очищает коллекцию и добавляет актуальные данные.
        Users.Clear();
        foreach (var r in rows) Users.Add(new AdminUserVm(r));

        // Подсчитывает количество заблокированных пользователей и устаревших анкет.
        int blocked = rows.Count(r => r.IsBlocked);
        int stale = rows.Count(r => r.ProfileNote == "Давно не обновлялась");

        // Формирует сводную строку для интерфейса.
        Summary = $"Всего {rows.Count} · заблокировано {blocked} · давно не обновлялись: {stale}";
    }

    // Изменяет статус блокировки выбранного пользователя.
    [RelayCommand]
    private async Task ToggleBlockAsync(AdminUserVm? user)
    {
        // Проверяет, что пользователь выбран.
        if (user is null) return;

        string? error = null;
        await RunAsync(async () =>
        {
            // Меняет статус блокировки на противоположный.
            var result = await _admin.SetBlockedAsync(_session.User!.Id, user.Row.Id, !user.Row.IsBlocked);
            if (!result.Success) error = result.Error;

            // Обновляет список после изменения статуса.
            await ReloadCoreAsync();
        });

        // Показывает ошибку, если изменить статус не удалось.
        if (error is not null) ErrorMessage = error;
    }
}

// Администратор: управление справочниками предметов и целей.
public partial class AdminReferencesViewModel : ViewModelBase
{
    // Сервис административных операций со справочниками.
    private readonly IAdminService _admin;

    // Сервис получения данных из справочников.
    private readonly IReferenceService _refs;

    // Получает необходимые сервисы.
    public AdminReferencesViewModel(IAdminService admin, IReferenceService refs)
    {
        _admin = admin;
        _refs = refs;
    }

    // Коллекция учебных предметов.
    public ObservableCollection<RefItem> Subjects { get; } = [];

    // Коллекция целей пользователей.
    public ObservableCollection<RefItem> Goals { get; } = [];

    // Название нового предмета, введённое администратором.
    [ObservableProperty] private string _newSubject = "";

    // Название новой цели, введённое администратором.
    [ObservableProperty] private string _newGoal = "";

    // Загружает справочники при открытии страницы.
    public override Task LoadAsync() => RunAsync(ReloadCoreAsync);

    // Получает актуальные данные справочников и обновляет коллекции.
    private async Task ReloadCoreAsync()
    {
        // Загружает список предметов и целей.
        var subjects = await _refs.GetSubjectsAsync();
        var goals = await _refs.GetGoalsAsync();

        // Обновляет коллекцию предметов.
        Subjects.Clear();
        foreach (var s in subjects) Subjects.Add(s);

        // Обновляет коллекцию целей.
        Goals.Clear();
        foreach (var g in goals) Goals.Add(g);
    }

    // Выполняет изменение справочника, затем обновляет списки и показывает ошибку, если она есть.
    private async Task ChangeAsync(Func<Task<Result>> change, Action? onSuccess = null)
    {
        string? error = null;
        await RunAsync(async () =>
        {
            // Выполняет переданную операцию изменения справочника.
            var result = await change();

            // Выполняет дополнительные действия при успехе или сохраняет текст ошибки.
            if (result.Success) onSuccess?.Invoke();
            else error = result.Error;

            // Обновляет справочники после операции.
            await ReloadCoreAsync();
        });

        // Показывает ошибку, если операция завершилась неудачно.
        if (error is not null) ErrorMessage = error;
    }

    // Добавляет новый предмет и очищает поле ввода после успешного добавления.
    [RelayCommand]
    private Task AddSubjectAsync() => ChangeAsync(() => _admin.AddSubjectAsync(NewSubject), () => NewSubject = "");

    // Удаляет выбранный предмет из справочника.
    [RelayCommand]
    private Task DeleteSubjectAsync(RefItem? item) =>
        item is null ? Task.CompletedTask : ChangeAsync(() => _admin.DeleteSubjectAsync(item.Id));

    // Добавляет новую цель и очищает поле ввода после успешного добавления.
    [RelayCommand]
    private Task AddGoalAsync() => ChangeAsync(() => _admin.AddGoalAsync(NewGoal), () => NewGoal = "");

    // Удаляет выбранную цель из справочника.
    [RelayCommand]
    private Task DeleteGoalAsync(RefItem? item) =>
        item is null ? Task.CompletedTask : ChangeAsync(() => _admin.DeleteGoalAsync(item.Id));
}