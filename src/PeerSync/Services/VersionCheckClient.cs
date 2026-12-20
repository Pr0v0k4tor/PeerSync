using System.Text.Json;
using System.Text.Json.Serialization;
using PeerSync.Models;
using ILogger = Serilog.ILogger;

namespace PeerSync.Services;

// Сетевой компонент: получение version.json из GitHub и проверка новой версии
public sealed class VersionCheckClient
{
    // Адрес JSON-файла
    public const string DefaultUrl = "https://raw.githubusercontent.com/powolluma/PeerSync/main/version.json";

    // HttpClient выполняет HTTP-запросы к серверу
    private readonly HttpClient _http;

    // ILogger записывает информацию об успешных запросах и ошибках
    private readonly ILogger _log;

    // URL, по которому находится файл version.json
    private readonly string _url;

    // Получаем необходимые зависимости через конструктор
    public VersionCheckClient(HttpClient http, ILogger log, string url = DefaultUrl)
    {
        _http = http;
        _log = log;
        _url = url;
    }

    // Вспомогательный класс для чтения JSON-ответа от GitHub.
    private sealed class VersionDto
    {
        // Версия приложения, опубликованная в репозитории.
        [JsonPropertyName("latestVersion")] public string? LatestVersion { get; set; }

        // Дополнительное уведомление для пользователя
        [JsonPropertyName("notice")] public string? Notice { get; set; }
    }




    // Проверка новой версии и возврат версии при успешной проверке
    public async Task<VersionInfo?> CheckAsync(Version current, CancellationToken ct = default)
    {
        for (int attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                // Записываем в лог адрес запроса и номер попытки.
                _log.Information("Проверка версии: GET {Url}, попытка {Attempt}", _url, attempt);

                // GET-запрос с содержимым JSON-файла
                var json = await _http.GetStringAsync(_url, ct);

                // JSON в объект VersionDto
                var dto = JsonSerializer.Deserialize<VersionDto>(json);

                // Проверка номера последней версии
                if (dto is null || string.IsNullOrWhiteSpace(dto.LatestVersion))
                    throw new JsonException("В version.json нет поля latestVersion.");

                // Преобразование в Version и сравнение с текущей версией
                bool isNewer = Version.TryParse(dto.LatestVersion, out var latest) && latest > current;

                // Запись текущей и последней версии
                _log.Information("Версия клиента {Current}, последняя {Latest}", current, dto.LatestVersion);

                // Возарат результата
                return new VersionInfo(dto.LatestVersion, isNewer, dto.Notice);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception ex)
            {
                _log.Warning(ex, "Проверка версии не удалась (попытка {Attempt})", attempt);
            }
        }
        return null;
    }
}