# Модуль: манифест, ABI, загрузка

Модуль — способ добавить игре функциональность своей сборкой, не пересобирая и не форкая движок. Рабочий пример — `samples/HelloModule`: вся третья сторона, которая нужна модулю.

## Главное правило (ADR-06)

Модуль ссылается **только** на `Engine.Contracts` (и `Engine.Math`). Никаких `Engine.Core`, `Engine.UI`, `Engine.Graphics` и прочих внутренних сборок — они меняются без предупреждения, контракты — нет.

## Структура модуля

Модуль — папка с манифестом и сборкой:

```
MyModule/
├─ module.json
└─ MyModule.dll
```

## Куда класть модуль

Игра ищет модули в `modules/` рядом с исполняемым файлом (рекурсивно, каждый модуль — своя папка):

```
MyGame/dist/
├─ MyGame.exe
└─ modules/
   └─ my-module/
      ├─ module.json
      └─ MyModule.dll
```

Dev-прогон читает ту же раскладку у себя в `bin/`. Модуль не ссылается на игру: игра копирует его папку рядом с собой MSBuild-таргетом (`samples/Platformer/Platformer.csproj`, `DeployModules`), а `GameBuilder` переносит `modules/` из папки игры в `dist/` целиком. Готовый модуль можно и просто положить в `modules/` руками — манифест и DLL, больше ничего не нужно.

`module.json`:

```json
{
  "id": "my-module",
  "version": "1.0.0",
  "assembly": "MyModule.dll",
  "entryPoint": "MyModule.MyModule",
  "abi": 1,
  "apiHash": "a41913980232d05d",
  "dependsOn": [],
  "capabilities": ["what-my-module-does"],
  "budgetMs": 1.0
}
```

| Поле           | Что это                                                                             |
| -------------- | ----------------------------------------------------------------------------------- |
| `id`           | Уникальное имя; по нему ссылаются `dependsOn`                                       |
| `version`      | Версия модуля, печатается в диагностике                                             |
| `assembly`     | Имя DLL рядом с манифестом                                                          |
| `entryPoint`   | Полное имя типа, реализующего `IEngineModule`                                       |
| `abi`          | Должна совпадать с `EngineAbi.Version`; несовпадение — отказ загрузки               |
| `apiHash`      | Хеш поверхности контрактов, против которой собран модуль (см. ниже)                 |
| `dependsOn`    | Модули, загружаемые раньше этого; цикл — отказ с путём                              |
| `capabilities` | Декларация для игр и людей, загрузчиком не проверяется                              |
| `budgetMs`     | Мягкий бюджет кадра: профайлер предупреждает после двух кадров подряд с превышением |

## Код модуля

```csharp
using OpenEngine.Contracts.Modules;

namespace MyModule;

public sealed class MyModule : IEngineModule
{
    public void Register(IModuleContext context)
    {
        // Только регистрации и конфигурация. Сервисы, добавленные здесь, видны хосту
        // и модулям, инициализирующимся позже.
        context.Services.Add(new MyService());
    }

    public void Initialize(IModuleContext context)
    {
        // Все регистрации уже сделаны; можно работать.
        var service = context.Services.Get<MyService>();
    }
}
```

`IModuleContext` даёт ровно две вещи: `Services` — типизированный реестр (`Add<T>`/`Get<T>`/`TryGet<T>`, ключ — тип) и `ModuleDirectory` — папку модуля на диске (здесь лежат его данные).

## Жизненный цикл

Загрузчик делает два прохода: у всех модулей `Register`, затем у всех `Initialize`. Порядок — топологический по `dependsOn`; при равенстве — алфавитный по `id`. Один модуль = один `AssemblyLoadContext`; `Engine.Contracts`, `Engine.Math` и `Engine.Modules` резолвятся из хоста, поэтому типы контрактов не дублируются. Выгрузки модулей нет: модуль живёт до конца процесса.

## ABI и apiHash

SemVer не ловит бинарно несовместимые «минорные» правки, поэтому контракты страхуются хешем:

1. Сборка модуля: вычисли хеш поверхности контрактов и впиши в `apiHash`:
   `dotnet run --project tools/ApiHashGen` (без аргументов печатает хеш; `--check <путь>` сверяет с базой)
2. Игра при загрузке пересчитывает хеш своих контрактов и сверяет. Несовпадение — диагностика `apiHash.mismatch`, модуль не загружается.

Хеш хранится в `docs/api/contracts.hash`; CI проверяет его при каждом изменении контрактов. Обновление хеша и совместимые изменения контрактов должны идти одним коммитом. Тот же хеш зашит в `module.json` примеров (`samples/HelloModule`, откуда его копируют в игру): после правки контрактов его нужно переписать там же, иначе пример перестаёт грузиться с `apiHash.mismatch`. Опечатку ловит `SampleModuleManifestTests` в `Engine.Modules.Tests` — он сверяет каждый `module.json` в репозитории с текущим хешем.

## Диагностика, а не падение

Проблемы загрузки — это диагностические записи, игра продолжает работать без отказавшего модуля: `manifest.invalid`, `module.duplicate`, `abi.mismatch`, `apiHash.mismatch`, `assembly.missing`, `dependency.missing`, `dependency.cycle`, `entry.notFound`, `entry.notModule`, `entry.createFailed`, `module.loadFailed`, `module.registerFailed`, `module.initializeFailed`. Хост печатает их и список загруженных модулей (см. `samples/Platformer/Program.cs`).

## Подсистема, выбранная в `game.json`

Модуль не получает ECS и не строит кадровый цикл: он публикует реализацию контракта в реестр сервисов, а хост решает, какой id из `game.json` на неё указывает (ADR-20 в `manifest.md`).

```csharp
public void Register(IModuleContext context) =>
    context.Services.Add<IPhysicsWorld>(new AetherPhysicsWorld());
```

```json
{ "physics": "pap14.physics.aether" }
```

`Engine.Runtime/Hosting/SubsystemCatalog` разрешает id в таком порядке: встроенная реализация, зарегистрированная хостом (`minimal` — `Engine.Physics.Minimal`), затем загруженный модуль с этим id, который зарегистрировал `IPhysicsWorld`. Неизвестный id — ошибка с перечнем доступного: молчаливого отката на реализацию по умолчанию нет, иначе опечатка в манифесте всплыла бы как «физика почему-то не та».

Поле `physics` необязательно: без него хост берёт свою реализацию по умолчанию.

## Правила хорошего модуля

- Один интерфейс движка = минимум две реализации, иначе интерфейс не нужен (ADR-09): если ты пишешь реализацию существующего контракта (физика, аудио), она обязана проходить пакет тестов соответствия этого контракта.
- Модуль не строит собственный кадровый цикл: он регистрирует сервисы и данные; системы в фазы кадра добавляет хост.
- Не храни состояние в статике — выгрузки нет, а тестировать статику нельзя.

## Пример целиком

`samples/HelloModule/`: три файла (csproj, module.json, один класс), загружается платформером в dev-режиме и в `dist/`.
