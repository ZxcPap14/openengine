using OpenEngine.Core.Events;
using OpenEngine.Core.Systems;

namespace Platformer;

/// <summary>
/// The subscriber side of the gameplay events: drains the queues the rules published during the
/// logic phase and turns them into feedback — sounds and the saved indicator. The rules no longer
/// know that sound exists; a second subscriber (achievements, netcode) would read the same queues
/// without touching the gameplay code.
/// </summary>
/// <remarks>Runs once per frame in the update phase, after the logic phase has published.</remarks>
internal sealed class FeedbackSystem : ISystem
{
    private readonly GameEventChannels _events;
    private readonly Sfx? _sfx;

    public FeedbackSystem(GameEventChannels events, Sfx? sfx)
    {
        _events = events;
        _sfx = sfx;
    }

    /// <summary>Seconds left of the saved indicator; the HUD reads it to flash the label.</summary>
    public float SavedTimer { get; private set; }

    public string Name => "feedback";

    public void Update(in FrameContext context)
    {
        while (_events.Jumped.TryRead(out _))
        {
            _sfx?.Jump();
        }

        while (_events.Coins.TryRead(out _))
        {
            _sfx?.Coin();
        }

        while (_events.Damage.TryRead(out _))
        {
            _sfx?.Death();
        }

        while (_events.Checkpoints.TryRead(out _))
        {
            SavedTimer = 1.5f;
        }

        while (_events.Won.TryRead(out _))
        {
            _sfx?.Victory();
        }

        if (SavedTimer > 0f)
        {
            SavedTimer -= context.Delta;
        }
    }
}
