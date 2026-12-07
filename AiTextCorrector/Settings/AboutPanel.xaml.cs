using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Navigation;
using AiTextCorrector.Localization;
using AiTextCorrector.Services;

namespace AiTextCorrector.Settings;

/// <summary>
/// Onglet « About » : auteur, version, lien du dépôt, et état de la vérification
/// des mises à jour, avec un bouton pour la relancer à la main.
/// </summary>
public partial class AboutPanel : UserControl
{
    // Mêmes couleurs que l'état du modèle vocal (VoiceSettingsPanel).
    private static readonly Brush ErrorBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
    private static readonly Brush SuccessBrush = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));

    public AboutPanel()
    {
        InitializeComponent();
        VersionText.Text = Loc.Format("About.Version", AppInfo.Version);

        // Événements statiques : abonnement le temps de l'affichage seulement, sinon
        // le service garderait en vie chaque fenêtre Settings déjà fermée.
        Loaded += (_, _) =>
        {
            UpdateCheckService.CheckStarted += OnCheckStarted;
            UpdateCheckService.Checked += OnChecked;
            ShowUpdateState();
        };
        Unloaded += (_, _) =>
        {
            UpdateCheckService.CheckStarted -= OnCheckStarted;
            UpdateCheckService.Checked -= OnChecked;
        };
    }

    private void OnCheckStarted(object? sender, EventArgs e) => ShowUpdateState();

    private void OnChecked(object? sender, UpdateCheckResult e) => ShowUpdateState();

    private async void CheckNowButton_Click(object sender, RoutedEventArgs e) =>
        await UpdateCheckService.CheckAsync(interactive: true);

    private void ShowUpdateState()
    {
        CheckNowButton.IsEnabled = !UpdateCheckService.IsChecking;
        UpdateStatusText.Inlines.Clear();
        UpdateDetailText.Text = string.Empty;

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
                SetStatus(Loc.Format("About.UpdateAvailable", result.Update.Version), null);
                UpdateStatusText.Inlines.Add(new Run(" "));
                UpdateStatusText.Inlines.Add(CreateLink(Loc.Text("About.Download"), result.Update.PageUrl));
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

    // Liens ouverts dans le navigateur par défaut.
    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // Aucun navigateur associé : le lien reste lisible et copiable à la main.
        }
        e.Handled = true;
    }
}
