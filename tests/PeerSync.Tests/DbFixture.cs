using Microsoft.EntityFrameworkCore;
using PeerSync.Data;
using PeerSync.Data.Entities;
using PeerSync.Models;
using PeerSync.Services;
namespace PeerSync.Tests;

// Фабрика контекстов для тестов
public sealed class TestDbFactory : IDbContextFactory<PeerSyncDbContext>
{
    private readonly DbContextOptions<PeerSyncDbContext> _options;
    public TestDbFactory(DbContextOptions<PeerSyncDbContext> options) => _options = options;
    public PeerSyncDbContext CreateDbContext() => new(_options);
}

// Тестовая база 
public sealed class DbFixture : IAsyncLifetime
{
    public const string ConnectionString =
        "Server=(localdb)\\MSSQLLocalDB;Database=PeerSync_Tests;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=5";

    public IDbContextFactory<PeerSyncDbContext> Factory { get; }

    public DbFixture()
    {
        var options = new DbContextOptionsBuilder<PeerSyncDbContext>().UseSqlServer(ConnectionString).Options;
        Factory = new TestDbFactory(options);
    }

    public async Task InitializeAsync()
    {
        await using var db = Factory.CreateDbContext();
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();   
    }

    public async Task DisposeAsync()
    {
        await using var db = Factory.CreateDbContext();
        await db.Database.EnsureDeletedAsync();
    }
}

[CollectionDefinition("db")]
public sealed class DbCollection : ICollectionFixture<DbFixture> { }

// Создание тест пользователей и справочников
public static class TestData
{
    public const string Password = "Test12345";

    // логин
    public static string Login(string prefix) => prefix + "_" + Guid.NewGuid().ToString("N")[..8];

    // Создание предмета и цели
    public static async Task<(int SubjectId, int GoalId)> AddRefsAsync(IDbContextFactory<PeerSyncDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        var subject = new Subject { Name = "Предмет " + Guid.NewGuid().ToString("N")[..8] };
        var goal = new Goal { Name = "Цель " + Guid.NewGuid().ToString("N")[..8] };
        db.Subjects.Add(subject);
        db.Goals.Add(goal);
        await db.SaveChangesAsync();
        return (subject.Id, goal.Id);
    }

    // Регистрация студента
    public static async Task<UserInfo> RegisterAsync(IAuthService auth, string prefix)
    {
        var result = await auth.RegisterAsync(Login(prefix), "Тестов Тест Тестович", Password);
        Assert.True(result.Success, result.Error);
        return result.Value!;
    }

    // Анкета - предмет, цель, свободные часы
    public static ProfileData Profile(string nickname, int subjectId, int goalId, IEnumerable<int> cells) =>
        new(nickname, 2, null, "UTC", [subjectId], [goalId], cells.ToList());
}
