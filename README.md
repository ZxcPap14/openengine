# Open Engine

Модульный 2D-движок на C#: ECS-ядро, заменяемые подсистемы (физика, рендер, звук, ввод, UI), скрипты на Lua, загрузка модулей через манифест и `AssemblyLoadContext`.

**Статус:** M0–M4 закрыты, M5 в работе (границы платформы и X11-окно/ввод сделаны). Готовы контракты, загрузчик модулей, headless-цикл, ECS, сцены v3, тайлмапы и анимация, окно Win32, рендер D3D11, ввод, golden-тесты на WARP, физика с контрактом, двумя реализациями (минимальная AABB и адаптер Aether) и общим пакетом тестов соответствия; звук с миксером и WASAPI-выводом; действия ввода с осями, переназначением и буфером прыжка; immediate-mode UI с виджетами и маршрутизацией ввода; SDF-текст с кириллицей (`FontAtlas` + `SpriteDrawMode.SignedDistanceField`, ADR-17); Lua-скрипты с песочницей и Hot Reload; публичный SDK модулей и NuGet-пакеты. Дальше — Vulkan-бэкенд, Linux-звук и геймпад.

## Документация

- [Манифест](manifest.md) — что строим и что вычеркнуто.
- [Технический дизайн](docs/design.md) — архитектура, порядок работ.
- [Структура и среда](docs/project-structure.md) — где что лежит, чем собираем.
- [Статус](docs/status.md) — вехи, замеры, отклонения от плана.
- [Формат сцен](docs/scene-format.md) — бинарный формат v2, миграции и чужие компоненты.

## Сборка

Требуется .NET SDK 10.0.402 и Windows (D3D11 в планах рендера).

```
dotnet build
dotnet test

# Посмотреть спрайты: [количество] [кадров]
dotnet run --project samples/HelloSprite -- 10000 120

# Бюджеты: падает при выходе за бюджет или при регрессии больше 10%
dotnet run -c Release --project benchmarks/Engine.Benchmarks

# Перегенерировать golden-эталон (только осознанно)
$env:OE_UPDATE_GOLDEN = "1"; dotnet test tests/Engine.Graphics.D3D11.Tests

# Пакеты движка в artifacts/packages + проверка, что пакет собирается у потребителя
pwsh scripts/pack.ps1
```

Все артефакты сборки попадают в `artifacts/` — единая папка вместо `bin/obj` по проектам.

## Структура

```
src/          Engine.Math, Engine.Contracts, Engine.Modules, Engine.Runtime, ядро и подсистемы
samples/      HelloClear, HelloSprite, HelloEcs, HelloTiles, HelloAudio, HelloUI, Platformer
tests/        тесты и фикстуры-модули
benchmarks/   сценарии, бюджеты и базовая линия
docs/         дизайн, структура, статус, ADR
```

## Лицензия

MIT. Вклады принимаются по DCO (`git commit -s`).
