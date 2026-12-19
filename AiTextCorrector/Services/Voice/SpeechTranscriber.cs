using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AiTextCorrector.Localization;
using AiTextCorrector.Models;
using Whisper.net;
using Whisper.net.LibraryLoader;

namespace AiTextCorrector.Services.Voice;

/// <summary>Modèle chargé ou libéré : <see cref="Elapsed"/> est la durée du chargement.</summary>
public sealed class ModelStateEventArgs(bool loaded, string backend, TimeSpan elapsed) : EventArgs
{
    public bool Loaded { get; } = loaded;
    public string Backend { get; } = backend;
    public TimeSpan Elapsed { get; } = elapsed;
}

/// <summary>Segment reconnu par l'aperçu en direct ; <see cref="End"/> part du début des échantillons.</summary>
public readonly record struct PreviewSegment(string Text, TimeSpan End, string? Language);

/// <summary>
/// Transcription locale avec Whisper, et cycle de vie du modèle en mémoire du GPU.
///
/// L'application vit toute la journée dans la zone de notification : garder le
/// modèle chargé en permanence immobiliserait environ 2 Go de mémoire vidéo pour
/// une dictée de temps en temps. D'où ce cycle :
///  1. Chargement à l'appui sur le micro (<see cref="Preload"/>), en parallèle de
///     l'enregistrement : le temps de parler couvre celui du chargement.
///  2. Le modèle reste chargé tant qu'on dicte : les dictées suivantes sont immédiates.
///  3. Libération après <see cref="VoiceConfig.UnloadAfterMinutes"/> sans dictée.
/// </summary>
public sealed class SpeechTranscriber : IDisposable
{
    // Une seule opération à la fois sur le modèle : chargement, transcription ou libération.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Timer _unloadTimer;
    private WhisperFactory? _factory;
    private string? _loadedModelPath;
    private bool _runtimeConfigured;

    public SpeechTranscriber()
    {
        _unloadTimer = new Timer(_ => _ = UnloadWhenIdleAsync(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Déclenché, hors du thread de l'interface, quand le modèle est chargé ou libéré.</summary>
    public event EventHandler<ModelStateEventArgs>? ModelStateChanged;

    public bool IsLoaded => _factory is not null;

    /// <summary>Moteur réellement chargé (« NVIDIA CUDA », « Vulkan », « CPU »…).</summary>
    public static string Backend => HardwareProfile.Describe(RuntimeOptions.LoadedLibrary ?? RuntimeLibrary.Cpu);

    /// <summary>Vrai une fois les bibliothèques natives chargées : un autre moteur exigera un redémarrage.</summary>
    public static bool IsRuntimeLoaded => RuntimeOptions.LoadedLibrary is not null;

    /// <summary>
    /// Lance le chargement en arrière-plan. Une erreur est ignorée ici : elle se
    /// reproduira, et sera affichée, à la transcription.
    /// </summary>
    public void Preload(VoiceConfig config)
    {
        _ = Task.Run(async () =>
        {
            await _gate.WaitAsync();
            try
            {
                StopUnloadTimer();
                EnsureLoaded(config);
            }
            catch
            {
                // Voir le commentaire de la méthode.
            }
            finally
            {
                _gate.Release();
            }
        });
    }

    /// <summary>Texte reconnu dans ces échantillons (16 kHz mono), vide si rien n'a été dit.</summary>
    public async Task<string> TranscribeAsync(float[] samples, VoiceConfig config, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            StopUnloadTimer();
            if (IsSilent(samples)) return string.Empty;

            var factory = await Task.Run(() => EnsureLoaded(config), ct);

            await using var processor = BuildProcessor(factory, config);
            var text = new StringBuilder();
            var language = config.Language;
            await foreach (var segment in processor.ProcessAsync(samples, ct))
            {
                if (!IsKnownHallucination(segment.Text))
                {
                    text.Append(segment.Text);
                }

                // En détection automatique, la langue reconnue choisit la liste de mots à retirer.
                if (string.Equals(language, "auto", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(segment.Language))
                {
                    language = segment.Language;
                }
            }

            return RemoveWords(Regex.Replace(text.ToString(), @"\s+", " ").Trim(), config.RemovedWordsFor(language));
        }
        finally
        {
            // Verrou rendu AVANT de lancer le compte à rebours : avec un délai nul, le
            // minuteur le trouverait encore pris et renoncerait à libérer le modèle.
            _gate.Release();
            ScheduleUnload(config);
        }
    }

    /// <summary>
    /// Aperçu pendant l'enregistrement : segments reconnus dans ces échantillons, ou
    /// null si le modèle n'est pas encore chargé (le chargement, lancé par
    /// <see cref="Preload"/>, n'est pas attendu : l'aperçu reprendra au passage suivant).
    /// Ne lance pas le compte à rebours de libération : la dictée n'est pas finie.
    /// </summary>
    public async Task<IReadOnlyList<PreviewSegment>?> PreviewAsync(float[] samples, VoiceConfig config, CancellationToken ct)
    {
        if (!IsLoaded || !await _gate.WaitAsync(0, ct)) return null;
        try
        {
            // Modèle libéré ou changé entre-temps : pas de chargement pour un aperçu.
            if (_factory is not { } factory ||
                !string.Equals(_loadedModelPath, CurrentModelPath(config), StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var segments = new List<PreviewSegment>();
            if (IsSilent(samples)) return segments;

            await using var processor = BuildProcessor(factory, config);
            await foreach (var segment in processor.ProcessAsync(samples, ct))
            {
                if (!IsKnownHallucination(segment.Text))
                {
                    segments.Add(new PreviewSegment(segment.Text.Trim(), segment.End, segment.Language));
                }
            }

            return segments;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static WhisperProcessor BuildProcessor(WhisperFactory factory, VoiceConfig config)
    {
        var builder = factory.CreateBuilder();
        builder = string.Equals(config.Language, "auto", StringComparison.OrdinalIgnoreCase)
            ? builder.WithLanguageDetection()
            : builder.WithLanguage(config.Language);
        return builder.Build();
    }

    /// <summary>
    /// Réglages modifiés : la dictée désactivée, un autre modèle ou dossier libèrent
    /// l'actuel tout de suite ;
    /// un autre délai s'applique dès maintenant.
    /// </summary>
    public void ApplySettings(VoiceConfig config)
    {
        if (!config.Enabled)
        {
            _ = UnloadAsync();
            return;
        }

        if (_loadedModelPath is not null && !string.Equals(_loadedModelPath, CurrentModelPath(config), StringComparison.OrdinalIgnoreCase))
        {
            _ = UnloadAsync();
            return;
        }

        if (IsLoaded) ScheduleUnload(config);
    }

    /// <summary>Libère le modèle et la mémoire du GPU qu'il occupe.</summary>
    public async Task UnloadAsync()
    {
        await _gate.WaitAsync();
        try
        {
            StopUnloadTimer();
            UnloadCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    // Appelée par le minuteur : si une dictée est en cours, elle replanifiera la libération.
    private async Task UnloadWhenIdleAsync()
    {
        if (!await _gate.WaitAsync(0)) return;
        try
        {
            UnloadCore();
        }
        finally
        {
            _gate.Release();
        }
    }

    private WhisperFactory EnsureLoaded(VoiceConfig config)
    {
        var modelPath = CurrentModelPath(config);
        if (_factory is not null && string.Equals(_loadedModelPath, modelPath, StringComparison.OrdinalIgnoreCase))
        {
            return _factory;
        }

        UnloadCore();

        var model = WhisperModelCatalog.Find(config.Model);
        if (!VoiceEngineStore.IsReady(config.ModelFolder, model))
        {
            throw new InvalidOperationException(Loc.Text("Status.VoiceNotInstalled"));
        }

        ConfigureRuntime(VoiceEngineStore.EngineDirectory(config.ModelFolder, model));

        var watch = Stopwatch.StartNew();
        _factory = WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions { UseGpu = true });
        _loadedModelPath = modelPath;
        ModelStateChanged?.Invoke(this, new ModelStateEventArgs(true, Backend, watch.Elapsed));
        return _factory;
    }

    private void UnloadCore()
    {
        if (_factory is null) return;

        _factory.Dispose();
        _factory = null;
        _loadedModelPath = null;
        ModelStateChanged?.Invoke(this, new ModelStateEventArgs(false, Backend, TimeSpan.Zero));
    }

    // Avant le premier modèle seulement : les bibliothèques natives restent ensuite
    // chargées dans le processus (quelques dizaines de Mo de mémoire vive, pas de GPU),
    // y compris si l'on passe à un autre modèle, qui a pourtant son propre moteur.
    private void ConfigureRuntime(string engineDirectory)
    {
        if (_runtimeConfigured) return;

        // Seul le dossier de ce chemin compte : le chargeur y cherche runtimes\...
        RuntimeOptions.LibraryPath = Path.Combine(engineDirectory, "whisper.dll");
        // Du plus rapide au dernier recours. Le chargeur ignore les moteurs absents du
        // dossier, ceux que la machine ne peut pas faire tourner (CUDA sans pilote
        // compatible, CPU standard sans AVX2) et ceux qui échouent à se charger.
        RuntimeOptions.RuntimeLibraryOrder =
        [
            RuntimeLibrary.Cuda, RuntimeLibrary.Cuda12, RuntimeLibrary.Vulkan,
            RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx,
        ];
        _runtimeConfigured = true;
    }

    private static string CurrentModelPath(VoiceConfig config) =>
        VoiceEngineStore.ModelPath(config.ModelFolder, WhisperModelCatalog.Find(config.Model));

    /// <summary>
    /// (Re)lance le compte à rebours de libération. Appelée après chaque dictée, et
    /// quand un enregistrement est abandonné : le modèle préchargé ne doit pas rester.
    /// </summary>
    public void ScheduleUnload(VoiceConfig config)
    {
        if (config.UnloadAfterMinutes < 0) return; // « Jamais »
        _unloadTimer.Change(TimeSpan.FromMinutes(config.UnloadAfterMinutes), Timeout.InfiniteTimeSpan);
    }

    private void StopUnloadTimer() => _unloadTimer.Change(Timeout.Infinite, Timeout.Infinite);

    /// <summary>
    /// Vrai si aucune tranche de 30 ms ne dépasse -40 dBFS : micro coupé ou silence.
    /// Whisper ne renvoie pas rien sur un silence, il invente une phrase (voir plus bas).
    /// </summary>
    public static bool IsSilent(float[] samples)
    {
        const int window = AudioRecorder.SampleRate * 30 / 1000;
        const double threshold = 0.01;
        for (var start = 0; start + window <= samples.Length; start += window)
        {
            double sum = 0;
            for (var i = start; i < start + window; i++)
            {
                sum += samples[i] * samples[i];
            }

            if (Math.Sqrt(sum / window) > threshold) return false;
        }

        return true;
    }

    // Formules de génériques de sous-titres, apprises sur des vidéos : Whisper les
    // produit sur une fin de dictée silencieuse, surtout en français.
    private static readonly string[] Hallucinations = { "amara.org", "sous-titrage st'", "sous-titres réalisés" };

    private static bool IsKnownHallucination(string text) =>
        Hallucinations.Any(h => text.Contains(h, StringComparison.OrdinalIgnoreCase));

    // Marque la place d'un mot retiré qui ouvrait une phrase (« Euh, je… ») : le mot
    // suivant prend la majuscule.
    private const char CapitalizeMark = '\u0001';

    // Expression de la dernière liste de mots, reconstruite seulement si elle change.
    private static (string Key, Regex? Pattern) _removedWordsCache = (string.Empty, null);

    /// <summary>
    /// Expression qui reconnaît les mots de la liste (VoiceConfig.RemovedWords) : mots
    /// entiers, casse ignorée, chaque lettre pouvant être répétée (« euh » couvre
    /// « euuuh », « hm » couvre « hmmm »), avec la virgule ou les points de suspension
    /// qui les suivent. Un mot pris dans un autre (« eu » dans « heure ») reste intact.
    /// </summary>
    private static Regex? RemovedWordsPattern(IReadOnlyList<string> words)
    {
        var key = string.Join("\n", words);
        var cache = _removedWordsCache;
        if (cache.Key == key && cache.Pattern is not null) return cache.Pattern;

        var alternatives = words
            .Select(w => Regex.Replace(w.Trim(), @"\s+", " "))
            .Where(w => w.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(w => w.Length) // « du coup » avant « du »
            .Select(w => string.Concat(w.Select(c => c == ' ' ? @"\s+" : Regex.Escape(c.ToString()) + "+")))
            .ToList();
        if (alternatives.Count == 0) return null;

        var pattern = new Regex(
            $@"(?<!\w)(?<word>{string.Join("|", alternatives)})(?!\w)(?:\s*(?:,|\.\.\.|…))?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        _removedWordsCache = (key, pattern);
        return pattern;
    }

    /// <summary>Retire d'une dictée les mots de la liste (euh, heu, hum, hm par défaut).</summary>
    public static string RemoveWords(string text, IReadOnlyList<string> words)
    {
        if (RemovedWordsPattern(words) is not { } pattern) return text;

        var cleaned = pattern.Replace(text, m =>
            char.IsUpper(m.Groups["word"].Value[0]) ? CapitalizeMark.ToString() : string.Empty);
        if (cleaned.Length == text.Length) return text;

        cleaned = Regex.Replace(cleaned, $@"{CapitalizeMark}[\s{CapitalizeMark}]*(\p{{L}})",
            m => m.Groups[1].Value.ToUpperInvariant());
        cleaned = cleaned.Replace(CapitalizeMark.ToString(), string.Empty);
        cleaned = Regex.Replace(cleaned, @",\s*(?=[,.…])", string.Empty); // « bien, euh. » → « bien. »
        cleaned = Regex.Replace(cleaned, @",(?=\s*[!?])", string.Empty);  // « viens, hein ? » → « viens ? »
        cleaned = Regex.Replace(cleaned, @"\s+(?=[,.])", string.Empty);
        cleaned = Regex.Replace(cleaned, @"\s{2,}", " ");
        // Ponctuation orpheline en tête de phrase : « Hein ? Tu as raison » → « Tu as raison ».
        cleaned = Regex.Replace(cleaned, @"([.!?…])(?:\s*[,.!?…]+)+(?=\s|$)", "$1");
        cleaned = Regex.Replace(cleaned, @"^[\s,.…?!]+", string.Empty).Trim();

        // Que des hésitations : rien n'a été dit.
        return cleaned.Any(char.IsLetterOrDigit) ? cleaned : string.Empty;
    }

    public void Dispose()
    {
        _unloadTimer.Dispose();
        UnloadCore();
        _gate.Dispose();
    }
}
