using System.Text;

namespace AiTextCorrector.Services.Voice;

/// <summary>
/// Texte affiché au fur et à mesure de la dictée, construit par passages successifs
/// de Whisper sur la fin de l'enregistrement.
///
/// Whisper ne sait pas transcrire en continu : il traite un morceau d'audio entier.
/// Retranscrire tout l'enregistrement à chaque passage deviendrait de plus en plus
/// long. D'où une fenêtre glissante : chaque passage part de <see cref="WindowStart"/>
/// et découpe ce qu'il entend en segments, qui finissent à une pause. Tous les
/// segments sauf le dernier sont figés (la phrase est finie) et la fenêtre repart
/// après eux ; le dernier reste provisoire, la suite de la phrase peut le corriger.
///
/// Ce texte n'est qu'un aperçu : à l'arrêt, l'enregistrement entier est transcrit
/// d'un seul tenant, comme avant, et c'est ce texte-là qui est inséré.
/// </summary>
public sealed class LiveTranscript
{
    private const int SampleRate = AudioRecorder.SampleRate;

    // Une fenêtre plus longue est figée même sans pause, pour que chaque passage reste
    // court (Whisper traite au plus 30 s d'un coup).
    private const int MaxWindowSamples = 20 * SampleRate;

    // Une fenêtre silencieuse plus longue est abandonnée, sauf sa dernière seconde,
    // où une phrase est peut-être en train de commencer.
    private const int MaxSilentSamples = 3 * SampleRate;
    private const int SilenceKeptSamples = 1 * SampleRate;

    private readonly StringBuilder _committed = new();

    /// <summary>Début, en échantillons depuis le début de l'enregistrement, du prochain passage.</summary>
    public int WindowStart { get; private set; }

    /// <summary>Dernier segment, encore susceptible de changer.</summary>
    public string Tentative { get; private set; } = string.Empty;

    /// <summary>Langue reconnue par le dernier passage (détection automatique).</summary>
    public string? Language { get; private set; }

    /// <summary>Segments figés, qui ne changeront plus.</summary>
    public string Committed => _committed.ToString();

    public string Text => Tentative.Length == 0
        ? _committed.ToString()
        : _committed.Length == 0 ? Tentative : _committed + " " + Tentative;

    public void Reset()
    {
        _committed.Clear();
        WindowStart = 0;
        Tentative = string.Empty;
        Language = null;
    }

    /// <summary>Résultat d'un passage sur <paramref name="windowLength"/> échantillons pris à <see cref="WindowStart"/>.</summary>
    public void Apply(IReadOnlyList<PreviewSegment> segments, int windowLength)
    {
        if (segments.Count == 0)
        {
            Tentative = string.Empty;
            if (windowLength > MaxSilentSamples)
            {
                WindowStart += windowLength - SilenceKeptSamples;
            }

            return;
        }

        if (!string.IsNullOrEmpty(segments[^1].Language))
        {
            Language = segments[^1].Language;
        }

        var keep = segments.Count - 1;
        if (keep == 0 && windowLength > MaxWindowSamples) keep = 1;

        for (var i = 0; i < keep; i++)
        {
            Append(segments[i].Text);
        }

        if (keep > 0)
        {
            var end = (int)(segments[keep - 1].End.TotalSeconds * SampleRate);
            WindowStart += Math.Clamp(end, 0, windowLength);
        }

        Tentative = keep < segments.Count ? segments[^1].Text : string.Empty;
    }

    private void Append(string text)
    {
        if (text.Length == 0) return;
        if (_committed.Length > 0) _committed.Append(' ');
        _committed.Append(text);
    }
}
