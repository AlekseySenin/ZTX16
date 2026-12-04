using SDL;
using ZTX16.Platform.Authoring;
using static SDL.SDL3;

namespace ZTX16.Host;

/// <summary>The default SDL3 recording device as the sound editor's microphone: 44.1 kHz mono float samples.</summary>
internal sealed unsafe class SdlMicrophone : IMicrophone, IDisposable
{
    private SDL_AudioStream* _stream;
    private float[] _buffer = new float[4096];

    public bool Start()
    {
        Stop();
        var spec = new SDL_AudioSpec { format = SDL_AUDIO_F32, channels = 1, freq = ZTX16.Cartridge.SampleFormat.SampleRate };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_RECORDING, &spec, null, IntPtr.Zero);
        if (_stream == null)
        {
            Console.Error.WriteLine($"ZTX16: no microphone: {SDL_GetError()}");
            return false;
        }

        SDL_ResumeAudioStreamDevice(_stream);
        return true;
    }

    public float[] Drain()
    {
        if (_stream == null)
        {
            return [];
        }

        int bytes = SDL_GetAudioStreamAvailable(_stream);
        int floats = Math.Max(0, bytes / sizeof(float));
        if (floats == 0)
        {
            return [];
        }

        if (_buffer.Length < floats)
        {
            _buffer = new float[floats];
        }

        int read;
        fixed (float* data = _buffer)
        {
            read = SDL_GetAudioStreamData(_stream, (IntPtr)data, floats * sizeof(float)) / sizeof(float);
        }

        return read <= 0 ? [] : _buffer.AsSpan(0, read).ToArray();
    }

    public void Stop()
    {
        if (_stream != null)
        {
            SDL_DestroyAudioStream(_stream);
            _stream = null;
        }
    }

    public void Dispose() => Stop();
}
