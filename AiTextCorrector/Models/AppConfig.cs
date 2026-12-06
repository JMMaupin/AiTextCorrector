namespace AiTextCorrector.Models;

public class AppConfig
{
    public string Provider { get; set; } = "OpenAI";
    public string Model { get; set; } = "gpt-4.1-mini";
    public string AnthropicModel { get; set; } = "claude-sonnet-4-6";
    public string GlmModel { get; set; } = "glm-4.6";
    public string GroqModel { get; set; } = "openai/gpt-oss-120b";

    // Langues cibles proposées pour la traduction, dans l'ordre d'affichage
    // (noms anglais, transmis tels quels au modèle).
    public List<string> TranslationLanguages { get; set; } = new() { "English", "Spanish" };

    // Dernière langue choisie, resélectionnée au démarrage.
    public string TranslationLanguage { get; set; } = "English";

    // Langue de l'interface (nom anglais). Vide au premier lancement : celle de
    // Windows si elle est intégrée, fixée au chargement de la configuration.
    public string? UiLanguage { get; set; }

    public HotkeyConfig Hotkey { get; set; } = new();
    public PromptSet Prompts { get; set; } = new();
    public VoiceConfig Voice { get; set; } = new();
}

/// <summary>Dictée vocale locale (Whisper), voir Services/Voice.</summary>
public class VoiceConfig
{
    /// <summary>
    /// Emplacement standard de Windows pour les données volumineuses d'une application,
    /// propres au poste (non itinérantes) : %LOCALAPPDATA%\AiTextCorrector\Models.
    /// </summary>
    public static string DefaultModelFolder => System.IO.Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
        "AiTextCorrector", "Models");

    // Désactivée par défaut : le modèle pèse plus de 1,5 Go. La cocher la première
    // fois lance son téléchargement (Settings > Voice).
    public bool Enabled { get; set; }

    // Dossier des modèles ; chacun y a son sous-dossier (VoiceEngineStore).
    public string ModelFolder { get; set; } = DefaultModelFolder;

    // Identifiant d'un modèle de WhisperModelCatalog.
    public string Model { get; set; } = "large-v3-turbo";

    // Code ISO 639-1 de la langue parlée, ou "auto" pour la détection automatique.
    public string Language { get; set; } = "fr";

    // Minutes d'inactivité avant de libérer la mémoire du GPU. 0 : juste après
    // chaque dictée ; négatif : jamais (le modèle reste chargé).
    public int UnloadAfterMinutes { get; set; } = 5;

    /// <summary>
    /// Mots retirés de chaque dictée, par code de langue parlée, lettres répétées
    /// comprises (SpeechTranscriber.RemoveWords). Une liste par langue : « um » est
    /// une hésitation en anglais mais un article en portugais. En détection
    /// automatique, la liste de la langue détectée s'applique.
    /// </summary>
    public Dictionary<string, List<string>> RemovedWordsByLanguage { get; set; } = DefaultRemovedWords();

    /// <summary>Ancienne liste unique (1.6.9), reportée sur le français au chargement.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? RemovedWords { get; set; }

    /// <summary>Liste de la langue donnée, vide si elle n'en a pas.</summary>
    public IReadOnlyList<string> RemovedWordsFor(string? language) =>
        language is not null && RemovedWordsByLanguage.TryGetValue(language, out var words) ? words : [];

    // Hésitations et tics sans aucun sens à l'écrit, seulement. « hm » couvre aussi
    // « hmm » et « hmmm ».
    public static Dictionary<string, List<string>> DefaultRemovedWords() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["fr"] = ["euh", "heu", "hum", "hm", "hein"],
        ["en"] = ["uh", "um", "uhm", "erm", "hm"],
        ["de"] = ["äh", "ähm", "öhm", "hm"],
        ["es"] = ["eh", "ehm", "em", "hm"],
        ["it"] = ["ehm", "uhm", "hm"],
        ["pt"] = ["ãh", "ahn", "hum", "hm"],
        ["nl"] = ["eh", "ehm", "uh", "uhm", "hm"],
    };
}

public class HotkeyConfig
{
    public bool Ctrl { get; set; } = true;
    public bool Shift { get; set; } = true;
    public bool Alt { get; set; }
    public bool Win { get; set; }

    // Nom d'énumération System.Windows.Input.Key (ex. "Space", "F2", "OemPeriod").
    public string Key { get; set; } = "Space";

    public string Describe()
    {
        var parts = new System.Collections.Generic.List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Shift) parts.Add("Shift");
        if (Alt) parts.Add("Alt");
        if (Win) parts.Add("Win");
        parts.Add(string.IsNullOrWhiteSpace(Key) ? "?" : Key);
        return string.Join(" + ", parts);
    }
}

public class PromptSet
{
    // Consignes en anglais, mais la langue du texte est explicitement préservée :
    // sans cette mention, une consigne anglaise pousse le modèle à répondre en anglais.
    public string StrictCorrection { get; set; } = "Fix only spelling, grammar, punctuation and agreement errors. Do not rephrase. Strictly keep the meaning, tone, lists, line breaks and proper nouns. Keep the text in its original language. Return only the corrected text, with no comments or quotation marks. Do not use em dashes (—).";
    public string CorrectionAndRewrite { get; set; } = "Fix spelling, grammar and punctuation, then lightly rephrase the text to make it smoother and more natural. Keep the original meaning and the original language. Return only the final text, with no comments or quotation marks. Do not use em dashes (—).";
    public string ProfessionalStyle { get; set; } = "Correct the text, then rewrite it in a professional, clear, direct and concise style. Keep the important information and the original language. Return only the final text, with no comments or quotation marks. Do not use em dashes (—).";
    public string CustomPrompt { get; set; } = "Correct this text and keep it in its original language. Return only the final text. Do not use em dashes (—).";

    // {language} est remplacé par la langue cible choisie dans l'interface.
    public string Translation { get; set; } = "Translate this text into {language}. Keep the meaning, tone, formatting (lists, line breaks) and proper nouns. Return only the translation, with no comments or quotation marks. Do not use em dashes (—).";
}
