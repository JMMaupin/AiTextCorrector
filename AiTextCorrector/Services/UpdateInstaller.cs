using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AiTextCorrector.Localization;
using AiTextCorrector.Setup;

namespace AiTextCorrector.Services;

/// <summary>Le fichier téléchargé n'est pas celui que la release annonce.</summary>
internal sealed class UpdateVerificationException(string message) : Exception(message);

/// <summary>
/// Mise à jour depuis l'application : télécharge l'exe de la release, vérifie son
/// empreinte SHA-256 et sa version, puis le lance. C'est alors l'installeur habituel
/// (SetupFlow) qui ferme cette instance, remplace la copie installée et relance
/// l'application, qui confirme par la bulle « Updated to version X ».
///
/// Pas de navigateur : sur un poste à plusieurs écrans et plusieurs fenêtres,
/// la page de la release s'ouvrait n'importe où, souvent hors de vue.
/// </summary>
internal static class UpdateInstaller
{
    /// <summary>Nom du fichier publié par release.cmd.</summary>
    public const string ExecutableName = "AiTextCorrector.exe";

    /// <summary>
    /// Dossier temporaire du téléchargement. Vidé avant chaque téléchargement, et au
    /// lancement suivant (CleanUp) : l'exe ne peut pas s'effacer pendant qu'il tourne.
    /// </summary>
    private static string DownloadDirectory { get; } = Path.Combine(Path.GetTempPath(), "AiTextCorrector-update");

    // Délai large (17 Mo sur une connexion lente), mais borné : une connexion figée
    // ne doit pas laisser l'onglet About bloqué indéfiniment.
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AiTextCorrector", AppInfo.Version));
        return client;
    }

    /// <summary>
    /// Télécharge et vérifie l'exe de la mise à jour ; renvoie son chemin. Progression
    /// de 0 à 1. Lève une exception en cas d'échec, fichier retiré.
    /// </summary>
    public static async Task<string> DownloadAsync(AvailableUpdate update, IProgress<double> progress,
                                                   CancellationToken cancellationToken)
    {
        if (!update.CanInstall) throw new InvalidOperationException("The release has no installable file.");

        CleanUp();
        Directory.CreateDirectory(DownloadDirectory);
        var path = Path.Combine(DownloadDirectory, ExecutableName);

        try
        {
            // L'empreinte d'abord : quelques octets, et inutile de télécharger 17 Mo
            // si elle est illisible.
            var expected = ParseChecksum(await Http.GetStringAsync(update.ChecksumUrl, cancellationToken));

            using var response = await Http.GetAsync(update.ExeUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = File.Create(path))
            {
                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    hash.AppendData(buffer, 0, read);
                    received += read;
                    if (total > 0) progress.Report((double)received / total.Value);
                }
            }

            var actual = Convert.ToHexString(hash.GetHashAndReset());
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new UpdateVerificationException(Loc.Text("About.ChecksumMismatch"));
            }

            // Garde-fou : la release doit contenir la version annoncée, sinon
            // l'installeur pourrait la refuser (plus ancienne) sans rien dire.
            var version = FileVersionInfo.GetVersionInfo(path).ProductVersion?.Split('+')[0] ?? "?";
            if (SetupFlow.CompareVersions(version, update.Version) != 0)
            {
                throw new UpdateVerificationException(Loc.Format("About.UnexpectedVersion", version, update.Version));
            }

            return path;
        }
        catch
        {
            CleanUp();
            throw;
        }
    }

    /// <summary>
    /// Lance l'exe téléchargé. Il remplace la copie installée, puis ferme cette
    /// instance (événement de sortie d'App) et démarre la nouvelle version.
    /// </summary>
    public static void Launch(string path)
    {
        Process.Start(new ProcessStartInfo(path)
        {
            WorkingDirectory = DownloadDirectory,
            UseShellExecute = false
        })?.Dispose();
    }

    /// <summary>Supprime le téléchargement précédent, s'il en reste un.</summary>
    public static void CleanUp()
    {
        try
        {
            if (Directory.Exists(DownloadDirectory)) Directory.Delete(DownloadDirectory, recursive: true);
        }
        catch
        {
            // Exe encore en cours d'exécution : il partira au prochain nettoyage.
        }
    }

    // Format de release.cmd : « <64 chiffres hexadécimaux>  AiTextCorrector.exe ».
    private static string ParseChecksum(string content)
    {
        var token = content.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries) is [var first, ..] ? first : string.Empty;
        if (token.Length != 64 || token.Any(c => !Uri.IsHexDigit(c)))
        {
            throw new UpdateVerificationException(Loc.Text("About.ChecksumUnreadable"));
        }

        return token;
    }
}
