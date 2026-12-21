using Microsoft.EntityFrameworkCore;
using PeerSync.Models;
using PeerSync.Data;
using PeerSync.Data.Entities;

namespace PeerSync.Services;

// Интерфейс для работы с запросами напарников и чатом
public interface IChatService
{
    // Отправляет запрос другому студенту
    Task<Result> SendRequestAsync(int fromUserId, int toUserId, CancellationToken ct = default);

    // Принимает или отклоняет входящий запрос
    Task<Result> RespondAsync(int userId, int requestId, bool accept, CancellationToken ct = default);

    // Получает входящие запросы
    Task<List<RequestItem>> GetIncomingAsync(int userId, CancellationToken ct = default);

    // Получает отправленные запросы
    Task<List<RequestItem>> GetOutgoingAsync(int userId, CancellationToken ct = default);

    // Отмечает совместную работу выполненной
    Task<Result> CompleteWorkAsync(int userId, int requestId, CancellationToken ct = default);

    // Проверяет, выполнена ли совместная работа
    Task<bool> IsWorkCompletedAsync(int userId, int requestId, CancellationToken ct = default);

    // Отправляет сообщение в чат и возвращает сохраненное сообщение
    Task<Result<ChatMessage>> SendMessageAsync(int userId, int requestId, string body, CancellationToken ct = default);

    // Загружает новые сообщения после указанного ID
    Task<List<ChatMessage>> PollMessageAsync(int userId, int requestId, int afterId, CancellationToken ct = default);
}

// Реализация запросов напарников и чата
public sealed class ChatService : IChatService
{
    // Максимальная длина сообщения
    public const int MaxMessageLength = 1000;

    // Фабрика контекстов базы данных
    private readonly IDbContextFactory<PeerSyncDbContext> _factory;

    // Сервис расчета совместимости студентов
    private readonly IMatchingService _matching;

    public ChatService(IDbContextFactory<PeerSyncDbContext> factory, IMatchingService matching)
    {
        _factory = factory;
        _matching = matching;
    }

    public async Task<Result> SendRequestAsync(int fromUserId, int toUserId, CancellationToken ct = default)
    {
        // Запрещаем отправлять запрос самому себе
        if (fromUserId == toUserId) return Result.Fail("Нельзя отправить запрос самому себе");

        await using var db = await _factory.CreateDbContextAsync(ct);

        // Проверяем, заполнена ли анкета отправителя
        bool fromHasProfile = await db.Profiles.AnyAsync(p => p.UserId == fromUserId, ct);
        if (!fromHasProfile) return Result.Fail("Сначала заполните профиль.");

        // Проверяем, существует ли доступный студент
        bool toIsActiveStudent = await db.Profiles.AnyAsync(
            p => p.UserId == toUserId && !p.User.IsBlocked && p.User.Role == UserRole.Student, ct);
        if (!toIsActiveStudent) return Result.Fail("Этот студент недоступен.");

        // Получаем предыдущие запросы между этими пользователями
        var existing = await db.MatchRequests.AsNoTracking()
            .Where(r => (r.FromUserId == fromUserId && r.ToUserId == toUserId)
                     || (r.FromUserId == toUserId && r.ToUserId == fromUserId))
            .Select(r => new { r.FromUserId, r.Status })
            .ToListAsync(ct);

        // Проверяем, не состоят ли студенты уже в паре
        if (existing.Any(r => r.Status == RequestStatus.Accepted))
            return Result.Fail("Вы уже в паре с этим студентом.");

        // Проверяем, не отправлял ли пользователь запрос ранее
        if (existing.Any(r => r.Status == RequestStatus.Pending && r.FromUserId == fromUserId))
            return Result.Fail("Запрос этому студенту уже отправлен и ждёт ответа.");

        // Проверяем, нет ли уже входящего запроса от этого студента
        if (existing.Any(r => r.Status == RequestStatus.Pending && r.FromUserId == toUserId))
            return Result.Fail("Этот студент уже отправил вам запрос. Ответьте на него во вкладке «Запросы».");

        // Рассчитываем процент совместимости студентов
        var percent = await _matching.CalcPercentAsync(fromUserId, toUserId, ct);
        if (percent is null) return Result.Fail("С этим студентом нет общих предметов.");

        // Создаём новый запрос со статусом ожидания
        db.MatchRequests.Add(new MatchRequest
        {
            FromUserId = fromUserId,
            ToUserId = toUserId,
            Status = RequestStatus.Pending,
            MatchPercent = (byte)percent.Value,
            CreatedAtUtc = DateTime.UtcNow
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Защита от повторного активного запроса через уникальный индекс БД
            return Result.Fail("Запрос этому студенту уже отправлен и ждёт ответа.");
        }

        return Result.Ok();
    }

    // Рассмотрение запроса
    public async Task<Result> RespondAsync(int userId, int requestId, bool accept, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Находим запрос, адресованный текущему пользователю
        var request = await db.MatchRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.ToUserId == userId, ct);
        if (request is null) return Result.Fail("Запрос не найден.");

        // Проверяем, что запрос еще ожидает ответа
        if (request.Status != RequestStatus.Pending) return Result.Fail("На этот запрос уже дан ответ.");

        // Устанавливаем статус принятия или отклонения
        request.Status = accept ? RequestStatus.Accepted : RequestStatus.Rejected;
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    // Получает входящие запросы
    public Task<List<RequestItem>> GetIncomingAsync(int userId, CancellationToken ct = default) =>
        LoadRequestsAsync(userId, incoming: true, ct);

    // Получает исходящие запросы
    public Task<List<RequestItem>> GetOutgoingAsync(int userId, CancellationToken ct = default) =>
        LoadRequestsAsync(userId, incoming: false, ct);

    // Загружает запросы пользователя
    private async Task<List<RequestItem>> LoadRequestsAsync(int userId, bool incoming, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // отправитель для входящих, получатель для исходящих
        if (incoming)
            return await db.MatchRequests.AsNoTracking()
                .Where(r => r.ToUserId == userId)
                .OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id)
                .Select(r => new RequestItem(
                    r.Id, r.FromUserId,
                    r.FromUser.Profile != null ? r.FromUser.Profile.Nickname : r.FromUser.FullName,
                    r.MatchPercent, r.Status, r.CreatedAtUtc))
                .ToListAsync(ct);

        return await db.MatchRequests.AsNoTracking()
            .Where(r => r.FromUserId == userId)
            .OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id)
            .Select(r => new RequestItem(
                r.Id, r.ToUserId,
                r.ToUser.Profile != null ? r.ToUser.Profile.Nickname : r.ToUser.FullName,
                r.MatchPercent, r.Status, r.CreatedAtUtc))
            .ToListAsync(ct);
    }

    // Проверяет, что пользователь является участником принятой пары
    private static Task<bool> HasAccessAsync(PeerSyncDbContext db, int userId, int requestId, CancellationToken ct) =>
        db.MatchRequests.AnyAsync(r => r.Id == requestId && r.Status == RequestStatus.Accepted
                                       && (r.FromUserId == userId || r.ToUserId == userId), ct);

    // Обработка кнопки что выполнена работа
    public async Task<Result> CompleteWorkAsync(int userId, int requestId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Находим принятую пару
        var request = await db.MatchRequests.FirstOrDefaultAsync(r => r.Id == requestId && r.Status == RequestStatus.Accepted
            && (r.FromUserId == userId || r.ToUserId == userId), ct);
        if (request is null) return Result.Fail("Пара не найдена.");

        // Если работа уже отмечена выполненной
        if (request.IsCompleted) return Result.Ok();

        // Отмечаем совместную работу выполненной
        request.IsCompleted = true;
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    // проверка завершенной работы
    public async Task<bool> IsWorkCompletedAsync(int userId, int requestId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Проверяем, отмечена ли работа выполненной для этой пары.
        return await db.MatchRequests.AnyAsync(r => r.Id == requestId && r.IsCompleted
            && (r.FromUserId == userId || r.ToUserId == userId), ct);
    }

    // Отправка сообщения
    public async Task<Result<ChatMessage>> SendMessageAsync(int userId, int requestId, string body, CancellationToken ct = default)
    {
        // Убираем пробелы 
        body = (body ?? "").Trim();

        // Проверяем, что сообщение не пустое и не превышает лимит
        if (body.Length == 0) return Result<ChatMessage>.Fail("Введите сообщение.");
        if (body.Length > MaxMessageLength) return Result<ChatMessage>.Fail("Сообщение не длиннее 1000 символов.");

        await using var db = await _factory.CreateDbContextAsync(ct);

        // Проверяем доступ к чату принятой пары
        if (!await HasAccessAsync(db, userId, requestId, ct)) return Result<ChatMessage>.Fail("Чат недоступен.");

        // Добавляем сообщение в базу данных
        var message = new Message
        {
            MatchRequestId = requestId,
            SenderUserId = userId,
            Body = body,
            SentAtUtc = DateTime.UtcNow
        };
        db.Messages.Add(message);

        await db.SaveChangesAsync(ct);
        return Result<ChatMessage>.Ok(new ChatMessage(message.Id, userId, body, message.SentAtUtc));
    }

    // Загрузка новых сообщений
    public async Task<List<ChatMessage>> PollMessageAsync(int userId, int requestId, int afterId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Проверяем доступ пользователя к чату
        if (!await HasAccessAsync(db, userId, requestId, ct)) return [];

        // Загружаем сообщения с ID больше последнего полученного
        return await db.Messages.AsNoTracking()
            .Where(m => m.MatchRequestId == requestId && m.Id > afterId)
            .OrderBy(m => m.Id)
            .Select(m => new ChatMessage(m.Id, m.SenderUserId, m.Body, m.SentAtUtc))
            .ToListAsync(ct);
    }
}