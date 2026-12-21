using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PeerSync.Models;
using PeerSync.Services;
using Serilog;

namespace PeerSync.ViewModels;

// Сообщение для отображения в окне чата
public sealed class MessageVm
{
    // Заполняет данные сообщения и определяет, принадлежит ли оно текущему пользователю
    public MessageVm(ChatMessage message, bool isMine)
    {
        Id = message.Id;
        Text = message.Body;
        Time = message.SentAtUtc.ToLocalTime().ToString("dd.MM HH:mm");
        IsMine = isMine;
    }

    // Идентификатор сообщения.
    public int Id { get; }

    // Текст сообщения.
    public string Text { get; }

    // Время отправки сообщения в локальном часовом поясе.
    public string Time { get; }

    // Определяет, отправлено ли сообщение текущим пользователем.
    public bool IsMine { get; }
}

// Чат пары (F-08)
// История берётся из БД; если TCP недоступен, включается запасной опрос БД каждые 3 с
public partial class ChatViewModel : ViewModelBase, IDisposable
{
    // Максимально допустимая длина сообщения.
    public const int MaxLength = ChatService.MaxMessageLength;

    // Сервис для работы с сообщениями и чатами.
    private readonly IChatService _chat;

    // Текущая пользовательская сессия.
    private readonly UserSession _session;

    // TCP-клиент для мгновенной доставки сообщений.
    private readonly ChatClient _client;

    // Токен для остановки фонового опроса при закрытии страницы.
    private readonly CancellationTokenSource _cts = new();

    // Идентификаторы уже показанных сообщений (чтобы не показать одно дважды).
    private readonly HashSet<int> _seen = [];

    // Идентификатор собеседника.
    private int _otherUserId;

    // Идентификатор текущего запроса на создание пары.
    private int _requestId;

    // Идентификатор последнего полученного сообщения.
    private int _lastId;

    // Получает необходимые сервисы и пользовательскую сессию
    public ChatViewModel(IChatService chat, UserSession session, ChatClient client)
    {
        _chat = chat;
        _session = session;
        _client = client;
    }

    // Событие перехода назад
    public event Action? BackRequested;

    // Коллекция сообщений для отображения в чате
    public ObservableCollection<MessageVm> Messages { get; } = [];

    // Имя собеседника
    [ObservableProperty] private string _partnerName = "";

    // Текст сообщения, введённый пользователем
    [ObservableProperty] private string _draft = "";

    // Статус выполнения совместной работы; при изменении обновляется CanComplete.
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanComplete))] private bool _isWorkCompleted;

    // Определяет, доступна ли кнопка завершения работы.
    public bool CanComplete => !IsWorkCompleted;

    // Задаёт чат, который нужно открыть, и имя собеседника.
    public void Open(RequestItem request)
    {
        _requestId = request.Id;
        _otherUserId = request.OtherUserId;
        PartnerName = request.OtherName;
    }

    // Загружает состояние совместной работы и первые сообщения чата.
    public override async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            IsWorkCompleted = await _chat.IsWorkCompletedAsync(_session.User!.Id, _requestId);
            await PollOnceAsync();
        });

        // Подписка на сообщения, пришедшие по TCP
        _client.PacketReceived += OnPacketReceived;

        // Запасной опрос БД: работает только пока нет соединения с TCP-сервером
        _ = StartPollingAsync();
    }

    // Фоновый опрос новых сообщений каждые 3 секунды, пока открыта страница.
    public async Task StartPollingAsync()
    {
        // Создаёт таймер с интервалом в 3 секунды.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        try
        {
            // Повторяет опрос, пока не будет отменён токен.
            while (await timer.WaitForNextTickAsync(_cts.Token))
            {
                try
                {
                    // Если TCP работает, базу не трогаем.
                    if (_client.IsConnected) continue;

                    // Получает новые сообщения и сбрасывает ошибку при успешном опросе.
                    await PollOnceAsync();
                    if (ErrorMessage is not null) ErrorMessage = null;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Записывает ошибку в журнал и показывает сообщение пользователю.
                    Log.Warning(ex, "Опрос сообщений не удался");
                    ErrorMessage = "Нет связи с базой данных, пробуем снова…";
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Страница закрыта, фоновый опрос прекращен.
        }
    }

    // Получает новые сообщения, начиная с идентификатора последнего полученного.
    private async Task PollOnceAsync()
    {
        var newMessages = await _chat.PollMessageAsync(_session.User!.Id, _requestId, _lastId, _cts.Token);

        // Добавляет новые сообщения в коллекцию и обновляет последний идентификатор
        foreach (var m in newMessages) AddMessage(m);
    }

    // Добавляет сообщение в список, если его там ещё нет
    private void AddMessage(ChatMessage m)
    {
        if (!_seen.Add(m.Id)) return;
        Messages.Add(new MessageVm(m, m.SenderUserId == _session.User!.Id));
        if (m.Id > _lastId) _lastId = m.Id;
    }

    // Сообщение пришло по TCP
    private void OnPacketReceived(ChatPacket p)
    {
        if (p.Type != "msg" || p.RequestId != _requestId) return;

        var message = new ChatMessage(p.MessageId, p.SenderUserId, p.Body, p.SentAtUtc);
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() => AddMessage(message));
    }

    // Отправляет сообщение собеседнику
    [RelayCommand]
    private async Task SendMessageAsync()
    {
        // Получает текст сообщения и проверяет, что он не пустой.
        var text = Draft;
        if (string.IsNullOrWhiteSpace(text)) return;

        await RunAsync(async () =>
        {
            // Сохраняет сообщение в БД через сервис чатов (история).
            var result = await _chat.SendMessageAsync(_session.User!.Id, _requestId, text);
            if (!result.Success)
            {
                ErrorMessage = result.Error;
                return;
            }

            // Отправляет сообщение собеседнику по TCP 
            var m = result.Value!;
            await _client.SendAsync(new ChatPacket
            {
                Type = "msg",
                ToUserId = _otherUserId,
                RequestId = _requestId,
                MessageId = m.Id,
                SenderUserId = m.SenderUserId,
                Body = m.Body,
                SentAtUtc = m.SentAtUtc
            });

            // Очищает поле ввода и показывает свое сообщение 
            Draft = "";
            await PollOnceAsync();
        });
    }

    // Отмечает совместную работу как выполненную.
    [RelayCommand]
    private async Task CompleteWorkAsync()
    {
        await RunAsync(async () =>
        {
            // Отправляет запрос на завершение работы.
            var result = await _chat.CompleteWorkAsync(_session.User!.Id, _requestId);
            if (result.Success) IsWorkCompleted = true;
            else ErrorMessage = result.Error;
        });
    }

    // Возвращает пользователя на предыдущую страницу
    [RelayCommand]
    private void Back() => BackRequested?.Invoke();

    // Останавливает фоновый опрос при закрытии ViewModel
    public void Dispose()
    {
        _client.PacketReceived -= OnPacketReceived;
        _cts.Cancel();  
    }
}