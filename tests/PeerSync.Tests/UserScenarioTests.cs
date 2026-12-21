using Microsoft.EntityFrameworkCore;
using PeerSync.Data;
using PeerSync.Data.Entities;
using PeerSync.Models;
using PeerSync.Services;

namespace PeerSync.Tests;

// ПОЛЬЗОВАТЕЛЬСКИЕ СЦЕНАРИИ
[Collection("db")]
public class UserScenarioTests
{
    // Переменные сервисов для теста
    private readonly DbFixture _fx;
    private readonly AuthService _auth;
    private readonly ProfileService _profiles;
    private readonly MatchingService _matching;
    private readonly ChatService _chat;

    // Конструктор по умолчанию
    public UserScenarioTests(DbFixture fx)
    {
        _fx = fx;
        _auth = new AuthService(fx.Factory);
        _profiles = new ProfileService(fx.Factory);
        _matching = new MatchingService(fx.Factory);
        _chat = new ChatService(fx.Factory, _matching);
    }

    // Проверка: 2 студента находят друг друга и общаются
    [Fact]
    public async Task TwoStudentsChat()
    {
        // Создание предмета и цели
        var (subjectId, goalId) = await TestData.AddRefsAsync(_fx.Factory);

        // Создание 2 студентов
        var anna = await TestData.RegisterAsync(_auth, "anna");
        var ilya = await TestData.RegisterAsync(_auth, "ilya");

        // Заполнение анкет - общий предмет, общая цель, общее время
        Assert.True((await _profiles.SaveAsync(anna.Id, TestData.Profile("Анна", subjectId, goalId, [10, 11, 12]))).Success);
        Assert.True((await _profiles.SaveAsync(ilya.Id, TestData.Profile("Илья", subjectId, goalId, [10, 11, 12]))).Success);

        // Студент1 видит Студент2 в ленте
        var feed = await _matching.GetFeedAsync(anna.Id, 1);
        // Поиск карточки студента 2
        var card = feed.Items.Single(c => c.UserId == ilya.Id);
        // Схожество
        Assert.Equal(100, card.Percent);
        Assert.Equal(CardState.None, card.State);

        // Отправка запроса
        Assert.True((await _chat.SendRequestAsync(anna.Id, ilya.Id)).Success);
        // Вторая отправка запроса
        Assert.False((await _chat.SendRequestAsync(anna.Id, ilya.Id)).Success);

        // Запрос и принятие запроса
        // Получение запроса для теста
        var incoming = (await _chat.GetIncomingAsync(ilya.Id)).Single(r => r.OtherUserId == anna.Id);
        // Схожество статуса входящего запроса
        Assert.Equal(RequestStatus.Pending, incoming.Status);
        // Принятие запроса
        Assert.True((await _chat.RespondAsync(ilya.Id, incoming.Id, accept: true)).Success);

        // Студенты пара
        var pairCard = (await _matching.GetFeedAsync(anna.Id, 1)).Items.Single(c => c.UserId == ilya.Id);
        // Схожество состояния пары
        Assert.Equal(CardState.Paired, pairCard.State);

        // Переписка
        // айди запроса
        var requestId = incoming.Id;
        // Студент 1 - сообщение
        Assert.True((await _chat.SendMessageAsync(anna.Id, requestId, "Привет")).Success);
        // Студент 2 - сообщение
        Assert.True((await _chat.SendMessageAsync(ilya.Id, requestId, "Привет")).Success);

        // Получение сообщений
        var messages = await _chat.PollMessageAsync(anna.Id, requestId, afterId: 0);
        // Схожество сообщений
        Assert.Equal(new[] { "Привет", "Привет" }, messages.Select(m => m.Body).ToArray());

        // Проверка выполненной работы
        Assert.False(await _chat.IsWorkCompletedAsync(anna.Id, requestId));
        Assert.True((await _chat.CompleteWorkAsync(ilya.Id, requestId)).Success);
        Assert.True(await _chat.IsWorkCompletedAsync(anna.Id, requestId));
    }

    // Проверка блок студент не может зайти
    [Fact]
    public async Task BlockStudent()
    {
        // Регистрация пользователя
        var user = await TestData.RegisterAsync(_auth, "blocked");
        // Проверка входа до блока
        Assert.True((await _auth.LoginAsync(user.Email, TestData.Password)).Success);

        // Админ блок студента в БД
        await using (var db = await _fx.Factory.CreateDbContextAsync())
        {
            var row = await db.Users.SingleAsync(u => u.Id == user.Id);
            row.IsBlocked = true;
            await db.SaveChangesAsync();
        }

        // Результат входа
        var result = await _auth.LoginAsync(user.Email, TestData.Password);
        // Проверка результата
        Assert.False(result.Success);
    }

    // Проверка длинное и короткое сообщение
    [Fact]
    public async Task SmallAndLongMessages ()
    {
        // Создание предмета и цели
        var (subjectId, goalId) = await TestData.AddRefsAsync(_fx.Factory);
        
        // Регистрация студента
        var a = await TestData.RegisterAsync(_auth, "msga");
        var b = await TestData.RegisterAsync(_auth, "msgb");
        
        // Заполнение анкет
        await _profiles.SaveAsync(a.Id, TestData.Profile("A", subjectId, goalId, [1]));
        await _profiles.SaveAsync(b.Id, TestData.Profile("B", subjectId, goalId, [1]));

        // Отправка запроса
        await _chat.SendRequestAsync(a.Id, b.Id);
        // Получение запроса
        var request = (await _chat.GetIncomingAsync(b.Id)).Single();
        // Принятие запроса
        await _chat.RespondAsync(b.Id, request.Id, true);

        // Отправка
        // Путое сообщение
        Assert.False((await _chat.SendMessageAsync(a.Id, request.Id, "   ")).Success);
        // Длинное сообщение
        Assert.False((await _chat.SendMessageAsync(a.Id, request.Id, new string('x', ChatService.MaxMessageLength + 1))).Success);
        // Правильное сообщение
        Assert.True((await _chat.SendMessageAsync(a.Id, request.Id, new string('x', ChatService.MaxMessageLength))).Success);
    }
}
