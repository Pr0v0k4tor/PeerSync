namespace PeerSync.Services;

// Удаляет файлы журналов которые старше 7 дней
public static class LogCleaner
{
    public static void Clean(string directory, int keepDays)
    {
        try
        {
            // Если папки нет
            if (!Directory.Exists(directory)) return;

            // вычисление даты раньше которой файлы нужно удалить
            var limit = DateTime.UtcNow.AddDays(-keepDays);

            // перебор всех файлов log
            foreach (var file in Directory.EnumerateFiles(directory, "*.log"))
            {
                // Удаляем файлы старше срока
                if (File.GetLastWriteTimeUtc(file) < limit)
                    File.Delete(file);
            }
        }
        catch (IOException) 
        { 
        }
        catch (UnauthorizedAccessException) 
        {
        }
    }
}