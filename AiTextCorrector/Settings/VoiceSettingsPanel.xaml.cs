using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AiTextCorrector.Localization;
using AiTextCorrector.Models;
using AiTextCorrector.Services.Voice;

namespace AiTextCorrector.Settings;

/// <summary>
/// Onglet « Voice » : activation de la dictée, dossier et modèle, téléchargement,
/// langue parlée et délai de libération de la mémoire du GPU. Le téléchargement agit
/// tout de suite (comme la traduction de l'interface) ; le reste attend « Save ».
/// Cocher la case la première fois lance le téléchargement du modèle.
/// </summary>
public partial class VoiceSettingsPanel : UserControl
{
    private static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
    private static readonly Brush SuccessBrush = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));

    // Langues proposées, nom dans la langue elle-même : lisible quelle que soit
    // celle de l'interface. Whisper en comprend une centaine d'autres.
    private static readonly (string Code, string Name)[] Languages =
    {
        ("fr", "Français"), ("en", "English"), ("de", "Deutsch"), ("es", "Español"),
        ("it", "Italiano"), ("pt", "Português"), ("nl", "Nederlands"),
    };

    // Délais de libération, en minutes (voir VoiceConfig.UnloadAfterMinutes).
    private static readonly int[] UnloadDelays = { 0, 1, 5, 15, 60, -1 };

    private CancellationTokenSource? _downloadCts;

    // Détecté une fois par lancement : carte graphique, CUDA, Vulkan, processeur.
    private readonly HardwareProfile _profile = HardwareProfile.Current;

    // Listes de mots retirés en cours d'édition, une par langue (texte du champ), et
    // langue de celle affichée dans RemovedWordsBox.
    private readonly Dictionary<string, string> _wordsText = new(StringComparer.OrdinalIgnoreCase);
    private string? _wordsLanguage;

    public VoiceSettingsPanel()
    {
        InitializeComponent();
    }

    /// <summary>Vrai pendant un téléchargement : l'enregistrement des réglages attend sa fin.</summary>
    public bool IsBusy => _downloadCts is not null;

    public event EventHandler? BusyChanged;

    public void Load(VoiceConfig config)
    {
        EnableCheckBox.IsChecked = config.Enabled;
        OptionsPanel.IsEnabled = config.Enabled;
        FolderBox.Text = config.ModelFolder;
        HardwareText.Text = DescribeHardware(_profile);

        foreach (var model in WhisperModelCatalog.All)
        {
            var label = $"{Loc.Text(model.LabelKey)} · {VoiceEngineStore.FormatSize(model.Size)}";
            if (model == _profile.RecommendedModel) label += " · " + Loc.Text("Voice.RecommendedHere");
            ModelComboBox.Items.Add(new ComboBoxItem { Content = label, Tag = model });
        }
        ModelComboBox.SelectedIndex = WhisperModelCatalog.All.ToList().IndexOf(WhisperModelCatalog.Find(config.Model));

        // Listes de mots avant la langue parlée : la choisir affiche la sienne.
        foreach (var (language, words) in config.RemovedWordsByLanguage)
        {
            _wordsText[language] = string.Join(", ", words);
        }
        foreach (var (code, name) in Languages)
        {
            WordsLanguageComboBox.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        }
        // Langue ajoutée à la main dans appsettings.json : proposée sous son code.
        foreach (var code in _wordsText.Keys.Where(k => Languages.All(l => !l.Code.Equals(k, StringComparison.OrdinalIgnoreCase))))
        {
            WordsLanguageComboBox.Items.Add(new ComboBoxItem { Content = code, Tag = code });
        }

        LanguageComboBox.Items.Add(new ComboBoxItem { Content = Loc.Text("Voice.AutoDetect"), Tag = "auto" });
        foreach (var (code, name) in Languages)
        {
            LanguageComboBox.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        }
        LanguageComboBox.SelectedItem = LanguageComboBox.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => string.Equals((string)i.Tag, config.Language, StringComparison.OrdinalIgnoreCase))
            ?? LanguageComboBox.Items[1];

        // Détection automatique : la liste du français est affichée par défaut.
        WordsLanguageComboBox.SelectedItem ??= WordsLanguageComboBox.Items[0];

        foreach (var minutes in UnloadDelays)
        {
            UnloadComboBox.Items.Add(new ComboBoxItem { Content = DescribeDelay(minutes), Tag = minutes });
        }
        // Valeur saisie à la main dans appsettings.json : le délai proposé le plus proche.
        var closest = UnloadDelays.Where(d => d >= 0).MinBy(d => Math.Abs(d - config.UnloadAfterMinutes));
        UnloadComboBox.SelectedIndex = Array.IndexOf(UnloadDelays, config.UnloadAfterMinutes < 0 ? -1 : closest);

        RefreshStatus();
    }

    public void StoreIn(VoiceConfig config)
    {
        config.Enabled = EnableCheckBox.IsChecked == true;
        config.ModelFolder = FolderBox.Text;
        config.Model = SelectedModel.Id;
        config.Language = (string)((ComboBoxItem)LanguageComboBox.SelectedItem).Tag;
        config.UnloadAfterMinutes = (int)((ComboBoxItem)UnloadComboBox.SelectedItem).Tag;

        if (_wordsLanguage is not null) _wordsText[_wordsLanguage] = RemovedWordsBox.Text;
        config.RemovedWordsByLanguage = _wordsText.ToDictionary(
            entry => entry.Key,
            entry => entry.Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList(),
            StringComparer.OrdinalIgnoreCase);
        config.RemovedWords = null;
    }

    // La liste des mots retirés suit la langue parlée ; en détection automatique, elle
    // reste sur la dernière affichée.
    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if ((LanguageComboBox.SelectedItem as ComboBoxItem)?.Tag is not string language || language == "auto") return;

        WordsLanguageComboBox.SelectedItem = WordsLanguageComboBox.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(i => string.Equals((string)i.Tag, language, StringComparison.OrdinalIgnoreCase));
    }

    // Changement de langue de la liste : celle en cours d'édition est gardée en mémoire.
    private void WordsLanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_wordsLanguage is not null) _wordsText[_wordsLanguage] = RemovedWordsBox.Text;

        _wordsLanguage = (WordsLanguageComboBox.SelectedItem as ComboBoxItem)?.Tag as string;
        RemovedWordsBox.Text = _wordsLanguage is not null && _wordsText.TryGetValue(_wordsLanguage, out var text)
            ? text
            : string.Empty;
    }

    /// <summary>Interrompt le téléchargement en cours, qui pourra reprendre plus tard.</summary>
    public void CancelDownload() => _downloadCts?.Cancel();

    private static string DescribeHardware(HardwareProfile profile)
    {
        var gpu = profile.MainGpu is { } g
            ? g.DedicatedMemory >= 1L << 30
                ? $"{g.Name} ({VoiceEngineStore.FormatSize(g.DedicatedMemory)})"
                : g.Name
            : Loc.Text("Voice.NoGpu");
        return Loc.Format("Voice.Hardware", gpu, HardwareProfile.Describe(profile.BestRuntime));
    }

    private WhisperModel SelectedModel =>
        (ModelComboBox.SelectedItem as ComboBoxItem)?.Tag as WhisperModel ?? WhisperModelCatalog.Default;

    private static string DescribeDelay(int minutes) => minutes switch
    {
        < 0 => Loc.Text("Voice.UnloadNever"),
        0 => Loc.Text("Voice.UnloadImmediately"),
        1 => Loc.Text("Voice.UnloadAfterMinute"),
        60 => Loc.Text("Voice.UnloadAfterHour"),
        _ => Loc.Format("Voice.UnloadAfterMinutes", minutes),
    };

    private void ModelComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) RefreshStatus();
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e) => ChooseFolder();

    // Click et non Checked : Checked se déclencherait aussi au chargement des réglages.
    private async void EnableCheckBox_Click(object sender, RoutedEventArgs e)
    {
        var enabled = EnableCheckBox.IsChecked == true;
        OptionsPanel.IsEnabled = enabled;

        if (!enabled)
        {
            CancelDownload();
            return;
        }

        if (IsBusy) return;

        // Première activation, aucun modèle encore téléchargé : celui qui convient à
        // ce PC (Turbo avec une carte graphique, Turbo compact sinon).
        if (!WhisperModelCatalog.All.Any(m => VoiceEngineStore.IsModelInstalled(FolderBox.Text, m)))
        {
            ModelComboBox.SelectedItem = ModelComboBox.Items.OfType<ComboBoxItem>()
                .First(i => (WhisperModel)i.Tag == _profile.RecommendedModel);
        }

        // Puis téléchargement de ce qui manque : modèle et moteurs de ce PC.
        if (VoiceEngineStore.PendingDownloadSize(FolderBox.Text, SelectedModel, _profile) > 0)
        {
            await DownloadAsync();
        }
    }

    private bool ChooseFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Loc.Text("Voice.FolderDialogTitle") };
        if (!string.IsNullOrWhiteSpace(FolderBox.Text)) dialog.InitialDirectory = FolderBox.Text;
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return false;

        FolderBox.Text = dialog.FolderName;
        RefreshStatus();
        return true;
    }

    private void RefreshStatus()
    {
        var folder = FolderBox.Text;
        var model = SelectedModel;

        if (string.IsNullOrWhiteSpace(folder))
        {
            ShowStatus(Loc.Text("Voice.ChooseFolderFirst"), null);
            DownloadButton.Visibility = Visibility.Visible;
            return;
        }

        var pending = VoiceEngineStore.PendingDownloadSize(folder, model, _profile);
        if (VoiceEngineStore.IsReady(folder, model))
        {
            if (pending == 0)
            {
                ShowStatus(Loc.Text("Voice.Installed"), SuccessBrush);
                DownloadButton.Visibility = Visibility.Collapsed;
                return;
            }

            // Prêt, mais un moteur plus rapide existe pour ce PC : par exemple CUDA,
            // installé depuis le premier téléchargement.
            var missing = VoiceEngineStore.MissingRuntimes(folder, model, _profile);
            ShowStatus(Loc.Format("Voice.FasterEngineAvailable", HardwareProfile.Describe(missing[0]),
                VoiceEngineStore.FormatSize(pending)), null);
            DownloadButton.Visibility = Visibility.Visible;
            return;
        }

        ShowStatus(Loc.Format("Voice.NotInstalled", VoiceEngineStore.FormatSize(pending)), null);
        DownloadButton.Visibility = Visibility.Visible;
    }

    private void ShowStatus(string text, Brush? brush)
    {
        ModelStatusText.Text = text;
        if (brush is null)
        {
            ModelStatusText.ClearValue(TextBlock.ForegroundProperty);
        }
        else
        {
            ModelStatusText.Foreground = brush;
        }
    }

    private async void DownloadButton_Click(object sender, RoutedEventArgs e) => await DownloadAsync();

    private async Task DownloadAsync()
    {
        if (string.IsNullOrWhiteSpace(FolderBox.Text) && !ChooseFolder()) return;

        var folder = FolderBox.Text;
        var model = SelectedModel;
        _downloadCts = new CancellationTokenSource();
        SetDownloading(true);

        var progress = new Progress<InstallProgress>(p =>
        {
            DownloadProgress.Value = p.Total == 0 ? 0 : (double)p.Done / p.Total;
            ShowStatus(p.Verifying
                ? Loc.Text("Voice.Verifying")
                : Loc.Format("Voice.Downloading", VoiceEngineStore.FormatSize(p.Done), VoiceEngineStore.FormatSize(p.Total),
                    (int)(100.0 * p.Done / Math.Max(1, p.Total))), null);
        });

        try
        {
            await VoiceEngineStore.InstallAsync(folder, model, _profile, progress, _downloadCts.Token);
            SetDownloading(false);
            // Les bibliothèques natives déjà chargées restent celles du processus : un
            // nouveau moteur ne servira qu'au prochain lancement.
            ShowStatus(Loc.Text(SpeechTranscriber.IsRuntimeLoaded ? "Voice.DownloadDoneRestart" : "Voice.DownloadDone"),
                SuccessBrush);
            DownloadButton.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException)
        {
            SetDownloading(false);
            ShowStatus(Loc.Text("Voice.DownloadCancelled"), null);
        }
        catch (Exception ex)
        {
            SetDownloading(false);
            ShowStatus(Loc.Format("Voice.DownloadFailed", ex.Message), ErrorBrush);
        }
    }

    private void CancelDownloadButton_Click(object sender, RoutedEventArgs e) => CancelDownload();

    private void SetDownloading(bool downloading)
    {
        if (!downloading)
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
        }

        DownloadButton.Visibility = downloading ? Visibility.Collapsed : Visibility.Visible;
        CancelDownloadButton.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        DownloadProgress.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
        DownloadProgress.Value = 0;

        // Le dossier et le modèle sont ceux du téléchargement en cours : figés jusqu'à sa fin.
        BrowseButton.IsEnabled = !downloading;
        ModelComboBox.IsEnabled = !downloading;
        BusyChanged?.Invoke(this, EventArgs.Empty);
    }
}
