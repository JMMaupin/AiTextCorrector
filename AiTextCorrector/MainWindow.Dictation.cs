using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Threading;
using AiTextCorrector.Localization;
using AiTextCorrector.Services.Voice;
using Wpf.Ui.Controls;

namespace AiTextCorrector;

/// <summary>
/// Dictée dans le texte source : bouton micro, enregistrement, transcription locale
/// par Whisper et insertion au curseur. Le cycle de vie du modèle en mémoire du GPU
/// est décrit dans <see cref="SpeechTranscriber"/>.
/// </summary>
public partial class MainWindow
{
    private readonly AudioRecorder _recorder = new();
    private readonly SpeechTranscriber _transcriber = new();
    private DispatcherTimer? _dictationTimer;
    private bool _isTranscribing;

    // Durée du chargement du modèle survenu pendant la dictée en cours, rappelée à la fin.
    private TimeSpan? _modelLoadTime;

    // Aperçu en direct : un seul passage de Whisper à la fois, annulé à l'arrêt.
    private readonly LiveTranscript _live = new();
    private CancellationTokenSource? _previewCts;
    private Task _previewTask = Task.CompletedTask;
    private TimeSpan _nextPreviewAt;

    // Micro enregistré, lu au début de chaque dictée (il peut changer entre deux).
    private string? _microphoneName;

    // Niveau affiché, qui retombe doucement après chaque crête pour rester lisible.
    private double _shownLevel;

    // Rien entendu après ce délai : le micro est sans doute coupé ou mal choisi.
    private static readonly TimeSpan NoSoundWarningDelay = TimeSpan.FromSeconds(3);
    // Sans données du micro depuis ce délai : débranché ou pilote bloqué.
    private static readonly TimeSpan NoDataWarningDelay = TimeSpan.FromSeconds(1.5);
    // Audio nouveau nécessaire avant un passage d'aperçu, et écart minimal entre deux.
    private static readonly TimeSpan MinPreviewAudio = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MinPreviewInterval = TimeSpan.FromSeconds(0.8);

    private void InitializeDictation()
    {
        UpdateDictateButton();

        // 50 ms pour un vumètre fluide ; le minuteur ne tourne que pendant l'écoute.
        _dictationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _dictationTimer.Tick += DictationTimer_Tick;

        // Chargement et libération du modèle affichés dans la barre d'état : on voit
        // quand la mémoire du GPU est prise et rendue.
        _transcriber.ModelStateChanged += (_, e) => Dispatcher.BeginInvoke(() =>
        {
            // Pendant une dictée, la barre d'état est au décompte puis au résultat :
            // le temps de chargement y sera ajouté à la fin.
            if (_recorder.IsRecording || _isTranscribing)
            {
                if (e.Loaded) _modelLoadTime = e.Elapsed;
                return;
            }

            if (e.Loaded)
            {
                StatusTextBlock.Text = Loc.Format("Status.VoiceModelLoaded", e.Backend, Seconds(e.Elapsed));
            }
            else
            {
                // À la suite du message en place : libéré juste après la dictée, le
                // modèle ne doit pas effacer le compte rendu de celle-ci.
                AppendStatus(Loc.Text("Status.VoiceModelUnloaded"));
            }
        });
    }

    private async void DictateButton_Click(object sender, RoutedEventArgs e)
    {
        // Gestionnaire async void : une exception non rattrapée terminerait le processus.
        try
        {
            if (_recorder.IsRecording)
            {
                await FinishDictationAsync();
            }
            else if (!_isTranscribing)
            {
                StartDictation();
            }
        }
        catch (Exception ex)
        {
            _dictationTimer?.Stop();
            _ = StopPreview();
            _recorder.Cancel();
            _isTranscribing = false;
            ShowDictationIdle();
            HideLivePanel();
            StatusTextBlock.Text = Loc.Format("Status.DictationFailed", ex.Message);
        }
    }

    private void StartDictation()
    {
        var voice = _config.Voice;
        if (!VoiceEngineStore.IsReady(voice.ModelFolder, WhisperModelCatalog.Find(voice.Model)))
        {
            StatusTextBlock.Text = Loc.Text("Status.VoiceNotInstalled");
            OpenSettings(dialog => dialog.ShowVoiceTab());
            return;
        }

        try
        {
            _recorder.Start();
        }
        catch (Exception ex)
        {
            StatusTextBlock.Text = Loc.Format("Status.MicrophoneUnavailable", ex.Message);
            return;
        }

        // Le modèle se charge pendant qu'on parle.
        _modelLoadTime = null;
        _transcriber.Preload(voice);

        _live.Reset();
        _previewCts = new CancellationTokenSource();
        _previewTask = Task.CompletedTask;
        _nextPreviewAt = TimeSpan.Zero;
        _shownLevel = 0;
        AudioLevelBar.Value = 0;
        _microphoneName = AudioRecorder.DefaultDeviceName();
        MicrophoneNameText.Text = _microphoneName ?? string.Empty;
        MicrophoneNameText.ToolTip = _microphoneName;
        MicrophoneNameText.Visibility = _microphoneName is null ? Visibility.Collapsed : Visibility.Visible;
        LiveDictationPanel.Visibility = Visibility.Visible;

        DictateButton.Icon = new SymbolIcon(SymbolRegular.RecordStop24);
        DictateButton.Appearance = ControlAppearance.Danger;
        _dictationTimer?.Start();
        DictationTimer_Tick(null, EventArgs.Empty);
    }

    private void DictationTimer_Tick(object? sender, EventArgs e)
    {
        var elapsed = _recorder.Elapsed;
        if (elapsed >= AudioRecorder.MaxDuration)
        {
            // Durée maximale atteinte : on transcrit ce qui a été dit.
            DictateButton_Click(DictateButton, new RoutedEventArgs());
            return;
        }

        var status = Loc.Format("Status.Listening", elapsed.ToString(@"m\:ss", CultureInfo.InvariantCulture));
        if (!_transcriber.IsLoaded)
        {
            status += " " + Loc.Text("Status.VoiceModelLoading");
        }

        // Comparé avant d'affecter : 20 mises à jour par seconde, une seule utile.
        if (StatusTextBlock.Text != status) StatusTextBlock.Text = status;

        UpdateAudioLevel();
        UpdateLiveText();
        StartPreviewIfDue(elapsed);
    }

    /// <summary>
    /// Vumètre en décibels, de -60 dBFS (barre vide) à 0 (pleine) : à l'échelle
    /// linéaire, une voix normale ne remplirait qu'un dixième de la barre.
    /// </summary>
    private void UpdateAudioLevel()
    {
        var level = _recorder.SinceLastData > NoDataWarningDelay ? 0 : _recorder.Level;
        var db = level > 0 ? 20 * Math.Log10(level) : -60;
        var target = Math.Clamp((db + 60) / 60, 0, 1);

        // Montée immédiate, descente d'environ une barre entière par seconde.
        _shownLevel = Math.Max(target, _shownLevel - 0.05);
        AudioLevelBar.Value = _shownLevel;
    }

    /// <summary>
    /// Texte reconnu (figé en couleur normale, provisoire en grisé), ou à défaut une
    /// invite, ou une alerte si le micro n'envoie rien d'audible.
    /// </summary>
    private void UpdateLiveText()
    {
        string? warning = null;
        if (_recorder.SinceLastData > NoDataWarningDelay)
        {
            warning = Loc.Text("Dictation.NoAudioData");
        }
        else if (!_recorder.HasHeardSound && _recorder.Elapsed >= NoSoundWarningDelay)
        {
            warning = _microphoneName is null
                ? Loc.Text("Dictation.NoSound")
                : Loc.Format("Dictation.NoSoundNamed", _microphoneName);
        }

        LiveMicIcon.Symbol = warning is null ? SymbolRegular.Mic24 : SymbolRegular.MicOff24;
        if (warning is not null)
        {
            ShowLiveMessage(warning, "SystemFillColorCautionBrush");
            return;
        }

        var committed = CleanPreview(_live.Committed);
        var tentative = CleanPreview(_live.Tentative);
        if (committed.Length == 0 && tentative.Length == 0)
        {
            var prompt = _transcriber.IsLoaded ? "Dictation.LiveListening" : "Dictation.LiveLoading";
            ShowLiveMessage(Loc.Text(prompt), "TextFillColorTertiaryBrush");
            return;
        }

        var key = committed + "\n" + tentative;
        if (LiveTextBlock.Tag as string == key) return;

        LiveTextBlock.Tag = key;
        LiveTextBlock.Inlines.Clear();
        LiveTextBlock.FontStyle = FontStyles.Normal;
        LiveTextBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        LiveTextBlock.Inlines.Add(new Run(committed));
        if (tentative.Length > 0)
        {
            var run = new Run((committed.Length > 0 ? " " : string.Empty) + tentative);
            run.SetResourceReference(TextElement.ForegroundProperty, "TextFillColorSecondaryBrush");
            LiveTextBlock.Inlines.Add(run);
        }

        LiveTextScroll.ScrollToEnd();
    }

    private void ShowLiveMessage(string message, string brushKey)
    {
        var key = "\u0001" + message;
        if (LiveTextBlock.Tag as string == key) return;

        LiveTextBlock.Tag = key;
        LiveTextBlock.Inlines.Clear();
        LiveTextBlock.Text = message;
        LiveTextBlock.FontStyle = FontStyles.Italic;
        LiveTextBlock.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brushKey);
    }

    // Mêmes mots retirés que dans le texte inséré, pour que l'aperçu lui ressemble.
    private string CleanPreview(string text) =>
        text.Length == 0
            ? text
            : SpeechTranscriber.RemoveWords(text, _config.Voice.RemovedWordsFor(_live.Language ?? _config.Voice.Language));

    /// <summary>
    /// Lance un passage d'aperçu sur l'audio arrivé depuis le dernier segment figé, si
    /// le précédent est fini et qu'assez d'audio nouveau est arrivé. Le délai suivant
    /// s'allonge si le passage a été lent (processeur sans carte graphique), pour ne
    /// pas occuper la machine en continu.
    /// </summary>
    private void StartPreviewIfDue(TimeSpan elapsed)
    {
        if (!_previewTask.IsCompleted || _previewCts is not { } cts || !_transcriber.IsLoaded) return;
        if (elapsed < _nextPreviewAt) return;

        var start = _live.WindowStart;
        var samples = _recorder.CopySamples(start);
        if (samples.Length < MinPreviewAudio.TotalSeconds * AudioRecorder.SampleRate) return;

        var config = _config.Voice;
        _previewTask = RunPreviewAsync(samples, start, config, elapsed, cts.Token);
    }

    private async Task RunPreviewAsync(float[] samples, int start, Models.VoiceConfig config, TimeSpan startedAt, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            // Hors du thread de l'interface : le vumètre continue de bouger pendant le passage.
            var segments = await Task.Run(() => _transcriber.PreviewAsync(samples, config, ct), ct);

            // Résultat arrivé après l'arrêt, ou d'une fenêtre déjà dépassée : ignoré.
            if (ct.IsCancellationRequested || segments is null || start != _live.WindowStart) return;

            _live.Apply(segments, samples.Length);
            UpdateLiveText();
        }
        catch (OperationCanceledException)
        {
            // Arrêt de la dictée pendant le passage.
        }
        catch
        {
            // L'aperçu n'est qu'un confort : une erreur réelle se reproduira, et sera
            // affichée, à la transcription finale.
        }
        finally
        {
            var next = MinPreviewInterval > watch.Elapsed ? MinPreviewInterval : watch.Elapsed;
            _nextPreviewAt = startedAt + watch.Elapsed + next;
        }
    }

    /// <summary>Annule le passage d'aperçu en cours ; la tâche renvoyée se termine avec lui.</summary>
    private Task StopPreview()
    {
        var task = _previewTask;
        if (_previewCts is { } cts)
        {
            _previewCts = null;
            cts.Cancel();
            // Libéré une fois le passage fini : il peut encore consulter le jeton.
            _ = task.ContinueWith(_ => cts.Dispose(), TaskScheduler.Default);
        }

        return task;
    }

    private void HideLivePanel()
    {
        LiveDictationPanel.Visibility = Visibility.Collapsed;
        LiveTextBlock.Tag = null;
        LiveTextBlock.Inlines.Clear();
    }

    private async Task FinishDictationAsync()
    {
        _dictationTimer?.Stop();
        _isTranscribing = true;
        DictateButton.IsEnabled = false;

        try
        {
            // L'aperçu rend la main au modèle avant la transcription de l'ensemble.
            var preview = StopPreview();
            var samples = await _recorder.StopAsync();
            await preview;
            ShowDictationIdle();
            DictateButton.IsEnabled = false;
            AudioLevelBar.Value = 0;
            LiveMicIcon.Symbol = SymbolRegular.Mic24;
            if (_live.Text.Length == 0)
            {
                ShowLiveMessage(Loc.Text("Dictation.Finalizing"), "TextFillColorTertiaryBrush");
            }

            StatusTextBlock.Text = Loc.Text(_transcriber.IsLoaded ? "Status.Transcribing" : "Status.VoiceModelLoading");
            var watch = Stopwatch.StartNew();
            var text = await _transcriber.TranscribeAsync(samples, _config.Voice);

            if (text.Length == 0)
            {
                StatusTextBlock.Text = Loc.Text("Status.NoSpeech");
                return;
            }

            InsertDictation(text);
            StatusTextBlock.Text = Loc.Format("Status.DictationInserted", Seconds(watch.Elapsed), SpeechTranscriber.Backend);
            if (_modelLoadTime is { } loadTime)
            {
                AppendStatus(Loc.Format("Status.VoiceModelLoadedIn", Seconds(loadTime)));
            }
        }
        finally
        {
            _isTranscribing = false;
            ShowDictationIdle();
            HideLivePanel();
        }
    }

    // Insertion au curseur, à la place de la sélection éventuelle, avec une espace
    // de séparation si le texte précédent n'en finit pas par une.
    private void InsertDictation(string text)
    {
        if (AnnotatedView.Visibility == Visibility.Visible)
        {
            HideAnnotations();
        }

        var start = InputTextBox.SelectionStart;
        if (start > 0 && !char.IsWhiteSpace(InputTextBox.Text[start - 1]))
        {
            text = " " + text;
        }

        InputTextBox.SelectedText = text;
        InputTextBox.Select(start + text.Length, 0);
        InputTextBox.Focus();
    }

    /// <summary>
    /// Fenêtre masquée ou paramètres ouverts en pleine écoute : l'enregistrement est
    /// abandonné. Les réglages pourraient changer le modèle attendu par la dictée.
    /// </summary>
    private void CancelDictation()
    {
        if (!_recorder.IsRecording) return;

        _dictationTimer?.Stop();
        var preview = StopPreview();
        _recorder.Cancel();
        ShowDictationIdle();
        HideLivePanel();
        StatusTextBlock.Text = Loc.Text("Status.DictationCancelled");

        // Le modèle préchargé pour cette dictée ne doit pas rester en mémoire. Après
        // l'aperçu en cours : avec un délai nul, le minuteur trouverait le modèle pris
        // et renoncerait à le libérer.
        var config = _config.Voice;
        _ = preview.ContinueWith(_ => _transcriber.ScheduleUnload(config), TaskScheduler.Default);
    }

    /// <summary>Le micro n'apparaît que si la reconnaissance vocale est activée.</summary>
    private void UpdateDictateButton() =>
        DictateButton.Visibility = _config.Voice.Enabled ? Visibility.Visible : Visibility.Collapsed;

    private void ShowDictationIdle()
    {
        DictateButton.Icon = new SymbolIcon(SymbolRegular.Mic24);
        DictateButton.Appearance = ControlAppearance.Secondary;
        DictateButton.IsEnabled = true;
    }

    private static string Seconds(TimeSpan duration) =>
        duration.TotalSeconds.ToString("0.0", CultureInfo.CurrentCulture);
}
