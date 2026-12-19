Linux, Python 3.10+, зависимости requirements.txt. Из корня запустить python -m unittest discover -s tests -v и python scripts/scan.py --history. PWA см. pwa/README.md. После сборки PWA запустить python scripts/offline_browser.py с Playwright, Chromium и OpenSSL. Тест использует временный loopback HTTPS без проверки доверия. Windows см. installer/README.md.

## Дополнительные проверки
Из корня при наличии .NET 8 выполнить `dotnet build tests/interop -c Release`, затем `PYTHONPATH=. python tests/interop/check.py` на Linux. Для проверки PowerShell 7 выполнить `pwsh -NoProfile -File tests/installer.ps1`. На Windows с Desktop Runtime и SDK .NET 8 выполнить `dotnet run --project tests/windows -c Release` для DPAPI. Все три используют синтетические данные.

В pwa выполнить `tsc --strict --noEmit --target es2022 app.ts` с TypeScript 5.9.3, `node build.mjs`, затем `python smoke.py`, `python recovery.py` и `python accessibility.py`. Chromium проверяет стили с увеличенным корневым размером шрифта. Проверка системного масштабирования Safari проводится отдельно.

Стенд авторизации и проверка транспорта обоих клиентов описаны в docs/UHTTPD_LAB.md.
