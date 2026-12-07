using System;
using System.Diagnostics;
using System.Windows;
using AiTextCorrector.Interop;

namespace AiTextCorrector.Services;

/// <summary>
/// Ouvre une adresse dans le navigateur par défaut.
///
/// Un clic sur un lien semblait sans effet (lien Download de l'onglet About, v1.8.0) :
/// la page s'ouvrait bien, mais derrière. Deux causes, deux remèdes :
/// - un navigateur déjà lancé reçoit l'adresse, mais Windows lui refuse le premier
///   plan (il fait seulement clignoter son icône) : notre processus, au premier plan
///   au moment du clic, l'y autorise explicitement ;
/// - la fenêtre principale et Settings sont « toujours au premier plan » (Topmost) :
///   elles quittent ce plan le temps que le navigateur apparaisse, et le retrouvent
///   dès qu'on revient sur elles.
/// </summary>
internal static class BrowserLauncher
{
    /// <summary>Lève une exception si aucun navigateur n'a pu être lancé.</summary>
    public static void Open(string url)
    {
        LowerTopmostWindows();
        NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private static void LowerTopmostWindows()
    {
        foreach (Window window in Application.Current.Windows)
        {
            if (!window.Topmost) continue;

            window.Topmost = false;

            void Restore(object? sender, EventArgs e)
            {
                window.Activated -= Restore;
                window.Topmost = true;
            }

            window.Activated += Restore;
        }
    }
}
