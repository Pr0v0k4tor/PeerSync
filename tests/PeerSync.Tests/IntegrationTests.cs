using System.Net;
using Microsoft.EntityFrameworkCore;
using PeerSync.Data.Entities;
using PeerSync.Services;

namespace PeerSync.Tests;

// ИНТЕГРАЦИОННЫЕ ТЕСТЫ
[Collection("db")]
public class IntegrationTests
{
    // Переменные для тестов
    private readonly DbFixture _fx;
    private readonly AuthService _auth;

    public IntegrationTests(DbFixture fx)
    {
        _fx = fx;
        _auth = new AuthService(fx.Factory);
    }

    // Проверка миграции всех таблиц
    [Fact]
    public async Task MigrationAllTable()
    {
        await using var db = await _fx.Factory.CreateDbContextAsync();

        Assert.True(await db.Users.CountAsync() >= 0);
        Assert.True(await db.Profiles.CountAsync() >= 0);
        Assert.True(await db.Subjects.CountAsync() >= 0);
        Assert.True(await db.Goals.CountAsync() >= 0);
        Assert.True(await db.UserSubjects.CountAsync() >= 0);
        Assert.True(await db.UserGoals.CountAsync() >= 0);
        Assert.True(await db.Availability.CountAsync() >= 0);
        Assert.True(await db.MatchRequests.CountAsync() >= 0);
        Assert.True(await db.Messages.CountAsync() >= 0);
        Assert.True(await db.StudyGroups.CountAsync() >= 0);
    }

    // Проверка сохранения хеша
    [Fact]
    public async Task HashInBd()
    {
        // Регистрация пользователя
        var user = await TestData.RegisterAsync(_auth, "reg");

        // Подключение бд
        await using var db = await _fx.Factory.CreateDbContextAsync();
        // Пользователь из БД
        var row = await db.Users.SingleAsync(u => u.Id == user.Id);

        // Схожества
        Assert.Equal(UserRole.Student, row.Role);
        Assert.Equal(32, row.PasswordHash.Length);
        Assert.Equal(16, row.PasswordSalt.Length);
        // Пароль не хранится в хеше
        Assert.DoesNotContain(TestData.Password, Convert.ToBase64String(row.PasswordHash));

        // вход с верным и неверным паролем
        Assert.True((await _auth.LoginAsync(user.Email, TestData.Password)).Success);
        Assert.False((await _auth.LoginAsync(user.Email, "wrong-password")).Success);
    }

    // Проверка одинакого логина 2 раза
    [Fact]
    public async Task TwoLoginRegistration()
    {
        // Создание логина
        var login = TestData.Login("dup");

        // Первая и вторая регистрация
        Assert.True((await _auth.RegisterAsync(login, "Первый Студент", TestData.Password)).Success);
        Assert.False((await _auth.RegisterAsync(login, "Второй Студент", TestData.Password)).Success);

        // Подключение к бд
        await using var db = await _fx.Factory.CreateDbContextAsync();
        // Проверка одного логина в бд
        Assert.Equal(1, await db.Users.CountAsync(u => u.Email == login));
    }

    // Проверка сохранения и чтения анкеты в бд
    [Fact]
    public async Task SaveAndReadProfile()
    {
        // Предмет, цель, пользователь, анкета
        var (subjectId, goalId) = await TestData.AddRefsAsync(_fx.Factory);
        var user = await TestData.RegisterAsync(_auth, "prof");
        var profiles = new ProfileService(_fx.Factory);

        // Сохранение анкеты
        var saved = await profiles.SaveAsync(user.Id, TestData.Profile("Тест", subjectId, goalId, [5, 6, 7]));
        Assert.True(saved.Success, saved.Error);

        // Загрузка анкеты
        var loaded = await profiles.GetAsync(user.Id);
        Assert.NotNull(loaded);
        Assert.Equal("Тест", loaded!.Nickname);
        Assert.Equal(new[] { subjectId }, loaded.SubjectIds.ToArray());
        Assert.Equal(new[] { goalId }, loaded.GoalIds.ToArray());
        Assert.Equal(new[] { 5, 6, 7 }, loaded.LocalCells.OrderBy(c => c).ToArray());
    }

    // Проверка нечтения чужого чата
    [Fact]
    public async Task UnreadStrangerChat()
    {
        // Создание - предмет, цель, анкета, чат
        var (subjectId, goalId) = await TestData.AddRefsAsync(_fx.Factory);
        var profiles = new ProfileService(_fx.Factory);
        var chat = new ChatService(_fx.Factory, new MatchingService(_fx.Factory));

        // Регистрация пользователей
        var a = await TestData.RegisterAsync(_auth, "1");
        var b = await TestData.RegisterAsync(_auth, "2");
        var stranger = await TestData.RegisterAsync(_auth, "3");
        // Сохранение анкет
        foreach (var u in new[] { a, b })
            await profiles.SaveAsync(u.Id, TestData.Profile("N", subjectId, goalId, [1]));

        // Запрос и чат - начало
        await chat.SendRequestAsync(a.Id, b.Id);
        var request = (await chat.GetIncomingAsync(b.Id)).Single();
        await chat.RespondAsync(b.Id, request.Id, true);
        await chat.SendMessageAsync(a.Id, request.Id, "тест");

        // Тесты
        Assert.Single(await chat.PollMessageAsync(b.Id, request.Id, 0)); // Может читать
        Assert.Empty(await chat.PollMessageAsync(stranger.Id, request.Id, 0)); // Не может читать
        Assert.False((await chat.SendMessageAsync(stranger.Id, request.Id, "тестик")).Success); // Не может отправить
    }

    // Проверка передачи сообщения нужному пользователю
    [Fact]
    public async Task TCPSendMessage()
    {
        // Создание tcp
        using var server = new ChatRelayServer();
        Assert.True(server.TryStart(0, IPAddress.Loopback));

        // Получатель и отправитель, 
        using var sender = new ChatClient();
        using var receiver = new ChatClient();
        // Объект ожидания сообщения
        var got = new TaskCompletionSource<ChatPacket>();
        // Событие на получение пакета
        receiver.PacketReceived += p => got.TrySetResult(p);

        // Старт 2 пользователей
        sender.Start("127.0.0.1", server.Port);
        receiver.Start("127.0.0.1", server.Port);
        await WaitAsync(() => sender.IsConnected && receiver.IsConnected);

        // Назначение id пользователям
        await sender.SetUserAsync(1);
        await receiver.SetUserAsync(2);
        await WaitAsync(() => server.ClientCount == 2);
        await Task.Delay(300);   

        // Подготовка и отправка сообщения
        await sender.SendAsync(new ChatPacket
        {
            Type = "msg", ToUserId = 2, SenderUserId = 1, RequestId = 7, MessageId = 42, Body = "Тест"
        });

        // Получение пакета и тесты
        var packet = await got.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Тест", packet.Body);
        Assert.Equal(7, packet.RequestId);
        Assert.Equal(42, packet.MessageId);
    }

    // Метод для ожидания
    private static async Task WaitAsync(Func<bool> condition)
    {
        for (int i = 0; i < 100 && !condition(); i++) await Task.Delay(50);
        Assert.True(condition(), "Условие не выполнилось за 5 секунд");
    }
}
