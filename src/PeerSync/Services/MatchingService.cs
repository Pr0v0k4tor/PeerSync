using Microsoft.EntityFrameworkCore;
using PeerSync.Models;
using PeerSync.Data;
using PeerSync.Data.Entities;

namespace PeerSync.Services;

// Интерфейс сервиса подбора напарников и формирования ленты кандидатов
public interface IMatchingService
{
    // Рассчитывает процент совпадения двух профилей
    int? CalcPercent(MatchProfile a, MatchProfile b);

    // Рассчитывает процент совпадения двух студентов, загружая их данные из БД
    Task<int?> CalcPercentAsync(int userIdA, int userIdB, CancellationToken ct = default);

    // Возвращает страницу кандидатов, отсортированных по проценту совпадения
    Task<FeedPage> GetFeedAsync(int userId, int page, CancellationToken ct = default);
}

// Реализация подбора напарников по предметам, целям и свободному времени
public sealed class MatchingService : IMatchingService
{
    public const int PageSize = 20;

    // Фабрика для создания контекстов базы данных
    private readonly IDbContextFactory<PeerSyncDbContext> _factory;

    public MatchingService(IDbContextFactory<PeerSyncDbContext> factory) => _factory = factory;

    // F-03 
    // Рассчитывает процент совпадения двух профилей
    public int? CalcPercent(MatchProfile a, MatchProfile b) => Calc(a, b);

    // метод расчета процента совпадения
    public static int? Calc(MatchProfile a, MatchProfile b)
    {
        // если нет общих предметов
        if (!a.Subjects.Overlaps(b.Subjects)) return null;

        // общий процент
        decimal total = 40m * Jaccard(a.Subjects, b.Subjects)
                      + 30m * Jaccard(a.Goals, b.Goals)
                      + 30m * Jaccard(a.Cells, b.Cells);

        // округленный результат
        return (int)Math.Round(total, MidpointRounding.AwayFromZero);
    }

    // Вычисляет коэффициент Жаккара: размер пересечения множеств / размер объединения
    private static decimal Jaccard(HashSet<int> a, HashSet<int> b)
    {
        // Количество общих элементов двух множеств
        int inter = a.Count(b.Contains);
        // Количество всех уникальных элементов обоих множеств
        int union = a.Count + b.Count - inter;
        // Если оба множества пустые
        return union == 0 ? 0m : (decimal)inter / union;
    }

    // ---------- загрузка данных ----------
    // Внутренняя модель с данными профиля, необходимыми для подбора
    private sealed record Row(
        int UserId, string Nickname, int Course, string? Group, short Offset,
        List<int> Subjects, List<int> Goals, List<(int Day, int Start, int End)> Slots);

    // Формирует запрос профилей
    private static IQueryable<Profile> Students(PeerSyncDbContext db) =>
        db.Profiles.AsNoTracking().Where(p => !p.User.IsBlocked && p.User.Role == UserRole.Student);

    // загрузка профилей из бд и преобразование в Row
    private static async Task<List<Row>> LoadRowsAsync(IQueryable<Profile> query, CancellationToken ct)
    {
        // получение полей профиля
        var raw = await query.AsSplitQuery().Select(p => new
        {
            p.UserId,
            p.Nickname,
            p.Course,
            Group = p.Group != null ? p.Group.Name : null,
            p.UtcOffsetMin,
            Subjects = p.Subjects.Select(s => s.SubjectId).ToList(),
            Goals = p.Goals.Select(g => g.GoalId).ToList(),
            Slots = p.Slots.Select(s => new { s.DayOfWeek, s.StartHourUtc, s.EndHourUtc }).ToList()
        }).ToListAsync(ct);

        // преобразование данных в Row
        return raw.Select(r => new Row(
            r.UserId, r.Nickname, r.Course, r.Group, r.UtcOffsetMin, r.Subjects, r.Goals,
            r.Slots.Select(s => ((int)s.DayOfWeek, (int)s.StartHourUtc, (int)s.EndHourUtc)).ToList())).ToList();
    }

    // Преобразует Row в MatchProfile
    private static MatchProfile ToMatchProfile(Row r) => new(
        r.UserId, r.Subjects.ToHashSet(), r.Goals.ToHashSet(), SlotHelper.Expand(r.Slots));

    // Расчет процента двух студентов
    public async Task<int?> CalcPercentAsync(int userIdA, int userIdB, CancellationToken ct = default)
    {
        // контекст базы данных
        await using var db = await _factory.CreateDbContextAsync(ct);

        // профили обоих студентов.
        var rows = await LoadRowsAsync(db.Profiles.AsNoTracking().Where(p => p.UserId == userIdA || p.UserId == userIdB), ct);

        // профиль каждого студента.
        var a = rows.FirstOrDefault(r => r.UserId == userIdA);
        var b = rows.FirstOrDefault(r => r.UserId == userIdB);

        // Если профиль отсутствует
        return a is null || b is null ? null : Calc(ToMatchProfile(a), ToMatchProfile(b));
    }

    // F-04
    // Формирует страницу ленты кандидатов для текущего пользователя
    public async Task<FeedPage> GetFeedAsync(int userId, int page, CancellationToken ct = default)
    {
        // Номер страницы не меньше 1
        if (page < 1) page = 1;

        // контекст базы данных
        await using var db = await _factory.CreateDbContextAsync(ct);

        // профиль текущего пользователя
        var meRows = await LoadRowsAsync(db.Profiles.AsNoTracking().Where(p => p.UserId == userId), ct);
        var meRow = meRows.FirstOrDefault();

        // Если анкета не заполнена
        if (meRow is null) return new FeedPage([], 1, PageSize, 0);

        // Преобразуем собственный профиль в MatchProfile
        var me = ToMatchProfile(meRow);

        // Загружаем профили остальных незаблокированных студентов
        var candidates = await LoadRowsAsync(Students(db).Where(p => p.UserId != userId), ct);

        // Список кандидатов с рассчитанными процентами совпадения
        var ranked = new List<(Row Row, MatchProfile Profile, int Percent)>();

        foreach (var c in candidates)
        {
            var mp = ToMatchProfile(c);

            // Рассчитываем совместимость текущего пользователя с кандидатом
            var percent = Calc(me, mp);

            // Добавляем кандидата, если у него есть хотя бы один общий предмет
            if (percent is not null) ranked.Add((c, mp, percent.Value));
        }

        // Сортируем по проценту совпадения
        ranked = ranked.OrderByDescending(x => x.Percent).ThenBy(x => x.Row.Nickname).ToList();

        // кандидитаты для текущей страницы
        var pageItems = ranked.Skip((page - 1) * PageSize).Take(PageSize).ToList();

        // названия предметов и целей для отображения в карточках
        var subjectNames = await db.Subjects.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var goalNames = await db.Goals.AsNoTracking().ToDictionaryAsync(g => g.Id, g => g.Name, ct);

        // загрузка незавершенных запросов
        var requests = await db.MatchRequests.AsNoTracking()
            .Where(r => (r.FromUserId == userId || r.ToUserId == userId) && r.Status != RequestStatus.Rejected)
            .Select(r => new { r.Id, r.FromUserId, r.ToUserId, r.Status, r.IsCompleted })
            .ToListAsync(ct);

        // состояние взаимодействия с конкретным кандидатом
        (CardState State, int? RequestId, bool Done) InfoOf(int otherId)
        {
            var info = (State: CardState.None, RequestId: (int?)null, Done: false);

            foreach (var r in requests)
            {
                // проверка относится ли запрос к текущему пользователю и кандидату
                bool pair = (r.FromUserId == userId && r.ToUserId == otherId) || (r.FromUserId == otherId && r.ToUserId == userId);
                if (!pair) continue;

                // Если запрос принят
                if (r.Status == RequestStatus.Accepted) return (CardState.Paired, r.Id, r.IsCompleted);

                // Иначе отправлен запрос или получен
                info = (r.FromUserId == userId ? CardState.Sent : CardState.Received, null, false);
            }
            return info;
        }

        // Формируем карточки кандидатов для отображения в ленте
        var cards = pageItems.Select(x =>
        {
            // Находим общие свободные часовые ячейки двух студентов
            var commonCells = me.Cells.Intersect(x.Profile.Cells);

            // Переводим общее время в часовой пояс текущего пользователя
            var localCommon = SlotHelper.ToLocal(commonCells, meRow.Offset);

            // Получаем состояние запроса или пары с кандидатом
            var info = InfoOf(x.Row.UserId);

            return new CandidateCard(
                x.Row.UserId,
                x.Row.Nickname,
                x.Row.Course,
                x.Row.Group,
                x.Percent,

                // названия общих предметов
                me.Subjects.Intersect(x.Profile.Subjects).Select(id => subjectNames.GetValueOrDefault(id, "?")).OrderBy(n => n).ToList(),

                // названия целей кандидата
                x.Profile.Goals.Select(id => goalNames.GetValueOrDefault(id, "?")).OrderBy(n => n).ToList(),

                // Форматируем общее свободное время для отображения.
                SlotHelper.Format(localCommon),
                info.State,
                info.RequestId,
                info.Done);
        }).ToList();

        // возврат карточки, номер страницы, размер страницы и общее количество кандидатов
        return new FeedPage(cards, page, PageSize, ranked.Count);
    }
}