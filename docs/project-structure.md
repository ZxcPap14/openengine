# Структура репозитория и среда разработки

**Статус:** draft · 2026-10-18 · дополняет `docs/design.md` (архитектура) и манифест v0.3 (объём).

Документ фиксирует две вещи: где что лежит и в чём это собирать. Обе меняются редко и дорого, поэтому фиксируются до первого коммита.

---

## 1. Принципы структуры

1. **Один проект — одна сборка — одна причина меняться.** Нет «Engine.Common», куда складывают всё подряд.
2. **Зависимости идут вниз.** `Contracts` и `Math` не ссылаются ни на что внутри движка; ядро не ссылается на подсистемы.
3. **Редактор — отдельный исполняемый файл.** Игра не тащит ImGui и документную модель.
4. **Модули — обычные проекты в `src/`,** публикуемые как NuGet-пакеты. Отдельной папки для «модулей движка» нет: иначе появится второй класс граждан.
5. **Тесты — рядом с тем, что тестируют, по имени.** `Engine.Core.Tests` тестирует `Engine.Core`, а не «всё сразу».

---

## 2. Дерево репозитория

```
Pap14DEV/
├─ .github/
│  ├─ workflows/
│  │  ├─ ci.yml                 # сборка, тесты, форматирование, анализаторы
│  │  ├─ abi.yml                # хеш публичной поверхности контрактов
│  │  ├─ golden.yml             # golden images на WARP
│  │  ├─ bench.yml              # бенчмарки: ночью и по метке
│  │  └─ release.yml            # пакеты и GitHub Release по тегу
│  ├─ ISSUE_TEMPLATE/
│  └─ PULL_REQUEST_TEMPLATE.md
├─ .config/
│  └─ dotnet-tools.json         # локальные инструменты: docfx, api-hash
├─ artifacts/                   # вывод сборки (UseArtifactsOutput), в git не попадает
├─ benchmarks/
│  └─ Engine.Benchmarks/        # BenchmarkDotNet, бюджеты кадра и систем
├─ docs/
│  ├─ design.md
│  ├─ project-structure.md
│  ├─ status.md                 # вехи, замеры, отклонения от плана
│  ├─ scene-format.md           # бинарный формат сцен v1
│  ├─ adr/                      # ADR-файлы, когда решения выносятся из манифеста
│  ├─ guides/                  # «первая игра», «свой модуль», «замена физики»
│  ├─ api/                      # сгенерированный справочник контрактов
│  └─ assets/                   # схемы и картинки для документации
├─ samples/
│  ├─ HelloClear/               # окно и очистка кадра
│  ├─ HelloSprite/              # батчер, камера, ввод, сетка
│  ├─ HelloEcs/                 # ECS и планировщик, 10k–100k сущностей
│  ├─ HelloTiles/               # тайлмап с отсечением и анимация игрока
│  ├─ Platformer/               # приёмочная игра M2 (план)
│  └─ Isometric/                # стресс-тест сортировки и батчинга (план)
├─ src/
│  ├─ Engine.Math/
│  ├─ Engine.Contracts/
│  ├─ Engine.Core/              # ECS, планировщик, сериализация (M2)
│  ├─ Engine.Runtime/
│  ├─ Engine.Modules/
│  ├─ Engine.Platform.Windows/  # окно, ввод, XInput
│  ├─ Engine.Graphics/          # камера, батчер, отладочная сетка
│  ├─ Engine.Graphics.D3D11/    # устройство вывода и спрайтовый пайплайн
│  ├─ Engine.Physics/           # (план)
│  ├─ Engine.Physics.Minimal/   # (план)
│  ├─ Engine.Audio/             # (план)
│  ├─ Engine.UI/                # (план)
│  ├─ Engine.Scripting.Lua/     # (план)
│  └─ Engine.Editor/            # (план)
├─ templates/
│  ├─ OpenEngine.Game/          # dotnet new: пустая игра
│  └─ OpenEngine.Module/        # dotnet new: модуль с манифестом
├─ tests/
│  ├─ Engine.Core.Tests/
│  ├─ Engine.Runtime.Tests/
│  ├─ Engine.Graphics.Tests/    # null-устройство, батчинг, сетка
│  ├─ Engine.Graphics.D3D11.Tests/  # golden images на WARP
│  ├─ Engine.Platform.Windows.Tests/ # ввод без окна
│  ├─ Engine.Modules.Tests/     # загрузка и отказ по ABI
│  ├─ Engine.Physics.Conformance/  # общий пакет для всех реализаций физики (план)
│  └─ GoldenImages/             # эталонные BMP
├─ tools/
│  └─ ApiHashGen/               # хеш контрактов для CI и манифестов
├─ Directory.Build.props
├─ Directory.Build.targets
├─ Directory.Packages.props     # центральное управление версиями пакетов
├─ global.json
├─ NuGet.config
├─ OpenEngine.sln
├─ .editorconfig
├─ .gitattributes
├─ .gitignore
├─ LICENSE
├─ README.md
└─ manifest.md
```

Корень назван `Pap14DEV` по папке проекта; имя решения — `OpenEngine`, имя продукта в пакетах — `OpenEngine.*`. Рабочее имя движка можно сменить позже одним движением по `Directory.Build.props` и `Directory.Packages.props`.

---

## 3. Именование

| Что | Правило | Пример |
|---|---|---|
| Сборка и пакет | `OpenEngine.<Область>` | `OpenEngine.Runtime` |
| Корневой namespace | `OpenEngine` | `OpenEngine.Physics` |
| Проект-модуль | `Engine.<Область>` в `src/` | `src/Engine.Physics.Minimal` |
| ID модуля в манифесте | Обратный домен | `pap14.physics.minimal` |
| Тест-проект | `<Проект>.Tests` | `Engine.Core.Tests` |
| Тест-класс | `<Тип>Tests` | `ArchetypeTests` |
| Файл | Один публичный тип, имя = имя типа | `Archetype.cs` |
| Сцена | `*.scene`, экспорт — `*.scene.json` | `level01.scene` |
| Шейдер | `*.hlsl`, артефакт — `*.cso` | `sprite.hlsl` |
| Ассет-метаданные | Рядом с исходником | `player.png.meta` |

Внутри каждого проекта действует одинаковый набор папок: `Internal/` — реализация, не выходящая наружу; `Resources/` — встроенные файлы; `Diagnostics/` — счётчики и логирование. Публичные типы лежат в корне или в тематических папках по подсистеме (`Physics/`, `Graphics/`).

`Engine.Contracts` разложен по подсистемам: `Physics/`, `Graphics/`, `Audio/`, `Input/`, `Ui/`, `Scenes/`, `Modules/`, `Editor/`, `Diagnostics/`. Каждая папка — интерфейсы и структуры обмена, без реализации.

---

## 4. Внутренняя структура игрового проекта и модуля

Игровой проект (сэмпл или игра пользователя):

```
samples/Platformer/
├─ Platformer.csproj
├─ game.json              # окно, стартовая сцена, список модулей
├─ Assets/                # исходники: png, wav, ttf, *.scene, *.meta
├─ Library/               # кэш импорта, в git не попадает
└─ Content/               # приготовленный контент, в git не попадает
```

Модуль как пакет:

```
lib/net10.0/<Модуль>.dll
module.json               # id, version, abi, apiHash, dependsOn, capabilities
runtimes/win-x64/native/*.dll   # только если модулю нужен нативный код
```

Манифест `module.json` лежит рядом со сборкой модуля, а не внутри неё: загрузчик обязан прочитать и проверить его **до** загрузки кода. Установленные модули игры живут в папке `modules/<id>/` рядом с исполняемым файлом; при разработке они подставляются из вывода сборки.

---

## 5. Что попадает в git, а что нет

| Игнорируется | Почему |
|---|---|
| `bin/`, `obj/`, `artifacts/` | Вывод сборки |
| `Library/`, `Content/` в сэмплах и играх | Кэш импорта и приготовленный контент |
| `.vs/`, `.idea/`, `*.user` | Локальные настройки IDE |

| Коммитится | Примечание |
|---|---|
| `packages.lock.json` | Воспроизводимость восстановления пакетов |
| `docs/adr/*`, `docs/design.md` | Решения живут в репозитории, а не в чатах |
| Эталонные PNG в `tests/GoldenImages/` | Маленькие, нужны для сравнения |

Git LFS — точечно, только для тяжёлых исходников: `*.psd`, `*.wav`, `*.blend`. PNG, шрифты и сцены — обычным git.

---

## 6. Среда разработки

### 6.1. Базовый набор

| Компонент | Версия (проверено 18.10.2026) | Назначение |
|---|---|---|
| Windows | 10 22H2 (19045); 11 24H2+ — рекомендуется | D3D11 и WARP работают на обеих; VS 2026 требует Windows 11 |
| .NET SDK | 10.0.402 (runtime 10.0.13), установка в профиль пользователя | Без прав администратора |
| MSBuild / C# | 18.9 / C# 14 | File-scoped namespaces, primary constructors |
| Visual Studio | удалена | `net10.0` она не собирает: нужен MSBuild 18, то есть VS 2026 и Windows 11. Освобождено 15,8 ГБ |
| JetBrains Rider | не установлена | Пробовали 2024.2.6 — не подходит: внутри MSBuild 17.8 и нет TFM `net10.0`. Нужен 2025.3+, но загрузка с этого IP отдаёт HTTP 451 |
| VS Code | 1.113.0, `D:\Program_\Microsoft VS Code` | Редактор; расширения C# 2.160 и C# Dev Kit 3.40 |
| Git | 2.56.0 + git-lfs 3.8.0 | Trunk-based, DCO, LFS |
| PowerShell | 7.6.7, установка в профиль пользователя | Скрипты сборки и упаковки |
| Windows SDK | 10.0.19041 | Базовый тулчейн; внутри старый `dxc` 1.5 |
| dxc | 1.9.2609, портативный | Свежий HLSL и SM 6.6+, обновляется отдельно от SDK |
| RenderDoc | не установлена | Поставить при первой отладке кадра |
| PIX | не установлена | По желанию, для профилирования D3D11 |

Раскладка установки: .NET SDK — машинно, в `C:\Program Files\dotnet` (иначе Visual Studio и MSBuild его не находят), PowerShell 7 — в `%LOCALAPPDATA%\Programs\PowerShell\7`, dxc — в `%LOCALAPPDATA%\Programs\dxc`. `C:\Program Files\dotnet` добавлен в машинный `PATH`; пользовательская копия SDK удалена. Уже запущенные процессы (VS Code, терминалы) унаследовали старый `PATH` и требуют перезапуска.

**Ограничение платформы:** .NET 10 и Windows 10 несовместимы с Visual Studio. `net10.0` поддерживается только в VS 2026, а она требует Windows 11; VS 2022 17.14 не умеет целиться в `net10.0`, потому что SDK 10 требует MSBuild 18. Поэтому сборка — только `dotnet build` (работает на Windows 10), а редактор — VS Code с C# Dev Kit, который вызывает тот же CLI.

**Особенность сети:** на машине не работает IPv6, а Windows предпочитает его по умолчанию — из-за этого `api.nuget.org` и ряд CDN висели по 15 секунд и restore был неработоспособен. Исправлено сменой приоритета адресов: `netsh interface ipv6 set prefixpolicy ::ffff:0:0/96 60 4` (нужны права администратора, обратимо). После этого пакеты качаются за доли секунды — проверено на внешнем пакете.

Железо: 16 ГБ RAM (32 ГБ — комфортно для golden-тестов и бенчмарков), SSD, GPU с D3D11 feature level 11_0. Отдельная видеокарта не обязательна: WARP даёт программный растеризатор для CI и для машин без GPU.

### 6.2. Инструменты в репозитории

`dotnet-tools.json` фиксирует версии локальных инструментов, чтобы у всех было одинаково:

- `docfx` — генерация справочника API из XML-комментариев;
- `api-hash` (свой инструмент из `tools/`) — хеш поверхности контрактов для CI и `module.json`;
- `dotnet-format` входит в SDK, устанавливать не нужно.

### 6.3. Шейдеры

Компиляция офлайн, в репозитории: для D3D11 используется `fxc` из Windows SDK (DXBC, Shader Model 5.0), результат — `.cso`, закоммиченный рядом с `.hlsl`. `dxc` 1.9.2609 остаётся для будущих бэкендов: он выдаёт DXIL, который D3D11 не принимает, поэтому смена компилятора — не замена флага, а смена цели. Рантайм-компиляции нет: она тянет D3DCompiler, стоит миллисекунды на старте и даёт разные результаты на разных машинах. Для golden-тестов это важно.

Имена шейдерных файлов не должны содержать двухбуквенных сегментов перед расширением (`sprite.ps.cso`): MSBuild трактует `ps` как код культуры и уводит ресурс в сателлит, из-за чего в основной сборке его не оказывается. Отсюда `sprite_vertex.cso` и `sprite_pixel.cso`.

---

## 7. Конфигурация сборки

| Файл | Что задаёт |
|---|---|
| `global.json` | Версию SDK 10.0.x, `rollForward: latestFeature` |
| `Directory.Build.props` | `Nullable=enable`, `ImplicitUsings=enable`, `LangVersion=14`, `AnalysisLevel=latest-recommended`, `TreatWarningsAsErrors` в CI, `Deterministic=true` |
| `Directory.Build.targets` | SourceLink, `ContinuousIntegrationBuild` в CI, общие метаданные упаковки |
| `Directory.Packages.props` | Центральные версии: Silk.NET, SDL3, Aether, miniaudio, ImGui, xUnit, BenchmarkDotNet |
| `NuGet.config` | Единственный источник — nuget.org; в CI `RestoreLockedMode=true` |
| `.editorconfig` | Стиль C#, отступы, порядок using, правила анализаторов |
| `artifacts/` | Через `UseArtifactsOutput`: все `bin/obj` собираются в одном месте |

Версионирование — Nerdbank.GitVersioning: версия вычисляется из истории git, руками не правится. Пакеты и сборки получают одну и ту же версию. Публичный API контрактов дополнительно защищён `PublicApiAnalyzers`: файл публичной поверхности коммитится и диффится в PR.

---

## 8. Тесты и бенчмарки

| Проект | Что проверяет | Особенность |
|---|---|---|
| `Engine.Core.Tests` | Архетипы, хендлы, командный буфер, планировщик | Без GPU и окна |
| `Engine.Runtime.Tests` | Цикл, время, сцены, сохранения | Headless-хост |
| `Engine.Graphics.Tests` | Извлечение, сортировка, батчинг | Null-устройство |
| `Engine.Physics.Conformance` | Общий пакет сценариев для любой физики | Учитывает `capabilities` |
| `Engine.Modules.Abi.Tests` | Загрузка, отказ по ABI и хешу, зависимости | Собирает тестовые модули |
| `GoldenImages` | Пиксельные эталоны | WARP, детерминированный растеризатор |

Бенчмарки — отдельный проект, не тесты: `dotnet run -c Release --project benchmarks/Engine.Benchmarks`. В CI падают при регрессии больше 10% к базовой линии, хранящейся в артефактах предыдущего релиза.

---

## 9. CI

| Workflow | Триггер | Что делает |
|---|---|---|
| `ci.yml` | Каждый PR и push в main | Restore, build, тесты, `dotnet format --verify-no-changes`, анализаторы |
| `abi.yml` | PR, меняющий `Engine.Contracts` | Считает хеш поверхности, сравнивает с базой; без метки `abi-change` и ссылки на ADR — красный |
| `golden.yml` | PR в графику и рендер | Рендерит сцены на WARP, сравнивает с эталонами, при расхождении кладёт диффы в артефакты |
| `bench.yml` | Ночью и по метке `bench` | Прогон бенчмарков, сравнение с базовой линией |
| `release.yml` | Тег `v*` | Пакеты в NuGet, GitHub Release, архив редактора и сэмплов |

Раннеры — `windows-latest`: движок в v1 всё равно привязан к D3D11, а Linux-сборка ядра без графики даёт ложное чувство поддержки. Кросс-платформенность появится вместе с Vulkan-бэкендом.

---

## 10. Локальный цикл

| Задача | Команда |
|---|---|
| Восстановление и сборка | `dotnet build OpenEngine.sln -c Debug` |
| Все тесты | `dotnet test OpenEngine.sln` |
| Быстрые тесты | `dotnet test tests/Engine.Core.Tests` |
| Форматирование | `dotnet format OpenEngine.sln` |
| Сэмпл | `dotnet run --project samples/Platformer` |
| Редактор | `dotnet run --project src/Engine.Editor` |
| Бенчмарки | `dotnet run -c Release --project benchmarks/Engine.Benchmarks` |
| Справочник API | `dotnet tool run docfx docs/docfx.json` |

Цикл правки должен быть коротким: инкрементальная сборка — секунды, запуск сэмпла — до двух секунд, Hot Reload скриптов — без перезапуска процесса.

---

## 11. Соглашения

- **Ветвление:** trunk-based, короткие ветки до двух дней, PR в `main`, обязательный зелёный CI.
- **Коммиты:** Conventional Commits (`feat:`, `fix:`, `docs:`, `refactor:`, `perf:`, `test:`, `chore:`). Тип коммита определяет версию пакета.
- **Подпись вклада:** DCO (`git commit -s`), без CLA.
- **Язык:** код, имена, комментарии и XML-документация — английский; коммиты — английский; пользовательская документация — русский на v1, перевод на английский к альфе. Это единственный способ не потерять вкладчиков, не потеряв первых читателей.
- **Чек-лист PR:** затронут ли ABI контрактов; укладывается ли изменение в бюджет кадра; есть ли тест, который падал бы без правки; обновлена ли документация.

---

## 12. Чего сознательно нет

| Нет | Почему |
|---|---|
| Devcontainer / Docker | Целевая платформа — Windows с D3D11; контейнер даёт ложную воспроизводимость |
| Свой build-скрипт поверх `dotnet` | `dotnet build/test/pack` достаточно; MSBuild-магия — источник багов |
| Git submodules | Зависимости — только NuGet, с lock-файлами |
| Покрытие как гейт | Покрытие по строкам ничего не говорит о бюджетах кадра; гейт — бенчмарки и golden images |
| Монорепо-тулинг (Nx, Turborepo) | 13 проектов собираются за секунды без него |

---

## 13. Порядок первых коммитов

1. Метаданные репозитория: `LICENSE`, `README.md`, `.gitignore`, `.gitattributes`, `.editorconfig`.
2. Сборочная обвязка: `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `NuGet.config`, пустое решение.
3. `Engine.Math` и `Engine.Contracts` v0 с правилом анализаторов публичного API.
4. `Engine.Modules`: манифест, загрузчик, разрешение зависимостей, тесты ABI.
5. Headless-цикл в `Engine.Runtime` и бенчмарк-харнесс.
6. `ci.yml` и `abi.yml`.
7. Сэмпл-заготовка и первый тестовый модуль.

После седьмого шага появляется то, ради чего всё затевалось: модуль грузится, проверяется и отключается, а игра без окна уже крутит кадры в CI.

---

## 14. Открытые вопросы

| Вопрос | Когда решить |
|---|---|
| Установить Rider, если появится доступ к загрузке (бесплатен для некоммерческого) | После M1 |
| Свободен ли префикс `OpenEngine` в NuGet | До M2 |
| DocFX сразу или после альфы | До M3 |
| Упаковка шаблонов `dotnet new` как отдельного пакета | До M4 |
| Собирать ли `Math`/`Contracts`/`Core` под Linux в CI заранее | До M5 |
