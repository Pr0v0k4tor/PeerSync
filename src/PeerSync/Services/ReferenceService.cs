using Microsoft.EntityFrameworkCore;
using PeerSync.Models;
using PeerSync.Data;
namespace PeerSync.Services;

// Получение данных из бд: предметы, цели, учебная группа

// Интерфейс для получения справочников
public interface IReferenceService
{
    // список предметов
    Task<List<RefItem>> GetSubjectsAsync(CancellationToken ct = default);

    // список целей
    Task<List<RefItem>> GetGoalsAsync(CancellationToken ct = default);

    // список учебных групп
    Task<List<RefItem>> GetGroupsAsync(CancellationToken ct = default);
}

// Реализация сервиса справочников
public sealed class ReferenceService : IReferenceService
{
    // Фабрика для создания контекста базы данных
    private readonly IDbContextFactory<PeerSyncDbContext> _factory;

    // Получаем фабрику через Dependency Injection.
    public ReferenceService(IDbContextFactory<PeerSyncDbContext> factory) => _factory = factory;

    // Загружает все предметы из базы данных
    public async Task<List<RefItem>> GetSubjectsAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Отключаем отслеживание, сортируем по названию и формируем список RefItem.
        return await db.Subjects.AsNoTracking().OrderBy(x => x.Name)
            .Select(x => new RefItem(x.Id, x.Name)).ToListAsync(ct);
    }

    // Загружает все цели из базы данных.
    public async Task<List<RefItem>> GetGoalsAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Сортируем цели и преобразуем их в RefItem.
        return await db.Goals.AsNoTracking().OrderBy(x => x.Name)
            .Select(x => new RefItem(x.Id, x.Name)).ToListAsync(ct);
    }

    // Загружает все учебные группы из базы данных
    public async Task<List<RefItem>> GetGroupsAsync(CancellationToken ct = default)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        // Сортируем группы и преобразуем их в RefItem
        return await db.StudyGroups.AsNoTracking().OrderBy(x => x.Name).Select(x => new RefItem(x.Id, x.Name)).ToListAsync(ct);
    }
}