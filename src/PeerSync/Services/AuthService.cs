using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PeerSync.Models;
using PeerSync.Data;
using PeerSync.Data.Entities;
namespace PeerSync.Services;

// Интерфейс регистрации и авторизации пользователей
public interface IAuthService
{
    // Регистрирует нового студента
    Task<Result<UserInfo>> RegisterAsync(string email, string fullName, string password, CancellationToken ct = default);

    // Проверяет логин и пароль пользователя
    Task<Result<UserInfo>> LoginAsync(string email, string password, CancellationToken ct = default);
}

// Сервис регистрации и входа с безопасным хешированием паролей
public sealed partial class AuthService : IAuthService
{
    // Размер случайной соли
    public const int SaltSize = 16;

    // Размер хеша пароля
    public const int HashSize = 32;

    // Количество итераций алгоритма PBKDF2
    public const int Iterations = 600_000;

    // Минимальная длина пароля
    public const int MinPasswordLength = 8;

    // Фабрика контекстов базы данных
    private readonly IDbContextFactory<PeerSyncDbContext> _factory;

    public AuthService(IDbContextFactory<PeerSyncDbContext> factory) => _factory = factory;

    // Проверяет допустимые символы логина
    [GeneratedRegex(@"^[\p{L}\p{N}_.\-]+$")]
    private static partial Regex LoginRegex();

    // Создает хеш пароля и случайную соль
    public static (byte[] Hash, byte[] Salt) HashPassword(string password)
    {
        // Генерируем уникальную случайную соль
        var salt = RandomNumberGenerator.GetBytes(SaltSize);

        // Получаем хеш пароля с помощью PBKDF2
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);

        return (hash, salt);
    }

    // Проверяет пароль сравнением его хеша с сохраненным
    public static bool VerifyPbkdf2(string password, byte[] hash, byte[] salt)
    {
        // Повторно вычисляем хеш с сохраненной солью
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);

        // Сравниваем хеши за постоянное время
        return CryptographicOperations.FixedTimeEquals(actual, hash);
    }

    public async Task<Result<UserInfo>> RegisterAsync(string email, string fullName, string password, CancellationToken ct = default)
    {
        // Нормализуем логин и ФИО
        email = (email ?? "").Trim().ToLowerInvariant();
        fullName = (fullName ?? "").Trim();
        password ??= "";

        // Проверяем ФИО, логин и пароль
        if (fullName.Length == 0) return Result<UserInfo>.Fail("Введите ФИО.");
        if (fullName.Length > 100) return Result<UserInfo>.Fail("ФИО не длиннее 100 символов.");
        if (email.Length < 3 || email.Length > 50 || !LoginRegex().IsMatch(email))
            return Result<UserInfo>.Fail("Логин: от 3 до 50 символов, только буквы, цифры и символы _ . -");
        if (password.Length < MinPasswordLength) return Result<UserInfo>.Fail("Пароль должен содержать минимум 8 символов.");

        // контекст базы данных.
        await using var db = await _factory.CreateDbContextAsync(ct);

        // не занят ли логин.
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return Result<UserInfo>.Fail("Этот логин уже занят.");

        // хеш пароля и соль.
        var (hash, salt) = HashPassword(password);

        // запись нового пользователя.
        var user = new User
        {
            Email = email,
            FullName = fullName,
            PasswordHash = hash,
            PasswordSalt = salt,
            Role = UserRole.Student,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.Users.Add(user);

        try
        {
            // сохранение пользователя в базе данных
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // когда логин уже занят другим пользователем
            return Result<UserInfo>.Fail("Этот логин уже занят");
        }

        // данные зарегистрированного пользователя
        return Result<UserInfo>.Ok(new UserInfo(user.Id, user.Email, user.FullName, user.Role));
    }

    public async Task<Result<UserInfo>> LoginAsync(string email, string password, CancellationToken ct = default)
    {
        // Нормализуем логин
        email = (email ?? "").Trim().ToLowerInvariant();

        // Проверяем, введены ли логин и пароль
        if (email.Length == 0 || string.IsNullOrEmpty(password))
            return Result<UserInfo>.Fail("Введите логин и пароль");

        // контекст базы данных
        await using var db = await _factory.CreateDbContextAsync(ct);

        // Ищем пользователя по логину
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email, ct);

        // Проверяем существование пользователя и правильность пароля
        if (user is null || !VerifyPbkdf2(password, user.PasswordHash, user.PasswordSalt))
            return Result<UserInfo>.Fail("Неверный логин или пароль.");

        // Проверяем, не заблокирована ли учетная запись
        if (user.IsBlocked)
            return Result<UserInfo>.Fail("Учётная запись заблокирована администратором.");

        // Возвращаем данные авторизованного пользователя
        return Result<UserInfo>.Ok(new UserInfo(user.Id, user.Email, user.FullName, user.Role));
    }
}