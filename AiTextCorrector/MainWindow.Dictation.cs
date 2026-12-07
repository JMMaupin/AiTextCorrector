using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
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

    private void InitializeDictation()
    {
        UpdateDictateButton();

        _dictationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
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
            _recorder.Cancel();
            _isTranscribing = false;
            ShowDictationIdle();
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

        StatusTextBlock.Text = Loc.Format("Status.Listening", elapsed.ToString(@"m\:ss", CultureInfo.InvariantCulture));
        if (!_transcriber.IsLoaded)
        {
            AppendStatus(Loc.Text("Status.VoiceModelLoading"));
        }
    }

    private async Task FinishDictationAsync()
    {
        _dictationTimer?.Stop();
        _isTranscribing = true;
        DictateButton.IsEnabled = false;

        try
        {
            var samples = await _recorder.StopAsync();
            ShowDictationIdle();
            DictateButton.IsEnabled = false;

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
        _recorder.Cancel();
        ShowDictationIdle();
        StatusTextBlock.Text = Loc.Text("Status.DictationCancelled");

        // Le modèle préchargé pour cette dictée ne doit pas rester en mémoire.
        _transcriber.ScheduleUnload(_config.Voice);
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
