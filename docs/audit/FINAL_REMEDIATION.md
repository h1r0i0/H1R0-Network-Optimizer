# Поручение №2 · реестр до 1.0

Номер R соответствует пункту поручения. Связанные исходные требования сгруппированы по проверяемому результату. Базовые свидетельства относятся к старому клиенту, не закрывают новые условия. [Исходные фрагменты](../design/annotated-review/README.md) из 63d7b0a.

ID | Требование | Источник | Приоритет | Статус | Код или граница запрета | Проверка | База доказательств | SHA базы | Осталось
---|---|---|---|---|---|---|---|---|---
R01 | Контекст и ветки | Протокол §§1–5,17–19 | P1 | IN PROGRESS | CHECKPOINT.md | git log | TEST_REPORT.md | b003fd5 | до нового SHA
R02 | Материалы и реестр | Протокол §§1–5,17–19 | P1 | IN PROGRESS | CHECKPOINT.md | git log | TEST_REPORT.md | b003fd5 | сверка изменений
R03 | Независимый аудит | Протокол §§1–5,17–19 | P1 | IN PROGRESS | CHECKPOINT.md | git log | TEST_REPORT.md | b003fd5 | повторная приёмка
R04 | Сохранение архитектуры | Протокол §§1–5,17–19 | P1 | IN PROGRESS | CHECKPOINT.md | git log | TEST_REPORT.md | b003fd5 | регрессия
R05 | Логотип | Lock v2 + аудит 1 | P1 | IN PROGRESS | desktop/Wave.cs | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R06 | Статус | Lock v2 + аудит 2 | P1 | IN PROGRESS | desktop/MainWindow.xaml | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R07 | Отступы | Lock v2 + аудит 3 | P1 | IN PROGRESS | desktop/MainWindow.xaml | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R08 | График | Lock v2 + аудит 4 | P1 | IN PROGRESS | desktop/Monitor.cs | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R09 | Плитки | Lock v2 + аудит 5 | P1 | IN PROGRESS | desktop/MainWindow.xaml.cs | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R10 | Навигация | Lock v2 + аудит 6 | P1 | IN PROGRESS | desktop/Wave.cs | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R11 | Обводка | Lock v2 + аудит 7 | P1 | IN PROGRESS | desktop/MainWindow.xaml | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R12 | Прокрутка | Lock v2 + аудит 8 | P1 | IN PROGRESS | desktop/Wave.xaml | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R13 | Устройства | Lock v2 + аудит 9 | P1 | IN PROGRESS | desktop/Pages.cs | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R14 | Настройки | Lock v2 + аудит 10 | P1 | IN PROGRESS | desktop/MainWindow.xaml.cs | VisualQA.cs | TEST_REPORT.md | b003fd5 | DPI и эксперт
R15 | Карточка роутера | Lock v2 + аудит 11 | P1 | IN PROGRESS | pwa/app.ts | pwa/accessibility.py | TEST_REPORT.md | b003fd5 | Safari iPhone 14
R16 | Список устройств | Lock v2 + аудит 12 | P1 | IN PROGRESS | pwa/app.ts | pwa/accessibility.py | TEST_REPORT.md | b003fd5 | Safari iPhone 14
R17 | Игровой режим | Lock v2 + аудит 13 | P1 | IN PROGRESS | pwa/app.ts | pwa/accessibility.py | TEST_REPORT.md | b003fd5 | Safari iPhone 14
R18 | Нижняя навигация | Lock v2 + аудит 14 | P1 | IN PROGRESS | pwa/app.ts | pwa/accessibility.py | TEST_REPORT.md | b003fd5 | Safari iPhone 14
R19 | Матрицы и состояния | ТЗ §§7–14 | P1 | IN PROGRESS | desktop/Monitor.cs | tests/router | TEST_REPORT.md | b003fd5 | диалоги и анимации
R20 | Счётчики ПК LAN WAN Wi-Fi и клиентов | ТЗ §§7–14 | P1 | IN PROGRESS | desktop/Monitor.cs | tests/router | TEST_REPORT.md | b003fd5 | источник и offload
R21 | Соседи IPv4 IPv6 DHCP ассоциации и история | ТЗ §§7–14 | P1 | IN PROGRESS | desktop/Monitor.cs | tests/router | TEST_REPORT.md | b003fd5 | свежесть и дубли
R22 | Лимиты в обе стороны и срок | ТЗ §§8,11 | P0 | NOT STARTED | src/provider_shield.py | tests/test_provider_shield.py | — | — | SQM и конфликты
R23 | Доступ блокировка отключение и отмена | ТЗ §§8,11 | P0 | NOT STARTED | src/provider_shield.py | tests/test_provider_shield.py | — | — | защита управления
R24 | Диапазоны SSID клиенты каналы мощность | ТЗ §§8,11 | P1 | IN PROGRESS | src/provider_shield.py | tests/test_provider_shield.py | TEST_REPORT.md | b003fd5 | регулятор и независимый канал
R25 | Игровой приоритет VPN Zapret | ТЗ §§8,11 | P1 | NOT STARTED | src/provider_shield.py | tests/test_provider_shield.py | — | — | нагруженный канал
R26 | Профили CAKE fq_codel offload | ТЗ §§8,11 | P1 | IN PROGRESS | src/provider_shield.py | tests/test_provider_shield.py | TEST_REPORT.md | b003fd5 | измерения R4A
R27 | Диагностика IP DNS потери jitter bufferbloat | ТЗ §§11,14 | P1 | IN PROGRESS | desktop/Latency.cs | tests/interop | TEST_REPORT.md | b003fd5 | до и после
R28 | VPN CGNAT отзыв | ТЗ §§11,14 | P1 | IN PROGRESS | desktop/Latency.cs | tests/interop | TEST_REPORT.md | b003fd5 | маршрутизация и ACL
R29 | Read-only до приёмки | ТЗ §8 | P0 | IN PROGRESS | src/rehearsal.py | tests/test_rehearsal.py | TEST_REPORT.md | b003fd5 | аппаратная проверка
R30 | Автономный watchdog | ТЗ §8 | P0 | IN PROGRESS | src/rehearsal.py | tests/test_rehearsal.py | TEST_REPORT.md | b003fd5 | загрузка OpenWrt
R31 | Защита WAN VLAN PPPoE DHCP DNS маршрутов MTU MAC reset | ТЗ §8 | P0 | IN PROGRESS | src/rehearsal.py | tests/test_rehearsal.py | TEST_REPORT.md | b003fd5 | разрешён только GET
R32 | Транзакции TTL гонки повторы | ТЗ §8 | P0 | IN PROGRESS | src/rehearsal.py | tests/test_rehearsal.py | TEST_REPORT.md | b003fd5 | реальное восстановление
R33 | Аварии память питание DNS ключ запись | ТЗ §8 | P0 | IN PROGRESS | src/rehearsal.py | tests/test_rehearsal.py | TEST_REPORT.md | b003fd5 | стенд
R34 | Зашифрованные версии конфигурации | ТЗ §9 | P0 | NOT STARTED | desktop/VaultHistory.cs | tests/windows | — | — | совместимость R4A
R35 | Vault HKDF GCM DPAPI ротация перенос | ТЗ §9 | P0 | IN PROGRESS | desktop/VaultHistory.cs | tests/windows | TEST_REPORT.md | b003fd5 | откат профиля
R36 | TLS origin JSON лимиты 401 403 отзыв | ТЗ §9 | P0 | IN PROGRESS | desktop/VaultHistory.cs | tests/windows | TEST_REPORT.md | b003fd5 | uhttpd и кеш Basic
R37 | CPU RAM задержка скорость flash TLS | ТЗ §10 | P1 | BLOCKED | src/bench.py | tests/test_bench.py | TEST_REPORT.md | b003fd5 | физические замеры
R38 | Адаптация паузы отмена гистерезис | ТЗ §10 | P1 | IN PROGRESS | src/bench.py | tests/test_bench.py | TEST_REPORT.md | b003fd5 | несколько клиентов
R39 | Lite Hybrid Minimal | ТЗ §10 | P1 | BLOCKED | src/bench.py | tests/test_bench.py | TEST_REPORT.md | b003fd5 | сопоставимые серии
R40 | Установка portable перенос ремонт удаление | ТЗ §15 | P1 | IN PROGRESS | installer/Install.ps1 | tests/installer.ps1 | TEST_REPORT.md | b003fd5 | Win10 и 11 runtime
R41 | Доверие к версии пакету откат | ТЗ §15 | P0 | IN PROGRESS | installer/Install.ps1 | tests/installer.ps1 | TEST_REPORT.md | b003fd5 | ключ издателя
R42 | Проверка загрузка отмена | ТЗ §15 | P1 | NOT STARTED | installer/Install.ps1 | tests/installer.ps1 | — | — | канал публикации
R43 | Регрессия и стабильность | ТЗ §16 | P1 | IN PROGRESS | .github/workflows/windows-visual-qa.yml | TEST_REPORT.md | TEST_REPORT.md | b003fd5 | длительная работа
R44 | Реестр действий | ТЗ §16 | P1 | NOT STARTED | .github/workflows/windows-visual-qa.yml | TEST_REPORT.md | — | — | поведенческое покрытие
R45 | Windows UI DPI клавиатура повторный запуск | ТЗ §16 | P1 | IN PROGRESS | .github/workflows/windows-visual-qa.yml | TEST_REPORT.md | TEST_REPORT.md | b003fd5 | мониторы
R46 | PWA Chromium WebKit offline | ТЗ §16 | P1 | IN PROGRESS | .github/workflows/windows-visual-qa.yml | TEST_REPORT.md | TEST_REPORT.md | b003fd5 | физический Safari
R47 | Переходы и 100 переключений | ТЗ §16 | P1 | IN PROGRESS | .github/workflows/windows-visual-qa.yml | TEST_REPORT.md | TEST_REPORT.md | b003fd5 | временные серии
R48 | Снимки и фрагменты | ТЗ §16 | P1 | IN PROGRESS | .github/workflows/windows-visual-qa.yml | TEST_REPORT.md | TEST_REPORT.md | b003fd5 | эксперт
R49 | Визуальный отчёт PDF | ТЗ §16 | P1 | NOT STARTED | .github/workflows/windows-visual-qa.yml | TEST_REPORT.md | — | — | новые кадры
R50 | Три цикла | ТЗ §16 | P1 | IN PROGRESS | .github/workflows/windows-visual-qa.yml | TEST_REPORT.md | TEST_REPORT.md | b003fd5 | стенд
R51 | Десять проверок | ТЗ §16 | P1 | IN PROGRESS | .github/workflows/windows-visual-qa.yml | TEST_REPORT.md | TEST_REPORT.md | b003fd5 | полный проход
R52 | Собственные инструменты | Протокол §§2–5,17–21 | P1 | IN PROGRESS | CODEX_HANDOFF.md | git log | TEST_REPORT.md | b003fd5 | по доступности
R53 | Экономия и локальные тесты | Протокол §§2–5,17–21 | P1 | IN PROGRESS | CODEX_HANDOFF.md | git log | TEST_REPORT.md | b003fd5 | постоянно
R54 | Трассировка | Протокол §§2–5,17–21 | P1 | IN PROGRESS | CODEX_HANDOFF.md | git log | TEST_REPORT.md | b003fd5 | обновить по SHA
R55 | Контрольные точки | Протокол §§2–5,17–21 | P1 | IN PROGRESS | CODEX_HANDOFF.md | git log | TEST_REPORT.md | b003fd5 | обновить после цикла
R56 | План аппаратной проверки | Протокол §§2–5,17–21 | P1 | IN PROGRESS | CODEX_HANDOFF.md | git log | TEST_REPORT.md | b003fd5 | доступ к стенду
R57 | Комплект лицензии инструкции SHA | Протокол §§2–5,17–21 | P1 | IN PROGRESS | CODEX_HANDOFF.md | git log | TEST_REPORT.md | b003fd5 | проверить состав
R58 | Приёмка 1.0 | Протокол §§2–5,17–21 | P0 | BLOCKED | CODEX_HANDOFF.md | git log | TEST_REPORT.md | b003fd5 | оборудование и безопасность
R59 | Запреты и защита данных | Протокол §§2–5,17–21 | P0 | IN PROGRESS | CODEX_HANDOFF.md | git log | TEST_REPORT.md | b003fd5 | постоянно
R60 | Финальный выпуск | Протокол §§2–5,17–21 | P1 | BLOCKED | CODEX_HANDOFF.md | git log | TEST_REPORT.md | b003fd5 | разрешение
