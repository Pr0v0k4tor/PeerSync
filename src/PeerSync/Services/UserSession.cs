using PeerSync.Models;

namespace PeerSync.Services;

// Хранит информацию о текущем авторизованном пользователе
public sealed class UserSession
{
    // Данные текущего пользователя
    public UserInfo? User { get; private set; }

    // Показывает, выполнен ли вход в аккаунт
    public bool IsLoggedIn => User is not null;

    // Сохраняет данные после успешной авторизации
    public void SignIn(UserInfo user) => User = user;

    // Завершает сессию
    public void SignOut() => User = null;
}