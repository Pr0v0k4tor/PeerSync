using Microsoft.EntityFrameworkCore;
using PeerSync.Models;
using PeerSync.Data;
using PeerSync.Data.Entities;

namespace PeerSync.Services;

// Интерфейс административных операций: пользователи, предметы и цели
public interface IAdminService
{
    Task<List<AdminUserRow>> GetUsersAsync(CancellationToken ct = default);
    Task<Result> SetBlockedAsync(int adminId, int userId, bool blocked, CancellationToken ct = default);
    Task<Result> AddSubjectAsync(string name, CancellationToken ct = default);
    Task<Result> DeleteSubjectAsync(int id, CancellationToken ct = default);
    Task<Result> AddGoalAsync(string name, CancellationToken ct = default);
    Task<Result> DeleteGoalAsync(int id, CancellationToken ct = default);
}

// Реализация административных операций
public sealed class AdminService : IAdminService
{
    // Через сколько дней без обновления анкета считается устаревшей
    public const int StaleDays = 30;

    // Фабрика контекстов базы данных
    private readonly IDbContextFactory<PeerSyncDbContext> _factory;
    public AdminService(IDbContextFactory<PeerSyncDbContext> factory) => _factory = factory;

    // Получает список пользователей и проверяет актуальность их анкет
    public async Task<List<AdminUserRow>> GetUsersAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Загружаем пользователей и дату последнего обновления анкеты
        var users = await db.Users.AsNoTracking().OrderBy(u => u.Role).ThenBy(u => u.FullName)
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.FullName,
                u.Role,
                u.IsBlocked,
                Updated = u.Profile != null ? (DateTime?)u.Profile.UpdatedAtUtc : null
            }).ToListAsync(ct);

        // Определяем дату, раньше которой анкета считается устаревшей
        var limit = DateTime.UtcNow.AddDays(-StaleDays);

        // Формируем строки пользователей с соответствующими примечаниями
        return users.Select(u =>
        {
            string note = u.Role != UserRole.Student ? ""
                : u.Updated is null ? "Анкета не заполнена"
                : u.Updated < limit ? "Давно не обновлялась"
                : "";
            return new AdminUserRow(u.Id, u.Email, u.FullName, u.Role, u.IsBlocked, note);
        }).ToList();
    }

    // Блокирует или разблокирует пользователя
    public async Task<Result> SetBlockedAsync(int adminId, int userId, bool blocked, CancellationToken ct = default)
    {
        // Администратор не может заблокировать самого себя
        if (adminId == userId) return Result.Fail("Нельзя заблокировать самого себя.");

        await using var db = await _factory.CreateDbContextAsync(ct);

        // Находим пользователя
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null) return Result.Fail("Пользователь не найден.");

        // Запрещаем блокировать администраторов
        if (user.Role == UserRole.Admin) return Result.Fail("Администратора заблокировать нельзя.");

        // Устанавливаем состояние блокировки
        user.IsBlocked = blocked;
        await db.SaveChangesAsync(ct);
        return Result.Ok();
    }

    // ---------- предметы ----------

    // Добавляет новый предмет в справочник
    public async Task<Result> AddSubjectAsync(string name, CancellationToken ct = default)
    {
        // Убираем пробелы по краям названия
        name = (name ?? "").Trim();

        // Проверяем корректность названия
        var error = ValidateName(name, "предмета");
        if (error is not null) return Result.Fail(error);

        await using var db = await _factory.CreateDbContextAsync(ct);

        // Проверяем, существует ли такой предмет
        if (await db.Subjects.AnyAsync(s => s.Name == name, ct)) return Result.Fail("Такой предмет уже есть.");

        // Добавляем предмет и сохраняем изменения
        db.Subjects.Add(new Subject { Name = name });
        return await SaveAsync(db, "Не удалось добавить предмет.", ct);
    }

    // Удаляет предмет, если он не используется в анкетах
    public async Task<Result> DeleteSubjectAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Ищем предмет по ID
        var subject = await db.Subjects.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (subject is null) return Result.Fail("Предмет не найден.");

        // Проверяем, используется ли предмет студентами
        int used = await db.UserSubjects.CountAsync(x => x.SubjectId == id, ct);
        if (used > 0) return Result.Fail($"Предмет выбран в анкетах студентов ({used}), удалить нельзя.");

        // Удаляем предмет и сохраняем изменения
        db.Subjects.Remove(subject);
        return await SaveAsync(db, "Не удалось удалить предмет.", ct);
    }

    // ---------- цели ----------

    // Добавляет новую цель в справочник
    public async Task<Result> AddGoalAsync(string name, CancellationToken ct = default)
    {
        // Убираем пробелы по краям названия
        name = (name ?? "").Trim();

        // Проверяем корректность названия
        var error = ValidateName(name, "цели");
        if (error is not null) return Result.Fail(error);

        await using var db = await _factory.CreateDbContextAsync(ct);

        // Проверяем, существует ли такая цель
        if (await db.Goals.AnyAsync(g => g.Name == name, ct)) return Result.Fail("Такая цель уже есть.");

        // Добавляем цель и сохраняем изменения
        db.Goals.Add(new Goal { Name = name });
        return await SaveAsync(db, "Не удалось добавить цель.", ct);
    }

    // Удаляет цель, если она не используется в анкетах
    public async Task<Result> DeleteGoalAsync(int id, CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Ищем цель по ID
        var goal = await db.Goals.FirstOrDefaultAsync(g => g.Id == id, ct);
        if (goal is null) return Result.Fail("Цель не найдена.");

        // Проверяем, выбрана ли цель студентами
        int used = await db.UserGoals.CountAsync(x => x.GoalId == id, ct);
        if (used > 0) return Result.Fail($"Цель выбрана в анкетах студентов ({used}), удалить нельзя.");

        // Удаляем цель и сохраняем изменения
        db.Goals.Remove(goal);
        return await SaveAsync(db, "Не удалось удалить цель.", ct);
    }

    // Проверяет название предмета или цели
    private static string? ValidateName(string name, string what)
    {
        if (name.Length == 0) return $"Введите название {what}.";
        if (name.Length > 100) return "Название не длиннее 100 символов.";
        return null;
    }

    // Сохраняет изменения и обрабатывает ошибки базы данных
    private static async Task<Result> SaveAsync(PeerSyncDbContext db, string failText, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return Result.Ok();
        }
        catch (DbUpdateException)
        {
            return Result.Fail(failText);
        }
    }
}