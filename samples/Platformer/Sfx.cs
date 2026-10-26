using OpenEngine.Contracts.Audio;
using OpenEngine.Core.Assets;

namespace Platformer;

/// <summary>
/// The game's sound vocabulary: four sounds loaded from the game content (Assets/*.wav in dev,
/// Content/*.osnd when built) and played on the Sfx bus.
/// </summary>
internal sealed class Sfx
{
    private readonly IAudioDevice _audio;
    private readonly SoundHandle _jump;
    private readonly SoundHandle _coin;
    private readonly SoundHandle _death;
    private readonly SoundHandle _victory;

    public Sfx(IAudioDevice audio, GameContent content)
    {
        _audio = audio;
        _jump = content.Sound("jump.wav", audio);
        _coin = content.Sound("coin.wav", audio);
        _death = content.Sound("death.wav", audio);
        _victory = content.Sound("victory.wav", audio);
    }

    public void Jump() => _audio.Play(_jump, new PlayDesc { Bus = AudioBus.Sfx, Volume = 0.7f });

    public void Coin() => _audio.Play(_coin, new PlayDesc { Bus = AudioBus.Sfx, Volume = 0.7f });

    public void Death() => _audio.Play(_death, new PlayDesc { Bus = AudioBus.Sfx, Volume = 0.8f });

    public void Victory() => _audio.Play(_victory, new PlayDesc { Bus = AudioBus.Sfx, Volume = 0.8f });
}
