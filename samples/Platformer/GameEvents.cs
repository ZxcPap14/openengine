using OpenEngine.Core.Events;

namespace Platformer;

/// <summary>The player jumped: input feedback, not a rule.</summary>
internal readonly record struct Jumped;

/// <summary>A coin was picked up; the payload is the new score.</summary>
internal readonly record struct CoinCollected(int Score);

/// <summary>The player lost health; the payload is what is left.</summary>
internal readonly record struct PlayerDamaged(int Health);

/// <summary>A checkpoint saved the run.</summary>
internal readonly record struct CheckpointReached;

/// <summary>The finish line ended the run; the payload is the final score.</summary>
internal readonly record struct GameWon(int Score);

/// <summary>
/// The typed channels of the run: gameplay rules publish during the logic phase, the feedback
/// subscriber reads them after. One bag so publishers and subscribers pass a single object;
/// capacities are far above what one fixed step can produce, overflow would drop and count.
/// </summary>
internal sealed class GameEventChannels
{
    public EventChannel<Jumped> Jumped { get; } = new(16);
    public EventChannel<CoinCollected> Coins { get; } = new(16);
    public EventChannel<PlayerDamaged> Damage { get; } = new(16);
    public EventChannel<CheckpointReached> Checkpoints { get; } = new(16);
    public EventChannel<GameWon> Won { get; } = new(16);
}
