using OpenEngine.Core.Assets;
using OpenEngine.Core.Localization;

namespace Platformer;

/// <summary>The string keys of the HUD and the screens; the ru/en texts live in Assets/strings.txt.</summary>
/// <remarks>
/// The table is filled from the asset file — the first consumer of the engine's string-table
/// loader. Russian is the default locale the fallback reads from.
/// </remarks>
internal static class GameStrings
{
    public const int Score = 1;
    public const int Time = 2;
    public const int Died = 3;
    public const int Won = 4;
    public const int Restart = 5;
    public const int RestartHint = 6;
    public const int Saved = 7;
    public const int WinStats = 8;

    public const int Russian = 0;
    public const int English = 1;

    /// <summary>Loads the table from the game content — Assets/strings.txt in dev, Content/ when built.</summary>
    public static StringTable Create(GameContent content)
    {
        return content.Strings("strings.txt", Russian);
    }
}
