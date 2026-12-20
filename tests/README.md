Linux, Python 3.10+, зависимости requirements.txt. Из корня запустить python -m unittest discover -s tests -v и python scripts/scan.py --history. PWA см. pwa/README.md. После сборки PWA запустить python scripts/offline_browser.py с Playwright, Chromium и OpenSSL. Тест использует временный loopback HTTPS без проверки доверия. Windows см. installer/README.md.

## Дополнительные проверки
Из корня при наличии .NET 8 выполнить `dotnet build tests/interop -c Release`, затем `PYTHONPATH=. python tests/interop/check.py` на Linux. Для проверки PowerShell 7 выполнить `pwsh -NoProfile -File tests/installer.ps1`. На Windows с Desktop Runtime и SDK .NET 8 выполнить `dotnet run --project tests/windows -c Release` для DPAPI. Все три используют синтетические данные.

В pwa выполнить `tsc --strict --noEmit --target es2022 app.ts` с TypeScript 5.9.3, `node build.mjs`, затем `python smoke.py`, `python recovery.py` и `python accessibility.py`. Chromium проверяет стили с увеличенным корневым размером шрифта. Проверка системного масштабирования Safari проводится отдельно.

Стенд авторизации и проверка транспорта обоих клиентов описаны в docs/UHTTPD_LAB.md.

Для второго движка установить WebKit своей версии Playwright. В каталоге pwa запустить последовательно smoke.py, accessibility.py и recovery.py с H1R0_BROWSER=webkit. По умолчанию выбран Chromium. Скрипты сохраняют снимки в pwa/evidence/<движок>. Та же переменная действует для scripts/offline_browser.py и scripts/uhttpd_lab.py. На Linux нужны зависимости WPE. Настройки is_mobile и has_touch используются в тестах интерфейса. Они не воспроизводят Safari целиком.

Тесты обновления запускаются из корня через `pwsh -NoProfile -File tests/installer.ps1` и `pwsh -NoProfile -File tests/update.ps1`. Обе серии используют синтетические файлы. Проверка WPF на Windows выполняется job installer в .github/workflows/windows-visual-qa.yml. Временная копия проекта намеренно завершает проверку запуска кодом 17 после отрисовки. Клиент для распространения собирается отдельно из неизменённых исходников.
