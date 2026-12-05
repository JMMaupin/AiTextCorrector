using System;
using System.IO;
using System.Threading.Tasks;
using NAudio.Wave;

namespace AiTextCorrector.Services.Voice;

/// <summary>
/// Enregistrement du micro par défaut de Windows, directement au format attendu par
/// Whisper : 16 kHz, mono. Windows se charge du rééchantillonnage.
/// </summary>
public sealed class AudioRecorder : IDisposable
{
    public const int SampleRate = 16_000;

    // Au-delà, l'enregistrement s'arrête de lui-même (10 min = 19 Mo en 16 bits).
    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(10);

    private WaveInEvent? _waveIn;
    private MemoryStream _buffer = new();
    // Verrou distinct du tampon, qui est remplacé à chaque enregistrement.
    private readonly object _sync = new();
    private TaskCompletionSource<Exception?>? _stopped;

    public bool IsRecording => _waveIn is not null;

    /// <summary>Lève une exception si aucun micro n'est disponible ou s'il est refusé.</summary>
    public void Start()
    {
        if (IsRecording) return;

        _buffer = new MemoryStream();
        _stopped = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);

        var waveIn = new WaveInEvent
        {
            // -1 = WAVE_MAPPER : le périphérique d'entrée par défaut de Windows, qui
            // suit les changements faits dans les paramètres du son.
            DeviceNumber = -1,
            WaveFormat = new WaveFormat(SampleRate, 16, 1),
            BufferMilliseconds = 100,
        };

        waveIn.DataAvailable += (_, e) =>
        {
            lock (_sync)
            {
                if (_buffer.Length < MaxDuration.TotalSeconds * SampleRate * 2)
                {
                    _buffer.Write(e.Buffer, 0, e.BytesRecorded);
                }
            }
        };
        waveIn.RecordingStopped += (_, e) => _stopped?.TrySetResult(e.Exception);

        try
        {
            waveIn.StartRecording();
        }
        catch
        {
            waveIn.Dispose();
            throw;
        }

        _waveIn = waveIn;
    }

    /// <summary>Durée enregistrée jusqu'ici.</summary>
    public TimeSpan Elapsed
    {
        get
        {
            lock (_sync)
            {
                return TimeSpan.FromSeconds(_buffer.Length / 2.0 / SampleRate);
            }
        }
    }

    /// <summary>Arrête l'enregistrement et renvoie les échantillons, entre -1 et 1.</summary>
    public async Task<float[]> StopAsync()
    {
        var waveIn = _waveIn;
        if (waveIn is null || _stopped is null) return Array.Empty<float>();

        waveIn.StopRecording();
        var error = await _stopped.Task;
        waveIn.Dispose();
        _waveIn = null;

        if (error is not null) throw error;

        byte[] bytes;
        lock (_sync)
        {
            bytes = _buffer.ToArray();
            _buffer = new MemoryStream();
        }

        var samples = new float[bytes.Length / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
        }

        return samples;
    }

    /// <summary>Abandonne l'enregistrement en cours, sans rien transcrire.</summary>
    public void Cancel()
    {
        var waveIn = _waveIn;
        if (waveIn is null) return;

        _waveIn = null;
        waveIn.StopRecording();
        waveIn.Dispose();
        lock (_sync)
        {
            _buffer = new MemoryStream();
        }
    }

    public void Dispose() => Cancel();
}
