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

// Чат пары (F-08). Новые сообщения подтягиваются фоновым опросом каждые 3с 
public partial class ChatViewModel : ViewModelBase, IDisposable
{
    // Максимально допустимая длина сообщения.
    public const int MaxLength = ChatService.MaxMessageLength;

    // Сервис для работы с сообщениями и чатами.
    private readonly IChatService _chat;

    // Текущая пользовательская сессия.
    private readonly UserSession _session;

    // Токен для остановки фонового опроса при закрытии страницы.
    private readonly CancellationTokenSource _cts = new();

    // Идентификатор текущего запроса на создание пары.
    private int _requestId;

    // Идентификатор последнего полученного сообщения.
    private int _lastId;

    // Получает необходимые сервисы и пользовательскую сессию.
    public ChatViewModel(IChatService chat, UserSession session)
    {
        _chat = chat;
        _session = session;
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

        // Запускает фоновый опрос новых сообщений.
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

        // Добавляет новые сообщения в коллекцию и обновляет последний идентификатор.
        foreach (var m in newMessages)
        {
            Messages.Add(new MessageVm(m, m.SenderUserId == _session.User.Id));
            _lastId = m.Id;
        }
    }

    // Отправляет сообщение собеседнику.
    [RelayCommand]
    private async Task SendMessageAsync()
    {
        // Получает текст сообщения и проверяет, что он не пустой.
        var text = Draft;
        if (string.IsNullOrWhiteSpace(text)) return;

        await RunAsync(async () =>
        {
            // Отправляет сообщение через сервис чатов.
            var result = await _chat.SendMessageAsync(_session.User!.Id, _requestId, text);
            if (!result.Success)
            {
                ErrorMessage = result.Error;
                return;
            }

            // Очищает поле ввода и загружает отправленное сообщение.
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

    // Возвращает пользователя на предыдущую страницу.
    [RelayCommand]
    private void Back() => BackRequested?.Invoke();

    // Останавливает фоновый опрос при закрытии ViewModel.
    public void Dispose()
    {
        _cts.Cancel();   // CancellationTokenSource не освобождаем: опрос может ещё читать Token
    }
}