using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ZapGui.Desktop.Services;

internal sealed class EventJournal
{
    internal sealed record Stamp(DateTimeOffset At, string Code);

    internal static readonly IReadOnlyDictionary<string, (string Level, string Source, string Text)> Events =
        new Dictionary<string, (string, string, string)>
        {
            ["trayHide"] = ("INFO", "Трей", "Окно скрыто в области уведомлений"),
            ["trayShow"] = ("INFO", "Трей", "Окно восстановлено из области уведомлений"),
            ["trayExit"] = ("INFO", "Трей", "Выход из ZapGui через меню значка"),
            ["trayError"] = ("WARNING", "Трей", "Не удалось подключить значок в области уведомлений"),
            ["testing"] = ("INFO", "Тестирование", "Начата проверка доступности HTTPS"),
            ["tested"] = ("INFO", "Тестирование", "Проверка завершена"),
            ["testCancel"] = ("INFO", "Тестирование", "Проверка отменена"),
            ["testError"] = ("ERROR", "Тестирование", "Проверка прервана или сессию не удалось восстановить"),
            ["filtersSaved"] = ("SUCCESS", "Фильтры", "Настройки сборки сохранены"),
            ["filtersUndo"] = ("INFO", "Фильтры", "Предыдущие настройки восстановлены"),
            ["filtersError"] = ("WARNING", "Фильтры", "Не удалось сохранить настройки сборки"),
            ["open"] = ("INFO", "ZapGui", "Приложение открыто"),
            ["scan"] = ("DEBUG", "Сборка", "Начата проверка папки и конфигураций"),
            ["connected"] = ("SUCCESS", "Сборка", "Сборка подключена, список конфигураций обновлён"),
            ["missing"] = ("INFO", "Сборка", "Папка ещё не выбрана"),
            ["invalid"] = ("ERROR", "Сборка", "Проверка папки не пройдена. Подробности в настройках"),
            ["folderDialog"] = ("WARNING", "Сборка", "Не удалось выбрать локальную папку"),
            ["observing"] = ("INFO", "Монитор", "Обнаружено внешнее ядро. Включено наблюдение"),
            ["blocked"] = ("WARNING", "Монитор", "Запуск недоступен. Проверьте процессы в настройках"),
            ["free"] = ("DEBUG", "Монитор", "Проверка завершена, активных ядер нет"),
            ["request"] = ("INFO", "Сессия", "Запрошен запуск конфигурации"),
            ["restart"] = ("INFO", "Сессия", "Повторный запуск после остановки"),
            ["switch"] = ("INFO", "Сессия", "Подтверждена смена конфигурации"),
            ["restore"] = ("INFO", "Сессия", "Запрошено восстановление предыдущей конфигурации"),
            ["running"] = ("SUCCESS", "Сессия", "Ядро запущено"),
            ["cancelled"] = ("INFO", "Сессия", "Запуск отменён пользователем"),
            ["stopped"] = ("INFO", "Сессия", "Сессия остановлена"),
            ["ended"] = ("WARNING", "Сессия", "Ядро завершилось вне ZapGui"),
            ["startFailed"] = ("ERROR", "Сессия", "Не удалось запустить ядро. Проверьте сообщение на главной"),
            ["stopFailed"] = ("ERROR", "Сессия", "Ошибка остановки. Проверьте состояние процессов"),
            ["rename"] = ("SUCCESS", "Конфигурации", "Сохранено пользовательское название"),
            ["reset"] = ("INFO", "Конфигурации", "Восстановлено исходное название"),
            ["star"] = ("INFO", "Конфигурации", "Конфигурация добавлена в избранное"),
            ["unstar"] = ("INFO", "Конфигурации", "Конфигурация удалена из избранного"),
            ["saveFailed"] = ("WARNING", "Данные", "Ошибка доступа к данным конфигураций")
        };

    private readonly string _file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZapGui", "logs", "events.json");
    private bool _readFailed;
    internal List<Stamp> Entries { get; } = new();

    internal void Load()
    {
        try
        {
            if (!File.Exists(_file)) return;
            if (new FileInfo(_file).Length > 131072) throw new InvalidDataException();
            var items = JsonSerializer.Deserialize<Stamp[]>(File.ReadAllText(_file)) ?? throw new JsonException();
            Entries.AddRange(items.Where(s => s != null && s.Code != null && Events.ContainsKey(s.Code)).Take(500));
        }
        catch (Exception) { _readFailed = true; }
    }

    internal bool Add(string code)
    {
        Entries.Insert(0, new Stamp(DateTimeOffset.UtcNow, code));
        if (Entries.Count > 500) Entries.RemoveAt(500);
        if (_readFailed) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(Entries));
                File.Move(temp, _file, true);
                return true;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        catch (Exception) { return false; }
    }

    internal bool Clear()
    {
        try
        {
            if (File.Exists(_file)) File.Delete(_file);
            Entries.Clear();
            _readFailed = false;
            return true;
        }
        catch (Exception) { return false; }
    }
}
