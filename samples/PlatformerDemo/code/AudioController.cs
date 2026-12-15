using ZTX16;

namespace PlatformerDemo;

/// <summary>
/// All sound of the demo. The background music is the song "music" (channels 2-4, it loops by itself); the sound
/// effects are the Sound editor's sample templates jump, hit and powerup, played by voices on channels 0-1. The
/// game calls one method per event; nothing here is driven by rendering.
/// </summary>
public sealed class AudioController
{
    private const int BaseNote = 60;   // the samples play at their recorded pitch

    private readonly Voice? jump;
    private readonly Voice? damage;
    private readonly Voice? complete;
    private readonly SongPlayback? music;

    public AudioController()
    {
        ChannelGroup effects = new ChannelGroup(new int[] { 0, 1 });
        jump = VoiceFor("jump", effects);
        damage = VoiceFor("hit", effects);
        complete = VoiceFor("powerup", effects);
        if (Resources.Exists(ResourceType.Song, "music"))
        {
            music = new SongPlayback(Song.Load("music"));
        }
    }

    /// <summary>Starts the music from the beginning (a new session).</summary>
    public void StartMusic()
    {
        if (music != null)
        {
            music.Play();
        }
    }

    public void StopMusic()
    {
        if (music != null)
        {
            music.Stop();
        }
    }

    /// <summary>Advances the music; once per tick.</summary>
    public void Update()
    {
        if (music != null)
        {
            music.Update();
        }
    }

    public void PlayJump() => Play(jump);

    public void PlayDamage() => Play(damage);

    public void PlayComplete() => Play(complete);

    private static void Play(Voice? voice)
    {
        if (voice != null)
        {
            voice.Play(BaseNote);
        }
    }

    private static Voice? VoiceFor(string instrument, ChannelGroup group)
    {
        if (!Resources.Exists(ResourceType.Instrument, instrument))
        {
            return null;
        }

        return new Voice(Instrument.Load(instrument), group);
    }
}
