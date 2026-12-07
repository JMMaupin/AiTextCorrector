using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using AiTextCorrector.Setup;

namespace AiTextCorrector.Services;

/// <summary>
/// Release GitHub plus récente que la version qui tourne. ExeUrl et ChecksumUrl :
/// fichiers publiés par release.cmd (AiTextCorrector.exe et son empreinte SHA-256),
/// null s'ils manquent à la release ; seule la page reste alors proposée.
/// </summary>
internal sealed record AvailableUpdate(string Version, string PageUrl, string? ExeUrl, string? ChecksumUrl)
{
    public bool CanInstall => ExeUrl is not null && ChecksumUrl is not null;
}

internal enum UpdateCheckStatus
{
    /// <summary>La version qui tourne est la dernière release.</summary>
    UpToDate,

    /// <summary>Version plus récente que la dernière release : exe de test (publish.cmd).</summary>
    NewerThanRelease,

    UpdateAvailable,

    /// <summary>GitHub n'a pas pu être lu : hors ligne, VPN, quota de l'API.</summary>
    Failed
}

/// <summary>
/// Issue d'une vérification, horodatée (heure locale). Interactive : demandée depuis
/// l'onglet About, qui montre lui-même le résultat (pas de bulle en plus).
/// </summary>
internal sealed record UpdateCheckResult(
    UpdateCheckStatus Status,
    DateTime CheckedAt,
    string? LatestVersion = null,
    AvailableUpdate? Update = null,
    string? Error = null,
    bool Interactive = false)
{
    public bool Succeeded => Status != UpdateCheckStatus.Failed;
}

/// <summary>
/// Vérifie, sur les releases GitHub du dépôt, si une version plus récente existe.
///
/// Seule la dernière release publiée compte (l'API exclut brouillons et
/// pré-versions). Une version locale égale ou plus récente, cas des exe de test
/// produits par publish.cmd avant la release, ne signale rien.
///
/// Le dernier résultat est partagé : la boucle de la fenêtre principale et l'onglet
/// About de Settings le lisent, et chaque nouvelle vérification le signale (Checked).
/// Toutes les méthodes s'appellent depuis le thread de l'interface.
/// </summary>
internal static class UpdateCheckService
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/JMMaupin/AiTextCorrector/releases/latest";
    private const string ReleasesPageUrl = "https://github.com/JMMaupin/AiTextCorrector/releases/latest";

    // Délai court : la vérification est un confort, elle ne doit jamais traîner.
    private static readonly HttpClient Http = CreateClient();

    // Vérification en cours, partagée : un clic sur « Check now » pendant la
    // vérification automatique n'envoie pas une seconde requête.
    private static Task<UpdateCheckResult>? _pending;

    /// <summary>Dernier résultat, ou null si aucune vérification n'a encore abouti ou échoué.</summary>
    public static UpdateCheckResult? LastResult { get; private set; }

    /// <summary>Instant de la dernière vérification aboutie, ou null.</summary>
    public static DateTime? LastSuccessAt { get; private set; }

    public static bool IsChecking => _pending is not null;

    /// <summary>Levé au début d'une vérification.</summary>
    public static event EventHandler? CheckStarted;

    /// <summary>Levé à la fin de chaque vérification, aboutie ou non.</summary>
    public static event EventHandler<UpdateCheckResult>? Checked;

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        // GitHub refuse les requêtes sans User-Agent.
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AiTextCorrector", AppInfo.Version));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    /// <summary>Lance une vérification, ou rejoint celle en cours. Ne lève jamais d'exception.</summary>
    public static Task<UpdateCheckResult> CheckAsync(bool interactive = false)
    {
        if (_pending is not null) return _pending;

        _pending = RunCheckAsync(interactive);
        CheckStarted?.Invoke(null, EventArgs.Empty);
        return _pending;
    }

    private static async Task<UpdateCheckResult> RunCheckAsync(bool interactive)
    {
        var result = await QueryGitHubAsync() with { Interactive = interactive };

        LastResult = result;
        if (result.Succeeded) LastSuccessAt = result.CheckedAt;
        _pending = null;

        Checked?.Invoke(null, result);
        return result;
    }

    private static async Task<UpdateCheckResult> QueryGitHubAsync()
    {
        try
        {
            using var response = await Http.GetAsync(LatestReleaseUrl);
            if (!response.IsSuccessStatusCode)
            {
                return Failure($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
            }

            await using var stream = await response.Content.ReadAsStreamAsync();
            using var document = await JsonDocument.ParseAsync(stream);
            var root = document.RootElement;

            // Tags au format « vX.Y.Z » (release.cmd).
            var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag)) return Failure("no release tag");
            var latest = tag.TrimStart('v', 'V');

            var comparison = SetupFlow.CompareVersions(latest, AppInfo.Version);
            if (comparison == 0) return new UpdateCheckResult(UpdateCheckStatus.UpToDate, DateTime.Now, latest);
            if (comparison < 0) return new UpdateCheckResult(UpdateCheckStatus.NewerThanRelease, DateTime.Now, latest);

            var page = root.TryGetProperty("html_url", out var urlElement) ? urlElement.GetString() : null;
            var update = new AvailableUpdate(latest, string.IsNullOrWhiteSpace(page) ? ReleasesPageUrl : page,
                AssetUrl(root, UpdateInstaller.ExecutableName), AssetUrl(root, UpdateInstaller.ExecutableName + ".sha256"));
            return new UpdateCheckResult(UpdateCheckStatus.UpdateAvailable, DateTime.Now, latest, update);
        }
        catch (Exception ex)
        {
            // Réseau, TLS, délai dépassé, JSON inattendu : signalé dans About seulement.
            // Délai dépassé : le message externe le dit. Sinon (TLS, DNS…), le plus
            // parlant est souvent celui de l'exception interne.
            return Failure(ex is TaskCanceledException
                ? ex.Message
                : ex.InnerException?.Message ?? ex.Message);
        }
    }

    // Adresse de téléchargement d'un fichier de la release, ou null s'il n'y est pas.
    private static string? AssetUrl(JsonElement release, string name)
    {
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;

        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.TryGetProperty("name", out var assetName) &&
                string.Equals(assetName.GetString(), name, StringComparison.OrdinalIgnoreCase) &&
                asset.TryGetProperty("browser_download_url", out var url))
            {
                return url.GetString();
            }
        }

        return null;
    }

    private static UpdateCheckResult Failure(string error) =>
        new(UpdateCheckStatus.Failed, DateTime.Now, Error: error);
}
