## Windows 10/11 x64

Для сборки нужен .NET 8 SDK. На компьютере пользователя нужен .NET 8 Desktop Runtime x64.
Из корня репозитория в PowerShell соберите клиент и запустите установщик без повышения прав.

```powershell
dotnet publish desktop/H1R0.Network.csproj -c Release -r win-x64 --self-contained false -o installer/publish
python scripts/package.py installer/publish candidate.zip
```

Сохраните SHA256 манифеста из доверенной сборки отдельно. Распакуйте архив. Запустите из его корня
` .\installer\Install.ps1 -ManifestHash <SHA256> -Shortcut `.
Для portable замените -Shortcut на -Portable. Без -Destination появится диалог выбора родительской папки.
Повторная установка требует того же режима и закрытого клиента. При ошибке копирования скрипт пытается вернуть старые файлы. Сбой питания и неудачный запуск не покрыты. Проверка хэша требует доверенного источника и не заменяет подпись.
Удаление через ` .\installer\Uninstall.ps1 -Destination 'D:\Apps\H1R0.Network' ` сохраняет Data и Cache. Для переноса закройте клиент и перенесите весь каталог. Обычные настройки находятся в %LOCALAPPDATA%\H1R0.Network, portable хранит их рядом с exe. После переноса пересоздайте ярлык.
