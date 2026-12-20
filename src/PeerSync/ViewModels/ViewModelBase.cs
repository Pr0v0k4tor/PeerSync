using CommunityToolkit.Mvvm.ComponentModel;
using Serilog;
namespace PeerSync.ViewModels;

// Базовый класс страниц: индикатор загрузки, сообщения об ошибке и подсказке
// Любое исключение при операции перехватывается, пишется в журнал и показывается пользователям, приложение не падает (NF-07)
public abstract partial class ViewModelBase : ObservableObject
{
    // Выполнение операции
    [ObservableProperty] private bool _isBusy;
    // Ошибка для пользователя
    [ObservableProperty] private string? _errorMessage;
    // Информация об ошибке
    [ObservableProperty] private string? _infoMessage;

    // Первичная загрузка данных страницы. Вызывается при открытии
    public virtual Task LoadAsync() => Task.CompletedTask;

    // Выполняет операцию с индикатором загрузки и перехватом ошибок
    protected async Task RunAsync(Func<Task> action)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            // Выполнение операции
            await action();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Ошибка операции в {Page}", GetType().Name);
            ErrorMessage = "Не удалось выполнить операцию. Проверьте подключение к базе данных и повторите попытку.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
