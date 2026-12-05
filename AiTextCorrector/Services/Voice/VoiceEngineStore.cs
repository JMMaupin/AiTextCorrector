using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AiTextCorrector.Localization;
using Whisper.net.LibraryLoader;

namespace AiTextCorrector.Services.Voice;

/// <summary>Avancement d'une installation : octets reçus sur le total, ou vérification en cours.</summary>
public readonly record struct InstallProgress(long Done, long Total, bool Verifying);

/// <summary>
/// Fichiers de la dictée dans le dossier choisi par l'utilisateur : le modèle Whisper
/// et les moteurs natifs whisper.cpp adaptés à la machine (<see cref="HardwareProfile"/>).
///
/// Chaque modèle a son sous-dossier, nommé d'après lui, qui contient aussi ses
/// moteurs : <c>G:\AI Models\Whisper Large v3 Turbo\</c>. Le dossier se suffit à
/// lui-même, et le supprimer retire tout. Les moteurs sont dupliqués si l'on
/// télécharge plusieurs modèles, ce qui reste modeste devant la taille de ceux-ci.
///
/// Les moteurs ne sont pas embarqués dans l'exe : selon la machine, il en faut de
/// 2 Mo (CPU) à 250 Mo (CUDA 12), et la dictée est facultative. Seuls ceux qui
/// servent sur ce PC sont téléchargés, depuis les paquets NuGet officiels de
/// Whisper.net, et rangés dans la disposition que son chargeur attend
/// (runtimes\cuda\win-x64, runtimes\vulkan\win-x64, runtimes\win-x64…).
/// </summary>
public static class VoiceEngineStore
{
    /// <summary>
    /// Version des paquets natifs. DOIT être celle du paquet Whisper.net du csproj :
    /// la partie managée et les DLL natives évoluent ensemble. En la changeant, mettre
    /// à jour les tailles et empreintes ci-dessous (fichiers .nupkg.sha512 de NuGet).
    /// </summary>
    public const string RuntimeVersion = "1.9.1";

    private sealed record RuntimePackage(RuntimeLibrary Library, string Id, string[] TargetPath, long Size, string Sha512Base64);

    private static readonly RuntimePackage[] RuntimePackages =
    {
        new(RuntimeLibrary.Cuda, "whisper.net.runtime.cuda.windows", new[] { "runtimes", "cuda", "win-x64" }, 142_586_522,
            "J7ZyOZmhgrZCZLGNKNoIxWGcDQYYTsqiDYaHTqAiy/Yo3wN/7UAXqPEA9IICmGwp8X0WZBNkcD86934yALgEZQ=="),
        new(RuntimeLibrary.Cuda12, "whisper.net.runtime.cuda12.windows", new[] { "runtimes", "cuda12", "win-x64" }, 250_058_371,
            "pzvo217y8nHPcZav82zJ/uHstnsCFpNn6dodrOi2WjwY3j7xyPcBBhGXeRvvpRuZiRY0cuT8BETcY9nKGqVOZw=="),
        new(RuntimeLibrary.Vulkan, "whisper.net.runtime.vulkan", new[] { "runtimes", "vulkan", "win-x64" }, 36_867_136,
            "hRYbrj76y09g38wZccGb3DvNiempYMq6Zf6FX/gKzxjS2Ff1JeTZ/XSSuJ0UgU13q/TAsD/Gl/Ctu0PmNcFjdA=="),
        new(RuntimeLibrary.Cpu, "whisper.net.runtime", new[] { "runtimes", "win-x64" }, 18_482_556,
            "oirjgKsR/CtqwA75asLFN4TyM9mgDoRXIpqrT623oTRMsek49dYvwhnEIT1w2ggYlaE/IdLEf8Bz2NEb0dOA7Q=="),
        new(RuntimeLibrary.CpuNoAvx, "whisper.net.runtime.noavx", new[] { "runtimes", "noavx", "win-x64" }, 2_531_679,
            "6aCOCkDtrunZK4qrQ/P07iyLSBLv+esp3p8xz+qFffpKX4d5hXqFwkTSm66CZRipW8Cc0LnSQN9xfmAB0JvpUg=="),
    };

    // Fichier posé une fois un paquet extrait en entier : un dossier sans lui vient
    // d'une extraction interrompue et sera refait.
    private const string CompleteMarker = ".complete";

    // Pas de délai global : un modèle de 3 Go prend plusieurs minutes sur une
    // connexion lente. L'annulation passe par le jeton.
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static string ModelDirectory(string folder, WhisperModel model) => Path.Combine(folder, model.FolderName);

    /// <summary>Dossier des moteurs natifs, versionné pour qu'une mise à jour ne mélange pas les DLL.</summary>
    public static string EngineDirectory(string folder, WhisperModel model) =>
        Path.Combine(ModelDirectory(folder, model), $"whisper.net-{RuntimeVersion}");

    public static string ModelPath(string folder, WhisperModel model) =>
        Path.Combine(ModelDirectory(folder, model), model.FileName);

    public static bool IsModelInstalled(string folder, WhisperModel model)
    {
        if (string.IsNullOrWhiteSpace(folder)) return false;
        var file = new FileInfo(ModelPath(folder, model));
        return file.Exists && file.Length == model.Size;
    }

    /// <summary>
    /// La dictée peut fonctionner : le modèle est là, avec au moins un moteur. Un
    /// moteur plus rapide peut manquer (<see cref="MissingRuntimes"/>) : il sera
    /// proposé dans les réglages, sans bloquer la dictée en attendant.
    /// </summary>
    public static bool IsReady(string folder, WhisperModel model) =>
        IsModelInstalled(folder, model) && RuntimePackages.Any(p => IsRuntimeInstalled(folder, model, p));

    /// <summary>Moteurs utiles sur ce PC qui ne sont pas encore téléchargés.</summary>
    public static IReadOnlyList<RuntimeLibrary> MissingRuntimes(string folder, WhisperModel model, HardwareProfile profile) =>
        PackagesFor(profile).Where(p => !IsRuntimeInstalled(folder, model, p)).Select(p => p.Library).ToList();

    /// <summary>Octets restant à télécharger pour ce modèle et les moteurs de ce PC.</summary>
    public static long PendingDownloadSize(string folder, WhisperModel model, HardwareProfile profile) =>
        PackagesFor(profile).Where(p => !IsRuntimeInstalled(folder, model, p)).Sum(p => p.Size) +
        (IsModelInstalled(folder, model) ? 0 : model.Size);

    /// <summary>
    /// Télécharge ce qui manque : les moteurs de ce PC, puis le modèle. Reprend un
    /// téléchargement interrompu là où il s'était arrêté (fichier .part) ; chaque
    /// fichier est vérifié par son empreinte avant d'être mis en place.
    /// </summary>
    public static async Task InstallAsync(string folder, WhisperModel model, HardwareProfile profile,
                                          IProgress<InstallProgress> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(ModelDirectory(folder, model));

        var missingPackages = PackagesFor(profile).Where(p => !IsRuntimeInstalled(folder, model, p)).ToList();
        var modelMissing = !IsModelInstalled(folder, model);
        var total = missingPackages.Sum(p => p.Size) + (modelMissing ? model.Size : 0);
        if (total == 0) return;

        EnsureFreeSpace(folder, total);

        long done = 0;
        void Report(long bytes, bool verifying = false)
        {
            done += bytes;
            progress.Report(new InstallProgress(done, total, verifying));
        }

        foreach (var package in missingPackages)
        {
            await InstallRuntimeAsync(EngineDirectory(folder, model), package, Report, ct);
        }

        if (modelMissing)
        {
            var target = ModelPath(folder, model);
            var part = target + ".part";
            await DownloadAsync(model.DownloadUri, part, model.Size, b => Report(b), ct);

            Report(0, verifying: true);
            if (!await HasSha256Async(part, model.Sha256, ct))
            {
                File.Delete(part);
                throw new InvalidDataException(Loc.Format("Voice.CorruptDownload", model.FileName));
            }

            File.Move(part, target, overwrite: true);
        }
    }

    private static IEnumerable<RuntimePackage> PackagesFor(HardwareProfile profile) =>
        RuntimePackages.Where(p => profile.RuntimesToInstall.Contains(p.Library));

    private static string RuntimeDirectory(string engineDirectory, RuntimePackage package) =>
        Path.Combine(new[] { engineDirectory }.Concat(package.TargetPath).ToArray());

    private static bool IsRuntimeInstalled(string folder, WhisperModel model, RuntimePackage package) =>
        !string.IsNullOrWhiteSpace(folder) &&
        File.Exists(Path.Combine(RuntimeDirectory(EngineDirectory(folder, model), package), CompleteMarker));

    private static async Task InstallRuntimeAsync(string engineDirectory, RuntimePackage package,
                                                  Action<long, bool> report, CancellationToken ct)
    {
        var directory = RuntimeDirectory(engineDirectory, package);
        Directory.CreateDirectory(directory);

        var nupkg = Path.Combine(engineDirectory, $"{package.Id}.{RuntimeVersion}.nupkg.part");
        var uri = new Uri($"https://api.nuget.org/v3-flatcontainer/{package.Id}/{RuntimeVersion}/{package.Id}.{RuntimeVersion}.nupkg");
        await DownloadAsync(uri, nupkg, package.Size, b => report(b, false), ct);

        await using (var stream = File.OpenRead(nupkg))
        {
            var hash = Convert.ToBase64String(await SHA512.HashDataAsync(stream, ct));
            if (hash != package.Sha512Base64)
            {
                stream.Close();
                File.Delete(nupkg);
                throw new InvalidDataException(Loc.Format("Voice.CorruptDownload", package.Id));
            }
        }

        // Un .nupkg est une archive zip : seules les DLL Windows x64 sont extraites.
        using (var archive = ZipFile.OpenRead(nupkg))
        {
            foreach (var entry in archive.Entries.Where(e =>
                         e.FullName.StartsWith("build/win-x64/", StringComparison.OrdinalIgnoreCase) &&
                         e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                entry.ExtractToFile(Path.Combine(directory, entry.Name), overwrite: true);
            }
        }

        File.Delete(nupkg);
        await File.WriteAllTextAsync(Path.Combine(directory, CompleteMarker), RuntimeVersion, ct);
    }

    private static async Task DownloadAsync(Uri uri, string part, long size, Action<long> onBytes,
                                            CancellationToken ct)
    {
        long existing = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (existing > size)
        {
            File.Delete(part);
            existing = 0;
        }

        if (existing == size)
        {
            onBytes(existing);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (existing > 0)
        {
            request.Headers.Range = new RangeHeaderValue(existing, null);
        }

        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        // Serveur qui ignore la reprise : il renvoie tout le fichier, on repart de zéro.
        if (existing > 0 && response.StatusCode != HttpStatusCode.PartialContent)
        {
            existing = 0;
        }

        onBytes(existing);

        await using var output = new FileStream(part, existing > 0 ? FileMode.Append : FileMode.Create,
            FileAccess.Write, FileShare.None, bufferSize: 1 << 20, useAsync: true);
        await using var input = await response.Content.ReadAsStreamAsync(ct);

        var buffer = new byte[1 << 20];
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
            onBytes(read);
        }
    }

    private static async Task<bool> HasSha256Async(string path, string expectedHex, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 1 << 20, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, ct);
        return string.Equals(Convert.ToHexString(hash), expectedHex, StringComparison.OrdinalIgnoreCase);
    }

    private static void EnsureFreeSpace(string folder, long needed)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            if (string.IsNullOrEmpty(root)) return;

            var free = new DriveInfo(root).AvailableFreeSpace;
            // Marge de 200 Mo : un disque rempli à ras bord gêne tout le système.
            if (free < needed + 200L * 1024 * 1024)
            {
                throw new IOException(Loc.Format("Voice.NotEnoughSpace", root, FormatSize(needed), FormatSize(free)));
            }
        }
        catch (ArgumentException)
        {
            // Chemin réseau (\\serveur\partage) : DriveInfo ne sait pas le mesurer.
        }
    }

    /// <summary>Taille lisible, en unités décimales comme sur Hugging Face (1 GB = 10⁹ octets).</summary>
    public static string FormatSize(long bytes) =>
        bytes >= 1_000_000_000
            ? $"{bytes / 1_000_000_000.0:0.0} GB"
            : $"{Math.Max(1, bytes / 1_000_000)} MB";
}
