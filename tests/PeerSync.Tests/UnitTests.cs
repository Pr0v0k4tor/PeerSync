using PeerSync.Models;
using PeerSync.Services;
using PeerSync.ViewModels;
namespace PeerSync.Tests;

// МОДУЛЬНЫЕ ТЕСТЫ
public class UnitTests
{
    // Тест хеша и соли
    [Fact]
    public void PasswordHashCheck()
    {
        var (hash, salt) = AuthService.HashPassword("Secret123");

        // Проверка длины
        Assert.Equal(AuthService.HashSize, hash.Length);
        Assert.Equal(AuthService.SaltSize, salt.Length);
        
        // Правильный и неправильный пароль
        Assert.True(AuthService.VerifyPbkdf2("Secret123", hash, salt)); 
        Assert.False(AuthService.VerifyPbkdf2("secret123", hash, salt));  
    }

    // Проверка работы хэша
    [Fact]
    public void CheckWorkHash()
    {
        // Одинаковые пароли
        var a = AuthService.HashPassword("Secret123");
        var b = AuthService.HashPassword("Secret123");

        // Проверка "несхожести"
        Assert.NotEqual(a.Salt, b.Salt);
        Assert.NotEqual(a.Hash, b.Hash);
    }

    // Проверка работы формулы для расчета процентов
    [Fact]
    public void PercentFormula()
    {
        // id
        // предметы: 2 из 3 = 0.667 * 40 = 26.7
        // цели:     1 из 2 = 0.5 * 30 = 15
        // время:    2 из 6 = 0.333 * 30 = 10
        // всего: 51.7
        var a = new MatchProfile(1, [1, 2], [1], [1, 2, 3, 4]);
        var b = new MatchProfile(2, [1, 2, 3], [1, 2], [3, 4, 5, 6]);
        
        // Схожество
        Assert.Equal(52, MatchingService.Calc(a, b));
    }

    // Проверка, подходит или нет студент
    [Fact]
    public void CheckStudentFits()
    {
        // id, предметы, цели, время
        var a = new MatchProfile(1, [1], [1], [1, 2]);
        var b = new MatchProfile(2, [2], [1], [1, 2]);

        // Проверка что не подошел
        Assert.Null(MatchingService.Calc(a, b));
    }

    // Проверка правильного перевода UTC
    [Fact]
    public void UtcTranslateAndBack()
    {
        // [0] - вс
        // 540 - разница в минутах (9ч)
        // ячейка 159 - сб
        var utc = SlotHelper.ToUtc([0], 540);
        Assert.Contains(159, utc);

        // перевод в обратную сторону
        var local = SlotHelper.ToLocal(utc, 540);
        Assert.Contains(0, local);
    }

    // Проверка сборки 3 полей в одно ФИО
    [Fact]
    public void BuildFioFronThreeString()
    {
        // Схожество и соединение 3 полей
        Assert.Equal("Иванов Иван Иванович", AuthViewModel.JoinFullName("Иванов", "Иван", "Иванович"));
        Assert.Equal("Иванов Иван", AuthViewModel.JoinFullName(" Иванов ", "Иван", ""));   // отчество необязательно
    }
}
