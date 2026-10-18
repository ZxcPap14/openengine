# Open Engine

Модульный 2D-движок на C#: ECS-ядро, заменяемые подсистемы (физика, рендер, звук, ввод, UI), скрипты на Lua, загрузка модулей через манифест и `AssemblyLoadContext`.

**Статус:** M1 в работе. Готовы контракты, загрузчик модулей, headless-цикл и CPU-конвейер рендера (камера, сортировка, батчинг, null-устройство). Окно и бэкенд D3D11 — следующий шаг; движок пока не рисует.

## Документация

- [Манифест](manifest.md) — что строим и что вычеркнуто.
- [Технический дизайн](docs/design.md) — архитектура, порядок работ.
- [Структура и среда](docs/project-structure.md) — где что лежит, чем собираем.

## Сборка

Требуется .NET SDK 10.0.402 и Windows (D3D11 в планах рендера).

```
dotnet build
dotnet test

# ���������� �������: [����������] [������]
dotnet run --project samples/HelloSprite -- 10000 120

# ���������������� golden-������ (������ ���������)
$env:OE_UPDATE_GOLDEN = "1"; dotnet test tests/Engine.Graphics.D3D11.Tests
```

Все артефакты сборки попадают в `artifacts/` — единая папка вместо `bin/obj` по проектам.

## Структура

```
src/        Engine.Math, Engine.Contracts, Engine.Modules, Engine.Runtime
tests/      тесты и фикстуры-модули
docs/       дизайн, структура, ADR
```

## Лицензия

MIT. Вклады принимаются по DCO (`git commit -s`).
