using System;
using System.Windows;
using AiTextCorrector.Localization;
using AiTextCorrector.Models;
using AiTextCorrector.Services;

namespace AiTextCorrector.Settings;

/// <summary>
/// Réglages regroupés en onglets (raccourci, clés API, prompts, langue, voix, à propos), enregistrés
/// ensemble par un seul bouton : rien n'est écrit tant qu'un onglet est invalide.
/// Seule exception, une traduction de l'interface est enregistrée dès qu'elle est
/// faite : elle a coûté un appel à l'IA, et ne change rien tant qu'elle n'est pas choisie.
/// </summary>
public partial class SettingsWindow : Wpf.Ui.Controls.FluentWindow
{
    private readonly AppConfig _config;
    private readonly ConfigService _configService;
    private readonly Func<HotkeyConfig, bool> _tryApplyHotkey;

    public SettingsWindow(AppConfig config, ConfigService configService, ApiKeyStore keyStore,
                          MultiProviderCorrectionService aiService, Func<HotkeyConfig, bool> tryApplyHotkey)
    {
        InitializeComponent();
        _config = config;
        _configService = configService;
        _tryApplyHotkey = tryApplyHotkey;

        HotkeyPanel.Load(config.Hotkey);
        KeysPanel.Load(keyStore);
        PromptPanel.Load(config.Prompts);
        LanguagePanel.Load(config, keyStore, aiService);
        VoicePanel.Load(config.Voice);

        // Fermeture pendant un téléchargement : il est interrompu, et reprendra plus tard.
        Closing += (_, _) => VoicePanel.CancelDownload();
    }

    /// <summary>Ouvre la fenêtre sur l'onglet de la dictée (micro cliqué sans modèle).</summary>
    public void ShowVoiceTab() => Tabs.SelectedItem = VoiceTab;

    /// <summary>Ouvre la fenêtre sur l'onglet About (mise à jour disponible).</summary>
    public void ShowAboutTab() => Tabs.SelectedItem = AboutTab;

    /// <summary>Faux si la configuration n'a pas pu être écrite sur le disque.</summary>
    public bool ConfigSaved { get; private set; }

    // L'onglet About n'a rien à enregistrer ni à annuler : Save et Cancel y sont
    // masqués, la croix ou Échap ferment la fenêtre. Les modifications faites dans les
    // autres onglets restent en attente, à enregistrer depuis l'un d'eux.
    private void Tabs_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        // L'événement remonte aussi des listes déroulantes contenues dans les onglets.
        if (!ReferenceEquals(e.OriginalSource, Tabs)) return;

        FooterButtons.Visibility = IsAboutTabSelected ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool IsAboutTabSelected => ReferenceEquals(Tabs.SelectedItem, AboutTab);

    // Échap passe d'ordinaire par Cancel (IsCancel), inactif une fois masqué.
    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == System.Windows.Input.Key.Escape && IsAboutTabSelected)
        {
            e.Handled = true;
            Close();
        }
    }

    // Pas d'enregistrement pendant une traduction : la langue choisie serait celle
    // d'avant, et la nouvelle n'apparaîtrait qu'à la prochaine ouverture. Ni pendant
    // un téléchargement du modèle, dont le dossier et le modèle sont figés.
    private void Panel_BusyChanged(object? sender, EventArgs e) =>
        SaveButton.IsEnabled = !LanguagePanel.IsBusy && !VoicePanel.IsBusy;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        // Contrôles d'abord, écritures ensuite : on montre l'onglet fautif.
        if (!HotkeyPanel.IsValid)
        {
            Tabs.SelectedItem = HotkeyTab;
            return;
        }

        if (!PromptPanel.Validate())
        {
            Tabs.SelectedItem = PromptsTab;
            return;
        }

        // Le raccourci en premier : c'est la seule opération qui peut encore échouer.
        if (HotkeyPanel.IsChanged && !_tryApplyHotkey(HotkeyPanel.Selected))
        {
            HotkeyPanel.MarkUnavailable();
            Tabs.SelectedItem = HotkeyTab;
            return;
        }

        KeysPanel.Apply();
        PromptPanel.StoreIn(_config.Prompts);
        VoicePanel.StoreIn(_config.Voice);
        _config.UiLanguage = LanguagePanel.Selected;
        ConfigSaved = _configService.Save(_config);

        // Toujours réappliquée : une traduction complétée dans l'onglet doit apparaître
        // même si la langue n'a pas changé.
        Localizer.Instance.SetLanguage(_config.UiLanguage);

        DialogResult = true;
    }
}
