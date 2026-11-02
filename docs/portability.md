# Портируемость: где границы платформы

**Начато:** 2026-11-03, первый слайс M5 «После v1».
**Правило:** тот же, что у `docs/status.md` — только проверяемые факты. «Работает на Linux»
здесь не написано нигде: Linux-машины нет, есть только кросс-сборка и границы в коде.

v1 — Windows x64 с D3D11 (`manifest.md` §8). Всё, что ниже, отвечает на один вопрос: что именно
придётся написать, чтобы та же игра собралась под Linux, и что из этого уже отгорожено контрактом.

## 1. Граница сегодня

Каждая подсистема, зависящая от ОС, сидит за контрактом в `Engine.Contracts`. Слева — контракт,
в середине — единственная Windows-реализация, справа — что должен сделать порт.

| Контракт           | Windows-реализация                                                                                                                              | Что нужно для Linux                                                                                                                                            |
| ------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `IWindow`          | `Engine.Platform.Windows/Win32Window` — `user32.dll` + `kernel32.dll` через P/Invoke, окно `CreateWindowEx`, насос сообщений в `ProcessMessage` | ✅ X11: `Engine.Platform.Linux/X11Window` (`XCreateSimpleWindow`, `WM_DELETE_WINDOW`, `ConfigureNotify` → размер). Wayland — нет                               |
| `IInputSource`     | `Engine.Platform.Windows/Win32InputSource` — `WM_KEYDOWN`/`WM_MOUSEMOVE`, `xinput1_4.dll` для геймпада                                          | ✅ X11: `Engine.Platform.Linux/X11InputSource` (клавиатура, мышь, колесо; `XLookupString` — только Latin-1); геймпад (evdev/SDL) — нет, `GamepadSlotCount` = 0 |
| `IGraphicsDevice`  | `Engine.Graphics.D3D11/D3D11GraphicsDevice` — Silk.NET, DXGI swapchain, HLSL→DXBC шейдеры в `Shaders/*.cso`                                     | `Engine.Graphics.Vulkan`: swapchain, тот же батчер, SPIR-V вместо DXBC. Интерфейс — 15 методов (буферы, текстуры, пайплайны, render target, swapchain, сброс)  |
| `IAudioDevice`     | `Engine.Audio.Wasapi/WasapiAudioDevice` — `ole32.dll` и весь COM вручную, shared mode, свой render-поток                                        | ALSA/PipeWire: тот же `Mixer`, свой поток, формат float32                                                                                                      |
| `IPhysicsWorld`    | `Engine.Physics` (Aether, чистый C#) и `Engine.Physics.Minimal`                                                                                 | ничего, обе реализации платформенно-нейтральны                                                                                                                 |
| `IEngineModule`    | `Engine.Modules` — загрузка `AssemblyLoadContext`-ом                                                                                            | ничего, ABI модуля не платформенный                                                                                                                            |
| `IEditorExtension` | `Engine.Editor` + `Engine.Contracts/Editor`                                                                                                     | ничего                                                                                                                                                         |

## 2. Что уже платформенно-нейтрально

`Engine.Math`, `Engine.Contracts`, `Engine.Core` (ECS, сцены, ассеты, диагностика), `Engine.Runtime`,
`Engine.Modules`, `Engine.UI`, `Engine.Physics.Minimal`, `Engine.Physics`, `Engine.Scripting.Lua`
(MoonSharp — чистый C#), `Engine.Editor`, `Engine.Graphics` (батчер, камера, SDF-текст), `Engine.Audio`
(миксер, null-устройство, командное кольцо).

Проверено поиском по `src/`: литеральных путей с обратным слэшем нет (обратный слэш встречается только
в экранировании JSON в `SceneJsonExporter`), пути собираются через `Path.Combine` и `GameContent.PathOf`.
`LoadWatched` опрашивает `LastWriteTimeUtc`, а не Win32-уведомления, — на Linux поведение то же.

Это и есть причина выделения `Engine.Audio.Wasapi`: до него `ole32.dll` и COM лежали в одной сборке
с миксером, то есть «ядро звука» нельзя было переиспользовать на другой платформе, не таща Windows-код.

## 3. Чем граница держится

`scripts\portability.ps1` — текстовый гейт без сборки:

- `DllImport`, `LibraryImport`, `Marshal.ReleaseComObject` разрешены только в `Engine.Platform.Windows`,
  `Engine.Platform.Linux`, `Engine.Graphics.D3D11` и `Engine.Audio.Wasapi`; в любом другом файле `src/` —
  падение с путём и строкой;
- шаг входит в `scripts\check.ps1` и в CI, так что P/Invoke не может тихо переехать в ядро.

Аннотации `[SupportedOSPlatform]` этот гейт не проверяет, и это осознанно: CA1416 включён, а в CI-сборке
предупреждения становятся ошибками, поэтому анализатор сам ловит обращение к Windows-only типу из
нейтрального кода. Обратная сторона: пометить широко используемый тип нельзя, не пометив всех его
потребителей. Так уже живёт WASAPI (`WasapiAudioDevice` + его три потребителя на уровне сборки), а
`D3D11GraphicsDevice`, `Win32Window` и `Win32InputSource` пока без аннотации — их потребители (сэмплы,
тесты, редактор) её не несут, и переход на `net10.0-windows` для них — работа Linux-слайса, не этого.

## 4. Что остаётся сделать для Linux

Слайсы, в порядке зависимости:

1. `Engine.Platform.Linux` (`IWindow` + `IInputSource` на X11/Wayland) — окно и ввод на X11 сделаны
   (2026-11-03), остались геймпад и Wayland; без окна нечего показать.
2. `Engine.Graphics.Vulkan` (`IGraphicsDevice`) — самый дорогой кусок: swapchain, дескрипторы, SPIR-V-шейдеры.
   SPIR-V-пайплайн готов (2026-11-03): `scripts\compile-shaders.ps1` компилирует те же три шейдера через
   `dxc -spirv` в `src/Engine.Graphics.D3D11/Shaders/spirv/*.spv`, байткод лежит в репозитории — как `.cso`
   для DXBC. `X11Window.DisplayHandle` отдаёт X-соединение, которое Vulkan-бэкенду понадобится.
3. `Engine.Audio.Alsa` или PipeWire (`IAudioDevice`) — по образцу WASAPI.
4. `tools/GameBuilder` получил `--rid` (2026-11-03): `dotnet run --project tools/GameBuilder -- <игра> --rid win-x64`
   публикует игру под цель, `dist` несёт apphost этой цели и остаётся framework-dependent
   (`--self-contained false`, иначе SDK требует явного выбора). `game.json` не меняется. Публикация под
   `linux-x64` с этой машины не проходит: нет host-пака `Microsoft.NETCore.App.Host.linux-x64` и недоступен
   CDN пакетов — доказана только ветка `win-x64`, сама цель `linux-x64` ждёт Linux-слайса.
5. CI-джоба под Linux — сделана (2026-11-03): джоба `linux` в `ci.yml` на `ubuntu-latest` гоняет 13 наборов,
   которые не трогают Windows-API (`Core`, `Runtime`, `Modules`, `Physics`, `Physics.Minimal`,
   `Physics.Conformance`, `Audio.Conformance`, `UI`, `Scripting.Lua`, `Editor`, `Graphics`, `Benchmarks`,
   `Platform.Linux`), каждый через `restore --locked-mode` + `test -c Release`. Это первое место, где
   Linux-код исполняется, а не только компилируется; первый прогон будет на раннере GitHub.

Контракты при этом не меняются: новые backend-сборки не трогают `Engine.Contracts`, ABI-хеш и
`docs/api/contracts.hash` остаются те же.

## 5. Доказательства (2026-11-03)

| Что                             | Чем доказано                                                                                                                                                                                                                                                                                                                                 |
| ------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Engine.Audio` без Windows-кода | WASAPI вынесен в `Engine.Audio.Wasapi` (namespace и класс не менялись, `InternalsVisibleTo` для внутреннего `Mixer`); в `Engine.Audio` не осталось ни `DllImport`, ни `Marshal.ReleaseComObject`                                                                                                                                             |
| Граница держится                | `pwsh scripts\portability.ps1` → `OK: interop confined to 4 backends`; шаг в `check.ps1` и CI                                                                                                                                                                                                                                                |
| Ядро собирается под Linux       | 12 сборок `src/` без Windows-кода: `dotnet build src\<X>\<X>.csproj -c Release -r linux-x64` → 12 из 12, 0 предупреждений, 1,2–1,6 с каждая                                                                                                                                                                                                  |
| X11-бэкенд собирается под цель  | `dotnet build src\Engine.Platform.Linux\Engine.Platform.Linux.csproj -c Release -r linux-x64` → 0 предупреждений, 0 ошибок, 1,4 с                                                                                                                                                                                                            |
| ABI X11 закреплён тестами       | `tests/Engine.Platform.Linux.Tests` — 75 тестов: размеры и смещения `XEvent` (192 байт) и `XKeyEvent` (96 байт), наложение union через `MemoryMarshal`, раскладка клавиш, колесо и кнопки мыши                                                                                                                                               |
| Шейдеры компилируются в SPIR-V  | `pwsh scripts\compile-shaders.ps1` → `dxc -spirv` даёт 3 модуля (1108 / 884 / 1140 байт) в `src/Engine.Graphics.D3D11/Shaders/spirv/`; байткод в репозитории, как `.cso` для DXBC; `SpirvShaderTests` проверяет заголовок (magic `0x07230203`, версия 1.0, id bound, schema 0)                                                               |
| Всё остальное не сломалось      | Release-сборка с `ContinuousIntegrationBuild=true` — 0 предупреждений, 0 ошибок; тесты зелёные; `dotnet format --verify-no-changes` — 0                                                                                                                                                                                                      |
| GameBuilder публикует под RID   | `dotnet run --project tools/GameBuilder -c Release -- samples/Platformer --rid win-x64` → `publish: 5.5 s`, `build: … dist in 5.6 s`; в `dist/Platformer.deps.json` `runtimeTarget` = `.NETCoreApp,Version=v10.0/win-x64`, игра запускается оттуда: `Frames: 90`, модуль `hello` загружен, `script: rules.lua reloaded 0x, script errors: 0` |
| Linux-джоба заведена в CI       | `ci.yml` → джоба `linux` (`ubuntu-latest`): 13 наборов без Windows-API; локально проверено, что YAML разбирается и каждый набор восстанавливается `dotnet restore <набор> --locked-mode` без NU1004 и без правки `packages.lock.json`; сам прогон на Linux ещё не случался                                                                   |

Замер под RID переписывает `packages.lock.json` затронутых проектов (`RestorePackagesWithLockFile`),
поэтому это разовая проверка, а не шаг пайплайна: в `check.ps1` осталась только текстовая граница.

Аннотации `[SupportedOSPlatform("windows")]` ставит не гейт, а компилятор: CA1416 в этой сборке —
жёсткое правило, и `ContinuousIntegrationBuild=true` делает его ошибкой. Поэтому три реализации
(`D3D11GraphicsDevice`, `Win32Window`, `Win32InputSource`) пока без аннотации — их потребители
(сэмплы, редактор, тесты) собираются под `net10.0` без `net10.0-windows`. Аннотировать их — работа
Linux-слайса: там сэмплы и переезжают на Windows-специфичный TFM.

## 6. Границы

- Кросс-сборка под `linux-x64` доказывает только то, что код компилируется под этот RID и не тянет
  Windows-специфичных ссылок. Запуск, окно, звук и Vulkan на железной Linux-машине не проверялись:
  X-сервер ни разу не открывался, `XOpenDisplay` и насос событий живут только в коде, а не в прогоне.
  Раскладка клавиш и ABI структур проверены тестами, а не живым окном.
- SPIR-V-модули ни разу не загружались в драйвер и не проходили через `vkCreateShaderModule`: доказан
  только заголовок (валидный контейнер нужного вида). Что шейдеры работают — докажет Vulkan-пайплайн.
- `GameBuilder --rid linux-x64` не проверен: в `C:\Program Files\dotnet\packs` есть только
  `Microsoft.NETCore.App.Host.win-x64`, пакета `Microsoft.NETCore.App.Host.linux-x64` нет ни в паках, ни в
  кэше NuGet, а CDN `api.nuget.org` с этой машины отваливается по таймауту — значит, `dist` под Linux
  получит apphost только там, где этот пакет доступен.
- Linux-джоба в `ci.yml` написана, но ни разу не запускалась: на этой машине нет ни Linux, ни WSL-дистрибутива,
  так что доказательство её работоспособности — первый зелёный прогон на раннере, а не локальный замер.
- `Engine.Graphics.D3D11` и `Engine.Platform.Windows` на Linux не собираются и собираться не должны:
  их место занимают backend-сборки, а не `#if`.
- macOS не планировался дальше записи в `manifest.md` §8 (Vulkan через MoltenVK, после Linux).
