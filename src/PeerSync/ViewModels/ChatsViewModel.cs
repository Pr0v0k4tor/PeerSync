using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using PeerSync.Data.Entities;
using PeerSync.Models;
using PeerSync.Services;

namespace PeerSync.ViewModels;

// Список чатов
public partial class ChatsViewModel : ViewModelBase
{
    // Сервис для получения данных о чатах и запросах.
    private readonly IChatService _chat;

    // Текущая пользовательская сессия.
    private readonly UserSession _session;

    // Получает необходимые сервисы и пользовательскую сессию.
    public ChatsViewModel(IChatService chat, UserSession session)
    {
        _chat = chat;
        _session = session;
    }

    // Событие открытия выбранного чата.
    public event Action<RequestItem>? OpenChatRequested;

    // Коллекция принятых запросов, отображаемых как чаты.
    public ObservableCollection<RequestVm> Chats { get; } = [];

    // Загружает список всех принятых пар текущего пользователя.
    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            // Получает идентификатор текущего пользователя.
            var id = _session.User!.Id;

            // Получает входящие и исходящие запросы, оставляет только принятые и сортирует по дате создания.
            var items = (await _chat.GetIncomingAsync(id)).Concat(await _chat.GetOutgoingAsync(id))
                .Where(r => r.Status == RequestStatus.Accepted)
                .OrderByDescending(r => r.CreatedAtUtc);

            // Очищает старый список и добавляет актуальные чаты.
            Chats.Clear();
            foreach (var r in items) Chats.Add(new RequestVm(r, false));

            // Показывает подсказку, если принятых пар пока нет.
            InfoMessage = Chats.Count == 0
                ? "Чатов пока нет. Отправьте запрос в разделе «Напарники» или примите входящий в «Запросах»"
                : null;
        });
    }

    // Открывает чат по выбранному запросу
    [RelayCommand]
    private void OpenChat(RequestVm? request)
    {
        // Проверяет наличие запроса и вызывает событие открытия чата
        if (request is not null) OpenChatRequested?.Invoke(request.Item);
    }
}