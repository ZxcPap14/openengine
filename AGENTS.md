# AGENTS.md — Open Engine

Модульный 2D-движок на C# (net10.0): ECS-ядро, заменяемые подсистемы за контрактами, Lua-скрипты, D3D11/WASAPI на Windows, SDK модулей и NuGet-пакеты. Решение — `OpenEngine.sln`.

## Запуск
- `dotnet build` — сборка решения, артефакты в `artifacts/` (`UseArtifactsOutput`)
- `pwsh scripts/check.ps1` — то же, что CI: `dotnet format --verify-no-changes`, Release-сборка с `ContinuousIntegrationBuild=true`, тесты, portability, pack, бенчмарки; `-SkipTests` пропускает тесты
- `scripts\check.cmd` — тот же скрипт через `-ExecutionPolicy Bypass`
- `dotnet run --project samples/HelloSprite -- 10000 120` — сэмпл рендера спрайтов
- `dotnet run -c Release --project benchmarks/Engine.Benchmarks` — бюджеты, падает при выходе за бюджет или регрессе >10%
- `pwsh scripts/pack.ps1` — NuGet-пакеты в `artifacts/packages` + probe-сборка потребителя
- `pwsh scripts/portability.ps1` — гейт платформенных вызовов (быстрый скан исходников)

## Тесты
- `dotnet test OpenEngine.sln` — все проекты `tests/Engine.*.Tests` и `tests/*.Conformance` (`docs/status.md` фиксирует 192 теста на M0)
- `dotnet test tests/Engine.Graphics.D3D11.Tests` — golden-тесты на WARP; перегенерация только осознанно: `$env:OE_UPDATE_GOLDEN = "1"; dotnet test tests/Engine.Graphics.D3D11.Tests`
- CI (`.github/workflows/ci.yml`): `dotnet test OpenEngine.sln -c Release --no-build`
- `.github/workflows/abi.yml` — проверка хеша публичной поверхности контрактов

## Правила
- Пакуется только `src/` (`IsPackable` в `Directory.Build.props`), версия одна на все пакеты — `0.1.0`.
- `DllImport`/`LibraryImport`/`Marshal.ReleaseComObject` — только в `Engine.Platform.Windows`, `Engine.Platform.Linux`, `Engine.Graphics.D3D11`, `Engine.Audio.Wasapi` (иначе `portability.ps1` падает).
- Изменение публичных контрактов требует обновления `docs/api/contracts.hash` (`tools/ApiHashGen`).
- Модули, расширения редактора и сэмплы ссылаются только на `Engine.Contracts`, не на ядро (ADR-06).
- Формат — по `.editorconfig`; в CI с `ContinuousIntegrationBuild=true` предупреждения становятся ошибками.
- Вывод сборки — в `artifacts/`, версии NuGet централизованы в `Directory.Packages.props`.

## Известные проблемы
1. `README.md` пишет «M4 в работе», а `docs/status.md` — «M4 готово (закрыт 2026-11-02)», в работе M5.
2. `docs/project-structure.md` перечисляет `.github/workflows/golden.yml`, `bench.yml`, `release.yml` — в репозитории только `abi.yml` и `ci.yml`.
3. `docs/status.md` называет 192 теста (замер M0), но тестовые проекты M4/M5 с тех пор добавляли свои (`Engine.Scripting.Lua` — 13 тестов и др.).
