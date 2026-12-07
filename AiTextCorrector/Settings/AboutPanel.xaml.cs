using System;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Navigation;
using AiTextCorrector.Localization;
using AiTextCorrector.Services;

namespace AiTextCorrector.Settings;

/// <summary>
/// Onglet « About » : auteur, version, lien du dépôt, état de la vérification des
/// mises à jour (bouton pour la relancer à la main), et installation d'une mise à
/// jour disponible sans passer par le navigateur.
/// </summary>
public partial class AboutPanel : UserControl
{
    // Mêmes couleurs que l'état du modèle vocal (VoiceSettingsPanel).
    private static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
    private static readonly Brush SuccessBrush = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));

    // Installation en cours : version visée, sinon null.
    private string? _installingVersion;

    // Téléchargement vérifié : l'installeur a pris le relais et va redémarrer l'application.
    private bool _installLaunched;

    private double _downloadProgress;

    // Raison du dernier échec d'installation, affichée jusqu'au prochain essai.
    private string? _installError;

    private CancellationTokenSource? _installCancellation;
    private bool _closeHooked;

    public AboutPanel()
    {
        InitializeComponent();
        VersionText.Text = Loc.Format("About.Version", AppInfo.Version);

        // Événements statiques : abonnement le temps de l'affichage seulement, sinon
        // le service garderait en vie chaque fenêtre Settings déjà fermée. Le panneau,
        // lui, survit aux changements d'onglet : l'installation en cours continue.
        Loaded += (_, _) =>
        {
            UpdateCheckService.CheckStarted += OnCheckStarted;
            UpdateCheckService.Checked += OnChecked;
            HookWindowClosed();
            ShowUpdateState();
        };
        Unloaded += (_, _) =>
        {
            UpdateCheckService.CheckStarted -= OnCheckStarted;
            UpdateCheckService.Checked -= OnChecked;
        };
    }

    // Fermeture de Settings pendant le téléchargement : il est abandonné.
    private void HookWindowClosed()
    {
        if (_closeHooked || Window.GetWindow(this) is not { } window) return;

        _closeHooked = true;
        window.Closed += (_, _) => _installCancellation?.Cancel();
    }

    private void OnCheckStarted(object? sender, EventArgs e) => ShowUpdateState();

    private void OnChecked(object? sender, UpdateCheckResult e) => ShowUpdateState();

    private async void CheckNowButton_Click(object sender, RoutedEventArgs e) =>
        await UpdateCheckService.CheckAsync(interactive: true);

    private async void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (UpdateCheckService.LastResult?.Update is not { CanInstall: true } update || _installingVersion is not null) return;

        _installingVersion = update.Version;
        _installError = null;
        _downloadProgress = 0;
        _installCancellation = new CancellationTokenSource();
        ShowUpdateState();

        try
        {
            // Progress<T> rapporte sur le thread de l'interface, où il a été créé.
            var progress = new Progress<double>(value =>
            {
                _downloadProgress = value;
                ShowUpdateState();
            });
            var path = await UpdateInstaller.DownloadAsync(update, progress, _installCancellation.Token);

            // L'exe vérifié remplace la copie installée, puis ferme cette instance et
            // relance l'application : rien d'autre à faire ici.
            _installLaunched = true;
            ShowUpdateState();
            UpdateInstaller.Launch(path);
        }
        catch (OperationCanceledException) when (_installCancellation.IsCancellationRequested)
        {
            _installingVersion = null;
        }
        catch (Exception ex)
        {
            _installingVersion = null;
            _installLaunched = false;

            // Vérification : message déjà rédigé. Réseau (TLS, DNS…) : le message
            // interne est souvent le plus parlant.
            _installError = ex is UpdateVerificationException ? ex.Message : ex.InnerException?.Message ?? ex.Message;
            ShowUpdateState();
        }
    }

    private void ShowUpdateState()
    {
        UpdateStatusText.Inlines.Clear();
        UpdateDetailText.Text = string.Empty;
        DownloadProgress.Visibility = Visibility.Collapsed;
        InstallButton.Visibility = Visibility.Collapsed;
        CheckNowButton.Visibility = Visibility.Visible;
        CheckNowButton.IsEnabled = !UpdateCheckService.IsChecking;

        if (_installingVersion is not null)
        {
            ShowInstallProgress(_installingVersion);
            return;
        }

        if (UpdateCheckService.IsChecking)
        {
            SetStatus(Loc.Text("About.Checking"), null);
            return;
        }

        var result = UpdateCheckService.LastResult;
        if (result is null)
        {
            SetStatus(Loc.Text("About.NotChecked"), null);
            return;
        }

        switch (result.Status)
        {
            case UpdateCheckStatus.UpToDate:
                SetStatus(Loc.Text("About.UpToDate"), SuccessBrush);
                break;

            // Exe de test, plus récent que la release : rien à installer.
            case UpdateCheckStatus.NewerThanRelease:
                SetStatus(Loc.Format("About.NewerThanRelease", result.LatestVersion ?? "?"), SuccessBrush);
                break;

            case UpdateCheckStatus.UpdateAvailable when result.Update is not null:
                ShowAvailableUpdate(result.Update);
                break;

            default:
                SetStatus(Loc.Format("About.CheckFailed", result.Error ?? "?"), ErrorBrush);
                break;
        }

        // Après un échec, l'heure utile est celle de la dernière vérification réussie.
        if (result.Succeeded)
        {
            UpdateDetailText.Text = Loc.Format("About.LastChecked", FormatTime(result.CheckedAt));
        }
        else if (UpdateCheckService.LastSuccessAt is { } lastSuccess)
        {
            UpdateDetailText.Text = Loc.Format("About.LastSuccess", FormatTime(lastSuccess));
        }
    }

    // Mise à jour disponible : bouton d'installation à la place de « Check now », et
    // notes de version consultables dans le navigateur pour qui le souhaite.
    private void ShowAvailableUpdate(AvailableUpdate update)
    {
        if (_installError is null)
        {
            SetStatus(Loc.Format("About.UpdateAvailable", update.Version), null);
        }
        else
        {
            SetStatus(Loc.Format("About.UpdateFailed", _installError), ErrorBrush);
        }

        UpdateStatusText.Inlines.Add(new Run(" "));
        UpdateStatusText.Inlines.Add(CreateLink(Loc.Text("About.ReleaseNotes"), update.PageUrl));

        // Release sans exe ou sans empreinte : seule la page reste proposée.
        if (update.CanInstall)
        {
            InstallButton.Visibility = Visibility.Visible;
            InstallButton.IsEnabled = true;
            CheckNowButton.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowInstallProgress(string version)
    {
        InstallButton.Visibility = Visibility.Visible;
        InstallButton.IsEnabled = false;
        CheckNowButton.Visibility = Visibility.Collapsed;

        if (_installLaunched)
        {
            SetStatus(Loc.Format("About.Installing", version), null);
            return;
        }

        var percent = (int)Math.Round(_downloadProgress * 100);
        SetStatus(Loc.Format("About.Downloading", version, percent), null);
        DownloadProgress.Value = _downloadProgress;
        DownloadProgress.Visibility = Visibility.Visible;
    }

    private void SetStatus(string text, Brush? brush)
    {
        UpdateStatusText.Inlines.Add(new Run(text));
        if (brush is null)
        {
            UpdateStatusText.ClearValue(TextBlock.ForegroundProperty);
        }
        else
        {
            UpdateStatusText.Foreground = brush;
        }
    }

    private Hyperlink CreateLink(string text, string url)
    {
        var link = new Hyperlink(new Run(text)) { NavigateUri = new Uri(url) };
        link.SetResourceReference(TextElement.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        link.RequestNavigate += Link_RequestNavigate;
        return link;
    }

    // Date et heure courtes, au format de Windows.
    private static string FormatTime(DateTime time) => time.ToString("g", CultureInfo.CurrentCulture);

    // Liens ouverts dans le navigateur par défaut, au-dessus de nos fenêtres.
    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            BrowserLauncher.Open(e.Uri.AbsoluteUri);
        }
        catch
        {
            // Aucun navigateur associé : le lien reste lisible et copiable à la main.
        }
        e.Handled = true;
    }
}
