using Brutal.SdlApi;

namespace Cuedeck.Audio;

/// <summary>
/// Listens to an audio input (a microphone or line-in) through SDL's recording devices, keeping the latest samples for
/// <see cref="SoundEngine"/>: on a Mac, Core Audio's inputs, as <see cref="WasapiInput"/> is Windows'. SDL converts what
/// it hears to stereo floats, which are taken off its stream as they're asked for, from the show's thread. Nothing's
/// played back: the input is only heard, never monitored. macOS asks once whether Cuedeck may use the microphone, the
/// first time one's opened.
/// </summary>
sealed unsafe class SdlInput : IAudioCapture
{
    /// <summary>
    /// SDL_AUDIO_DEVICE_DEFAULT_RECORDING.
    /// </summary>
    const uint DEFAULT_RECORDING = 0xFFFFFFFE;

    const int RATE = 48000;

    readonly CaptureBuffer _buffer = new();
    SdlAudioStream _stream;
    bool _open;
    bool _ready;
    float[] _read = [];
    float[] _l = [];
    float[] _r = [];

    public int SampleRate => RATE;

    public string Error { get; private set; } = "";

    /// <summary>
    /// SDL's audio, started the first time it's needed; false, with <see cref="Error"/> set, if it can't be.
    /// </summary>
    bool Ready()
    {
        if (_ready)
            return true;
        try
        {
            Sdl.Init.Initialize(SdlInitFlags.Audio);
            _ready = true;
        }
        catch (Exception e)
        {
            Error = e.Message;
        }
        return _ready;
    }

    public IReadOnlyList<string> Devices() => [.. Recording().Select(d => d.Name)];

    static List<(uint Id, string Name)> Recording()
    {
        int count;
        var ids = Sdl.PInvoke.GetAudioRecordingDevices(&count);
        if (ids is null)
            return [];
        try
        {
            var devices = new List<(uint, string)>(count);
            for (var i = 0; i < count; i++)
                devices.Add((ids[i], Sdl.PInvoke.GetAudioDeviceName(ids[i]) ?? $"Input {ids[i]}"));
            return devices;
        }
        finally
        {
            Sdl.PInvoke.Free(ids);
        }
    }

    public bool Start(string device)
    {
        Stop();
        if (!Ready())
            return false;
        var id = device == "" ? DEFAULT_RECORDING : Recording().FirstOrDefault(d => d.Name == device) is { Id: not 0 } found ? found.Id : DEFAULT_RECORDING;
        var format = new SdlAudioSpec { format = SdlAudioFormat.F32, channels = 2, freq = RATE };
        var stream = Sdl.PInvoke.OpenAudioDeviceStream(id, &format, null, null);
        if (stream.IsNull())
        {
            Error = Sdl.PInvoke.GetError() is { Length: > 0 } why ? why : "couldn't open the input";
            return false;
        }
        _buffer.Clear();
        Sdl.PInvoke.ResumeAudioStreamDevice(stream);
        (_stream, _open, Error) = (stream, true, "");
        return true;
    }

    public void Latest(Span<float> left, Span<float> right)
    {
        Drain();
        _buffer.Latest(left, right);
    }

    /// <summary>
    /// Moves what SDL's heard since last time into the buffer, split into left and right.
    /// </summary>
    void Drain()
    {
        if (!_open)
            return;
        while (Sdl.PInvoke.GetAudioStreamAvailable(_stream) is var available && available >= 2 * sizeof(float))
        {
            var samples = Math.Min(available / sizeof(float), 8192) & ~1;
            if (_read.Length < samples)
                _read = new float[samples];
            int got;
            fixed (float* into = _read)
                got = Sdl.PInvoke.GetAudioStreamData(_stream, into, samples * sizeof(float)) / sizeof(float);
            var frames = got / 2;
            if (frames <= 0)
                break;
            if (_l.Length < frames)
            {
                _l = new float[frames];
                _r = new float[frames];
            }
            for (var i = 0; i < frames; i++)
            {
                _l[i] = _read[2 * i];
                _r[i] = _read[2 * i + 1];
            }
            _buffer.Write(_l.AsSpan(0, frames), _r.AsSpan(0, frames));
        }
    }

    public void Stop()
    {
        if (!_open)
            return;
        Sdl.PInvoke.DestroyAudioStream(_stream);
        (_stream, _open) = (default, false);
    }

    public void Dispose() => Stop();
}
