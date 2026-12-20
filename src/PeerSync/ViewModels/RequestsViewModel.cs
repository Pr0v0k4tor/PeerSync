using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using PeerSync.Models;
using PeerSync.Services;
using PeerSync.Data.Entities;
namespace PeerSync.ViewModels;

// Модель представления одного запроса
public sealed class RequestVm
{
    // Создание объекта с данными запроса и указанием его направления
    public RequestVm(RequestItem item, bool incoming)
    {
        Item = item;
        Incoming = incoming;
    }

    // Данные запроса и признак входящего запроса
    public RequestItem Item { get; }
    public bool Incoming { get; }

    // Имя пользователя и подробности запроса
    public string Name => Item.OtherName;
    public string Details => $"Совпадение {Item.Percent}% · {Item.CreatedAtUtc.ToLocalTime():dd.MM.yyyy HH:mm}";

    // Проверка доступности ответа и открытия чата
    public bool CanRespond => Incoming && Item.Status == RequestStatus.Pending;
    public bool CanOpenChat => Item.Status == RequestStatus.Accepted;

    // Преобразование статуса запроса в текст для интерфейса
    public string StatusText => Item.Status switch
    {
        RequestStatus.Pending => "Ожидает ответа",
        RequestStatus.Accepted => "Принят",
        _ => "Отклонен"
    };
}

// Управление входящими и исходящими запросами, их принятием и отклонением
public partial class RequestsViewModel : ViewModelBase
{
    // Сервис работы с запросами и текущая пользовательская сессия
    private readonly IChatService _chat;
    private readonly UserSession _session;

    public RequestsViewModel(IChatService chat, UserSession session)
    {
        _chat = chat;
        _session = session;
    }

    // Событие для открытия чата по выбранному запросу
    public event Action<RequestItem>? OpenChatRequested;

    // Коллекции входящих и исходящих запросов
    public ObservableCollection<RequestVm> Incoming { get; } = [];
    public ObservableCollection<RequestVm> Outgoing { get; } = [];

    // Загрузка запросов при открытии страницы
    public override async Task LoadAsync() => await ReloadAsync();

    // Получение и обновление списков входящих и исходящих запросов
    private Task ReloadAsync() => RunAsync(async () =>
    {
        var userId = _session.User!.Id;
        // Загрузка запросов с сервера
        var incoming = await _chat.GetIncomingAsync(userId);
        var outgoing = await _chat.GetOutgoingAsync(userId);

        // Обновление списка входящих запросов
        Incoming.Clear();
        foreach (var r in incoming) Incoming.Add(new RequestVm(r, true));

        // Обновление списка исходящих запросов
        Outgoing.Clear();
        foreach (var r in outgoing) Outgoing.Add(new RequestVm(r, false));
    });

    // Команда обновления списков запросов
    [RelayCommand]
    private Task RefreshAsync() => ReloadAsync();

    // Команда принятия входящего запроса
    [RelayCommand]
    private Task AcceptAsync(RequestVm? request) => RespondAsync(request, true);

    // Команда отклонения входящего запроса
    [RelayCommand]
    private Task DeclineAsync(RequestVm? request) => RespondAsync(request, false);

    // Обработка ответа на запрос
    private async Task RespondAsync(RequestVm? request, bool accept)
    {
        // Проверка наличия выбранного запроса
        if (request is null) return;

        string? error = null;
        await RunAsync(async () =>
        {
            // Отправка ответа на запрос
            var result = await _chat.RespondAsync(_session.User!.Id, request.Item.Id, accept);

            // Сохранение ошибки, если операция завершилась неудачно
            if (!result.Success) error = result.Error;
        });

        // Обновление списков после обработки запроса
        await ReloadAsync();

        // Отображение ошибки пользователю
        if (error is not null) ErrorMessage = error;
    }

    // Команда открытия чата по принятому запросу
    [RelayCommand]
    private void OpenChat(RequestVm? request)
    {
        // Открытие чата только для принятого запроса
        if (request is not null && request.CanOpenChat)
            OpenChatRequested?.Invoke(request.Item);
    }
}