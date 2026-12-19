using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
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

    // Crête du dernier tampon reçu (0 à 1), et moment où le micro a envoyé des
    // données pour la dernière fois : de quoi voir qu'il capte bien quelque chose.
    private float _level;
    private long _lastDataTicks;
    private volatile bool _hasHeardSound;

    public bool IsRecording => _waveIn is not null;

    /// <summary>Crête des 100 dernières millisecondes, entre 0 et 1.</summary>
    public float Level => Volatile.Read(ref _level);

    /// <summary>Vrai dès qu'un son a dépassé le seuil du silence depuis le début.</summary>
    public bool HasHeardSound => _hasHeardSound;

    /// <summary>Temps écoulé depuis les dernières données du micro (débranché, pilote bloqué…).</summary>
    public TimeSpan SinceLastData => Stopwatch.GetElapsedTime(Volatile.Read(ref _lastDataTicks));

    // -40 dBFS, le seuil de SpeechTranscriber.IsSilent (appliqué là à l'énergie
    // moyenne, ici à la crête) : un micro coupé n'envoie que des zéros.
    public const float SilenceThreshold = 0.01f;

    /// <summary>
    /// Nom du périphérique d'entrée par défaut de Windows, celui qu'enregistre
    /// <see cref="Start"/> (« Microphone (Realtek Audio) »…), ou null s'il n'y en a pas.
    /// </summary>
    public static string? DefaultDeviceName()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            return device.FriendlyName;
        }
        catch
        {
            // Aucun périphérique d'entrée, ou service audio indisponible.
            return null;
        }
    }

    /// <summary>Lève une exception si aucun micro n'est disponible ou s'il est refusé.</summary>
    public void Start()
    {
        if (IsRecording) return;

        _buffer = new MemoryStream();
        _level = 0;
        _hasHeardSound = false;
        _lastDataTicks = Stopwatch.GetTimestamp();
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
            var peak = 0;
            for (var i = 0; i + 1 < e.BytesRecorded; i += 2)
            {
                var sample = Math.Abs((int)BitConverter.ToInt16(e.Buffer, i));
                if (sample > peak) peak = sample;
            }

            var level = peak / 32768f;
            Volatile.Write(ref _level, level);
            Volatile.Write(ref _lastDataTicks, Stopwatch.GetTimestamp());
            if (level > SilenceThreshold) _hasHeardSound = true;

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

    /// <summary>
    /// Copie des échantillons enregistrés depuis <paramref name="start"/> (en nombre
    /// d'échantillons), sans interrompre l'enregistrement : sert à l'aperçu en direct.
    /// </summary>
    public float[] CopySamples(int start)
    {
        lock (_sync)
        {
            return ToSamples(_buffer.GetBuffer(), (int)_buffer.Length, start);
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

        lock (_sync)
        {
            var samples = ToSamples(_buffer.GetBuffer(), (int)_buffer.Length, 0);
            _buffer = new MemoryStream();
            return samples;
        }
    }

    // Octets 16 bits signés → échantillons entre -1 et 1, à partir de l'échantillon start.
    private static float[] ToSamples(byte[] bytes, int length, int start)
    {
        var count = Math.Max(0, length / 2 - start);
        var samples = new float[count];
        for (var i = 0; i < count; i++)
        {
            samples[i] = BitConverter.ToInt16(bytes, (start + i) * 2) / 32768f;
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
