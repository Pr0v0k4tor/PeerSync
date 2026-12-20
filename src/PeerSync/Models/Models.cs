using PeerSync.Data.Entities;

namespace PeerSync.Models;

// Результат операции без значения: успех либо текст ошибки для показа пользователю
public sealed class Result
{
    public bool Success { get; }
    public string? Error { get; }
    private Result(bool success, string? error) { Success = success; Error = error; }
    public static Result Ok() => new(true, null);
    public static Result Fail(string error) => new(false, error);
}

// Результат операции со значением
public sealed class Result<T>
{
    public bool Success { get; }
    public T? Value { get; }
    public string? Error { get; }
    private Result(bool success, T? value, string? error) { Success = success; Value = value; Error = error; }
    public static Result<T> Ok(T value) => new(true, value, null);
    public static Result<T> Fail(string error) => new(false, default, error);
}

// Вошедший пользователь
public sealed record UserInfo(int Id, string Email, string FullName, UserRole Role);

// Элемент справочника (предмет, цель, группа)
public sealed record RefItem(int Id, string Name);

// Элемент списка часовых поясов
public sealed record TimeZoneOption(string Id, string DisplayName);

// Данные анкеты
public sealed record ProfileData(
    string Nickname,
    int Course,
    int? GroupId,
    string TimeZoneId,
    IReadOnlyCollection<int> SubjectIds,
    IReadOnlyCollection<int> GoalIds,
    IReadOnlyCollection<int> LocalCells);

// Данные одного студента для расчёта процента (F-03)
public sealed record MatchProfile(
    int UserId,
    HashSet<int> Subjects,
    HashSet<int> Goals,
    HashSet<int> Cells);

// Состояние пары студент - кандидат для карточки ленты
public enum CardState
{
    // Запроса нет, можно отправить
    None,
    // уже отправил запрос, ждём ответа
    Sent,
    // Кандидат отправил запрос мне
    Received,
    // Запрос принят, студенты в паре
    Paired
}

// Карточка кандидата в ленте (F-04)
public sealed record CandidateCard(
    int UserId,
    string Nickname,
    int Course,
    string? GroupName,
    int Percent,
    IReadOnlyList<string> CommonSubjects,
    IReadOnlyList<string> Goals,
    string CommonSlots,
    CardState State,
    int? RequestId,
    bool WorkCompleted);

// Страница ленты (по 20 карточек)
public sealed record FeedPage(IReadOnlyList<CandidateCard> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;
}

// Запрос в списках Входящие / Исходящие
public sealed record RequestItem(
    int Id,
    int OtherUserId,
    string OtherName,
    int Percent,
    RequestStatus Status,
    DateTime CreatedAtUtc);

// Сообщение чата
public sealed record ChatMessage(int Id, int SenderUserId, string Body, DateTime SentAtUtc);

// Состояние пары студента для экрана преподавателя
public enum PairState { None, Pending, Paired }

// Фильтр списка студентов (экран преподавателя)
public sealed record TeacherFilter(string? Search, int? GroupId, int? SubjectId, PairState? State);

// Строка списка студентов (экран преподавателя)
public sealed record StudentRow(
    int UserId,
    string FullName,
    string Nickname,
    string GroupName,
    int Course,
    string Subjects,
    PairState State,
    string PairText,
    string WorkText);

// Строка списка пользователей (экран администратора)
public sealed record AdminUserRow(
    int Id,
    string Email,
    string FullName,
    UserRole Role,
    bool IsBlocked,
    string ProfileNote);

// Ответ проверки версии
public sealed record VersionInfo(string LatestVersion, bool IsNewer, string? Notice);
