using System;
using System.Collections.Generic;
using System.Linq;

namespace H1R0.Network;

// Only fixed event identifiers cross this boundary. Do not accept exception text or user input.
internal enum Activity
{
    LinkUp, LinkDown, AlertsUnavailable, ProfileSaved, ProfileLoaded, Locked, Reading, Received, InvalidEndpoint, Overloaded, Cancelled, Unavailable, Forgotten,
    Measuring, Measured, NoReply, MeasurementFailed, Stopped, Backup, Exported, Restored, VaultFailure, PreferencesTemporary, AccessDenied, SnapshotExpired
}

internal sealed class SessionLog
{
    internal const int Limit = 100;
    readonly Queue<(DateTimeOffset Time, Activity Code)> history = new();
    public event Action? Changed;

    internal void Record(Activity code)
    {
        if (!Enum.IsDefined(code)) throw new ArgumentOutOfRangeException(nameof(code));
        if (history.Count >= Limit) history.Dequeue();
        history.Enqueue((DateTimeOffset.Now, code));
        Changed?.Invoke();
    }

    internal string[] Lines() => history.Reverse()
        .Select(item => $"{item.Time:yyyy-MM-dd HH:mm:ss zzz}  {Description(item.Code)}").ToArray();

    static string Description(Activity code) => code switch
    {
        Activity.LinkUp => "Сетевое подключение доступно",
        Activity.LinkDown => "Сетевое подключение отсутствует",
        Activity.AlertsUnavailable => "Подписка на события Windows недоступна",
        Activity.ProfileSaved => "Профиль клиента сохранён",
        Activity.ProfileLoaded => "Профиль клиента применён",
        Activity.Locked => "Provider Shield · запись на роутер запрещена",
        Activity.AccessDenied => "OpenWrt отказал в доступе",
        Activity.SnapshotExpired => "Устаревший снимок удалён",
        Activity.Reading => "Запрошен снимок OpenWrt",
        Activity.Received => "Получен снимок OpenWrt",
        Activity.InvalidEndpoint => "Адрес отклонён",
        Activity.Overloaded => "Опрос остановлен из-за нагрузки",
        Activity.Cancelled => "Чтение отменено или истёк срок ожидания",
        Activity.Unavailable => "Не удалось получить снимок",
        Activity.Forgotten => "Данные снимка очищены",
        Activity.Measuring => "Проверка задержки запущена",
        Activity.Measured => "Получены ответы шлюза",
        Activity.NoReply => "Шлюз не ответил",
        Activity.MeasurementFailed => "Измерение недоступно",
        Activity.Stopped => "Измерение отменено",
        Activity.Backup => "Копия настроек создана и проверена",
        Activity.Exported => "Ключ восстановления сохранён и проверен",
        Activity.Restored => "Настройки клиента восстановлены в сеансе",
        Activity.VaultFailure => "Операция с копией отклонена",
        Activity.PreferencesTemporary => "Не удалось сохранить настройки на диск",
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    };
}
