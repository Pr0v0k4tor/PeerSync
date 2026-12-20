using Microsoft.EntityFrameworkCore;
using PeerSync.Models;
using PeerSync.Data;
using PeerSync.Data.Entities;
namespace PeerSync.Services;

// Интерфейс для работы с анкетой студента и его расписанием.
public interface IProfileService
{
    // анкета пользователя
    Task<ProfileData?> GetAsync(int userId, CancellationToken ct = default);
    // новая анкета или обновление текущей
    Task<Result> SaveAsync(int userId, ProfileData data, CancellationToken ct = default);
    // возврат списка часовых поясов
    IReadOnlyList<TimeZoneOption> GetTimeZones();
}

// Реализация сервиса профиля
public sealed class ProfileService : IProfileService
{
    // Фабрика для создания контекста базы данных
    private readonly IDbContextFactory<PeerSyncDbContext> _factory;

    // Получение фабрики
    public ProfileService(IDbContextFactory<PeerSyncDbContext> factory) => _factory = factory;

    // Список часовых поясов - формирование
    public IReadOnlyList<TimeZoneOption> GetTimeZones()
    {
        var now = DateTime.UtcNow;

        // Оставляем только пояса с целым часовым смещением
        return TimeZoneInfo.GetSystemTimeZones()
            .Where(z => z.GetUtcOffset(now).Minutes == 0)
            .Select(z => new TimeZoneOption(z.Id, z.DisplayName))
            .ToList();
    }

    // Загрузка анкеты из бд
    public async Task<ProfileData?> GetAsync(int userId, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var p = await db.Profiles.AsNoTracking()
            .Include(x => x.Subjects).Include(x => x.Goals).Include(x => x.Slots)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.UserId == userId, ct);

        if (p is null) return null;

        // UTC-слоты в локальные часовые ячейки
        var utcCells = SlotHelper.Expand(p.Slots.Select(s => ((int)s.DayOfWeek, (int)s.StartHourUtc, (int)s.EndHourUtc)));
        var localCells = SlotHelper.ToLocal(utcCells, p.UtcOffsetMin);

        // данные в объект ProfileData
        return new ProfileData(
            p.Nickname, p.Course, p.GroupId, p.TimeZoneId,
            p.Subjects.Select(s => s.SubjectId).ToList(),
            p.Goals.Select(g => g.GoalId).ToList(),
            localCells.ToList());
    }

    // проверка и сохранение анкеты в бд
    public async Task<Result> SaveAsync(int userId, ProfileData data, CancellationToken ct = default)
    {
        // пробелы
        var nickname = (data.Nickname ?? "").Trim();
        // корректность ввода
        if (nickname.Length == 0) return Result.Fail("Введите никнейм.");
        if (nickname.Length > 50) return Result.Fail("Никнейм не длиннее 50 символов.");
        if (data.Course is < 1 or > 6) return Result.Fail("Выберите курс.");
        if (data.SubjectIds.Count == 0) return Result.Fail("Выберите минимум один предмет.");
        if (data.GoalIds.Count == 0) return Result.Fail("Выберите минимум одну цель.");

        // выбранный часовой пояс
        TimeZoneInfo tz;
        try 
        { 
            tz = TimeZoneInfo.FindSystemTimeZoneById(data.TimeZoneId); 
        }
        catch (Exception ex) 
        when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        { 
            return Result.Fail("Выберите часовой пояс"); 
        }

        // смещение часового пояса
        int offsetMin = (int)tz.GetUtcOffset(DateTime.UtcNow).TotalMinutes;

        // проверка что сместилось на целое число
        if (offsetMin % 60 != 0) return Result.Fail("Этот часовой пояс не поддерживается, выберите другой");

        // локальное расписание пользователя в UTC
        var utcCells = SlotHelper.ToUtc(data.LocalCells, offsetMin);
        await using var db = await _factory.CreateDbContextAsync(ct);

        // проверка пользователя и что он студент
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null || user.Role != UserRole.Student) return Result.Fail("Анкету могут заполнять только студенты");

        // поиск профиля
        var profile = await db.Profiles
            .Include(x => x.Subjects).Include(x => x.Goals).Include(x => x.Slots)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.UserId == userId, ct);

        // проверка, отсутствует ли профиль
        if (profile is null)
        {
            profile = new Profile { UserId = userId };
            db.Profiles.Add(profile);
        }

        // обновление данных профиля
        profile.Nickname = nickname;
        profile.Course = (byte)data.Course;
        profile.GroupId = data.GroupId;
        profile.TimeZoneId = tz.Id;
        profile.UtcOffsetMin = (short)offsetMin;
        profile.UpdatedAtUtc = DateTime.UtcNow;

        // синхронизация данных
        var subjectIds = data.SubjectIds.ToHashSet();
        foreach (var old in profile.Subjects.Where(s => !subjectIds.Contains(s.SubjectId)).ToList())
            profile.Subjects.Remove(old);
        foreach (var id in subjectIds.Where(id => profile.Subjects.All(s => s.SubjectId != id)))
            profile.Subjects.Add(new UserSubject { SubjectId = id });

        // обновление цели пользователя
        var goalIds = data.GoalIds.ToHashSet();
        foreach (var old in profile.Goals.Where(g => !goalIds.Contains(g.GoalId)).ToList())
            profile.Goals.Remove(old);
        foreach (var id in goalIds.Where(id => profile.Goals.All(g => g.GoalId != id)))
            profile.Goals.Add(new UserGoal { GoalId = id });

        // удаление старых слотов
        var oldSlots = profile.Slots.ToList();
        db.Availability.RemoveRange(oldSlots);

        // преобразование слотов в интервал
        foreach (var (day, start, end) in SlotHelper.ToIntervals(utcCells))
            profile.Slots.Add(new Slot { DayOfWeek = (byte)day, StartHourUtc = (byte)start, EndHourUtc = (byte)end });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Result.Fail("Не удалось сохранить профиль. Проверьте выбранные значения и повторите");
        }
        return Result.Ok();
    }
}