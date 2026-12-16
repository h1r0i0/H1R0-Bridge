# H1R0 Bridge Probe 0.0.1

Экспериментальный локальный прототип проверки совместимости, не полноценное приложение и не готовый установщик. Только два read-only инструмента. Не подключается к API OpenAI, не требует ключа, не открывает сетевых портов, не читает пользовательские файлы и не исполняет произвольные команды. Обычная подписка ChatGPT все равно имеет свои лимиты.

## Проверка на Windows
1. Распакуйте архив в локальную папку. Нужен уже установленный Python 3.9+ в PATH (`python --version`). Python используется только в прототипе.
2. Из этой папки в PowerShell выполните `python -m unittest discover -s tests -v`. Это проверяет локальный stdio сервер, а не аккаунт ChatGPT.
3. В актуальном ChatGPT Desktop откройте Plugins и Plugin Creator. Если есть поддержка локальных персональных плагинов, попросите подключить этот локальный пакет (`plugin.json`, `mcp.json`, `server/probe.py`) через доступный официальный механизм локального тестирования. Если предлагается только удаленный MCP или недоступна установка, остановитесь и зафиксируйте ограничение. Не публикуйте сервер и не передавайте токены.
4. В новом локальном ChatGPT/Work-чате вызовите плагин и попросите вызвать bridge_ping, затем bridge_system_summary. Проверяйте фактический вызов инструмента, а не текстовый ответ модели. Ожидается OS Windows и случайный nonce процесса.
5. Если плагин не поддерживается, сохраните текст ошибки; это не доказывает поломку сервера.

## Состав
- AGENTS.md: универсальный стандарт разработки H1R0.
- docs/PHASE_0.md: план и контрольные точки.
- plugin.json / mcp.json: экспериментальные манифесты для локального пакета.
- server/probe.py: минимальный legacy MCP stdio прототип.
- tests/test_probe.py: тесты на стандартной библиотеке.

Не импортировать как проверенный официальный плагин: реальная совместимость не подтверждена. Нет фоновой службы, голосового помощника, управления мышью, удаленного доступа и интеграции с iPhone.

## 0.0.2 — Aura Nexus и Release Gate
Исходный Python probe остается отдельной проверкой интеграции; номер его протокола и сервера не изменен. Добавлен WPF-прототип оформления на .NET 10: `dotnet run --project src/Bridge.Desktop/Bridge.Desktop.csproj` на Windows с SDK .NET 10. Умеет выбирать тему и сохранять расписание; не осуществляет реальное управление. В среде разработки нет Windows и dotnet, сборка/запуск не проверены. CI подготовлен, но не запускался. `python tools/release_gate.py --target 1.0` проверяет наличие формально отмеченных доказательств, не заменяет приемку. Сейчас намеренно возвращает NOT READY. Цель пользователя: 1.0. Существующий probe и его 9 тестов сохранены.

## 0.0.3 — цель 0.5
- `docs/PREFLIGHT.md`: согласованные параметры проекта; новые глобальные правила в AGENTS.md.
- `src/Bridge.Core`: временные локальные разрешения, отзыв, игровой запрет, движок chord (пока без нативного источника событий). `dotnet run --project src/Bridge.Core.Tests` на SDK 10; тесты C# подготовлены, в текущей среде не запущены.
- WPF: локальная диагностика, выбор файла для просмотра свойств, ручное сохранение PNG основного экрана без перезаписи. Не проверено на Windows. Игровой режим пока ручной, не автоматический; перед запуском игры отключайте приложение. GDI-захват временный, не финальный Windows Graphics Capture.
- `python remote/server.py`: адаптивная локальная панель по адресу, показанному в терминале; временный токен вводится вручную. Только loopback, только чтение ОС и отзыв сессии, не выставлять в сеть. Не является рабочим удаленным доступом с iPhone, не подключает ChatGPT. Токен живет 15 минут, новый — после перезапуска. Темы в браузере независимы от WPF.
- `python -m unittest discover -s tests -v`: проверки Python. `python tools/release_gate.py`: цель 0.5, статус NOT READY намеренный.
- До 0.5 еще требуются интеграция Plus, нативные бинды, полноценный захват и управление, безопасные файлы/терминал/ADB, полноценный интерфейс, частное HTTPS-соединение и проверка на iPhone. Этапы 0.6+ не начинались. Нет бинарной сборки.

## 0.0.5 — двойная приёмка
Цель 1.0; текущий статус NOT READY. Нативный наблюдатель биндов, исправления мобильной сессии, диагностика ADB и защита финальной приёмки остаются предварительными исходниками. Отдельная серия 10/10 для оптимизации: `docs/PERFORMANCE.md`, `tools/performance_gate.py`. Бюджеты предварительные; реальная сборка Windows, iPhone и ChatGPT Plus не подтверждены. UI-скриншоты — Chromium с тестовыми ответами, не реальное мобильное подключение.

## 0.0.6 — Git migration and hardening
Local Git history imports snapshots 0.0.1–0.0.5; role branches are prepared. Security changes reject ambiguous authorization/origin/length headers; the functional acceptance ledger rejects reused evidence across all events. Windows CI triggers are limited to integration branches/PRs. The 64 Python tests passed locally; full Windows/iPhone/Plus validation remains blocked. No remote repository or remote CI run is confirmed. See docs/GIT_WORKFLOW.md and docs/TEST_REPORT_006.txt.

## Public repository migration
This branch imports the available 0.0.6 text-source snapshot. The old local Git history is not yet reproduced on GitHub. Images are migrated separately. CI on the remote snapshot and real-device validation are pending. Do not treat this as a release.
