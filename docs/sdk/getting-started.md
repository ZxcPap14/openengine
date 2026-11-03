# Игра на Open Engine: с нуля до окна

Гайд для внешнего разработчика: игра собирается и запускается по этому документу, исходники ядра читать не нужно. Рабочие примеры — `samples/Isometry` (минимальный) и `samples/Platformer` (полный, со скриптами и модулями).

## Что нужно

- .NET 10 SDK, Windows (рендер — D3D11, ввод — Win32/XInput).
- Пакеты движка: `pwsh scripts/pack.ps1` в репозитории кладёт их в `artifacts/packages`. В nuget.org их пока нет (`docs/sdk/versioning.md`).

## Пакеты движка

Игре нужен только локальный фид пакетов; репозиторий движка — для `GameBuilder` и инструментов.

```xml
<ItemGroup>
  <PackageReference Include="Engine.Core" Version="0.1.0" />
  <PackageReference Include="Engine.Graphics" Version="0.1.0" />
  <PackageReference Include="Engine.Graphics.D3D11" Version="0.1.0" />
  <PackageReference Include="Engine.Platform.Windows" Version="0.1.0" />
  <PackageReference Include="Engine.Runtime" Version="0.1.0" />
  <!-- по вкусу: Engine.Audio + Engine.Audio.Wasapi, Engine.UI, Engine.Physics.Minimal, Engine.Scripting.Lua, Engine.Modules -->
</ItemGroup>
```

`NuGet.config` рядом с игрой — единственный источник, чтобы версии не уезжали в nuget.org:

```xml
<configuration>
  <packageSources>
    <clear />
    <add key="engine-local" value="D:\path\to\openengine\artifacts\packages" />
  </packageSources>
</configuration>
```

Версия одна на все пакеты — `<Version>` в `Directory.Build.props` движка; игра пишет её же.

## Структура игры

```
MyGame/
├─ MyGame.csproj          # Exe; PackageReference на Engine.Core, Engine.Graphics, Engine.Graphics.D3D11,
│                         # Engine.Platform.Windows, Engine.Runtime (+ Engine.Audio и Engine.Audio.Wasapi, Engine.UI по вкусу)
├─ game.json              # окно: заголовок и размер
├─ Assets/                # исходники контента: .bmp (текстуры), .wav (звук), .ttf (шрифт), .lua, любые данные
└─ Library/               # кэш импорта — создаётся сам, в git не попадает
```

`game.json`:

```json
{
  "window": { "title": "My Game", "width": 1280, "height": 720 },
  "physics": "minimal",
  "modules": []
}
```

`physics` — id подсистемы: `minimal` встроена в `Engine.Physics.Minimal`, модуль подставляет свою реализацию, назвав свой id (см. `docs/sdk/modules.md`).

## Минимальная игра

Каркас целиком — см. `samples/Isometry/Program.cs`. Скелет такой:

```csharp
var manifest = GameManifestFile.ReadFile(Path.Combine(AppContext.BaseDirectory, "game.json"));
using var window = new Win32Window(manifest.Title, manifest.Width, manifest.Height);
using var device = new D3D11GraphicsDevice(window.Handle, window.Width, window.Height);

var content = GameContent.Open(AppContext.BaseDirectory, device); // Content/ если собрано, иначе Assets/ на лету
var atlas = content.Texture("atlas.bmp");                         // звук: content.Sound("jump.wav", audio)

var world = new World();                      // ECS: сущности, компоненты, запросы
ComponentRegistry.Register<Player>(0);        // компоненты — unmanaged-структуры с явными id
var loop = new GameLoop(world, 1d / 60d);     // фазы: Input, Logic (фикс.), Physics (фикс.), Update, Late
loop.Update.Add(new MySystem(...));           // ISystem: Name + Update(in FrameContext)

while (window.IsOpen)
{
    window.PollEvents();
    window.Input.Update();
    actions.Update(window.Input);             // InputActionMap / InputActions: оси и действия, не клавиши
    loop.RunFrame(delta, elapsed);            // команды систем применяются на границе фазы
    device.BeginFrame(clearColor);
    device.DrawSprites(sprites, camera.CreateViewProjection(w, h));
    device.EndFrame();
}
```

Правила кадра: структурные изменения мира (создать/уничтожить/добавить компонент) — только через `FrameContext.Commands`; буфер применяется на границе фазы. Чтение — запросы `world.Query<T>().Chunks()`.

## Контент

- Имена ассетов — пути относительно `Assets/`: `"atlas.bmp"`, `"sounds/jump.wav"`.
- Поддерживаемое: BMP 24/32 → `.oimp`, WAV PCM16/float → `.osnd`, TTF и всё остальное — raw-копия.
- Мета-файлы `.meta` (гуиды ассетов) создаются сканом сами; коммить их вместе с ассетами.
- `content.Texture(name)`, `content.Sound(name, audio)`, `content.File(name)` (байты), `content.Strings(name, locale)`.

## Сборка одной командой

```
dotnet run --project tools/GameBuilder -- path/to/MyGame
```

Валидирует `game.json`, импортирует `Assets/` в `Content/` (инкрементально, по хешу), публикует игру и контент в `MyGame/dist/`. Собранная игра грузит `Content/` — тот же код, что и dev-режим. Прогон дымом: `MyGame.exe 300` (аргумент — лимит кадров).

## Ввод

```csharp
var map = new InputActionMap();
map.Add("Move").BindAxis(Key.A, Key.D).BindAxis(Key.Left, Key.Right).BindStick(StickAxis.LeftStickX);
map.Add("Jump").Bind(Key.Space).Bind(GamepadButton.A);
var actions = new InputActions(map);
// в системе: actions.Value("Move"), actions.IsDown("Jump"), actions.WasPressed("Jump")
```

## Дальше

- Скрипты (правила геймплея на Lua с hot reload) — `docs/sdk/scripts.md`.
- Модули (расширение игры своей сборкой без пересборки движка) — `docs/sdk/modules.md`.
- Версии, пакеты и совместимость контрактов — `docs/sdk/versioning.md`.
