using OpenEngine.Core.Localization;

namespace Platformer;

/// <summary>The string keys of the HUD and the screens, with the ru/en tables.</summary>
/// <remarks>
/// Tables are built in code: the engine has no asset loader yet (M3), and moving to files later
/// only changes how the table is filled, not how it is read.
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

    /// <summary>Builds the table; Russian is the default locale the fallback reads from.</summary>
    public static StringTable Create()
    {
        var table = new StringTable(Russian);
        table.Add(Russian, Score, "Счёт: {0}");
        table.Add(Russian, Time, "Время: {0:F1} с");
        table.Add(Russian, Died, "Вы погибли");
        table.Add(Russian, Won, "Победа!");
        table.Add(Russian, Restart, "Заново");
        table.Add(Russian, RestartHint, "Нажми «Заново», чтобы попробовать ещё раз");
        table.Add(Russian, Saved, "Сохранено");
        table.Add(Russian, WinStats, "Счёт: {0}   Время: {1} с");
        table.Add(English, Score, "Score: {0}");
        table.Add(English, Time, "Time: {0:F1} s");
        table.Add(English, Died, "You died");
        table.Add(English, Won, "Victory!");
        table.Add(English, Restart, "Restart");
        table.Add(English, RestartHint, "Press Restart to try again");
        table.Add(English, Saved, "Saved");
        table.Add(English, WinStats, "Score: {0}   Time: {1} s");
        return table;
    }
}
