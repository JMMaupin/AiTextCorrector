using System;
using System.Collections.Generic;
using System.Linq;

namespace AiTextCorrector.Services.Voice;

/// <summary>Modèle Whisper téléchargeable (format ggml de whisper.cpp).</summary>
/// <param name="Id">Identifiant enregistré dans la configuration.</param>
/// <param name="FolderName">Sous-dossier du modèle (et de son moteur) dans le dossier choisi.</param>
/// <param name="FileName">Nom du fichier sur Hugging Face et sur le disque.</param>
/// <param name="Size">Taille exacte en octets, vérifiée après téléchargement.</param>
/// <param name="Sha256">Empreinte publiée par Hugging Face (oid LFS), vérifiée elle aussi.</param>
/// <param name="LabelKey">Clé du libellé affiché (Localization).</param>
public sealed record WhisperModel(string Id, string FolderName, string FileName, long Size, string Sha256, string LabelKey)
{
    public Uri DownloadUri => new($"https://huggingface.co/ggerganov/whisper.cpp/resolve/main/{FileName}");
}

/// <summary>
/// Modèles proposés. Tous sont multilingues : les variantes « .en » ne comprennent
/// que l'anglais. Tailles et empreintes relevées sur
/// https://huggingface.co/api/models/ggerganov/whisper.cpp/tree/main (2026-12-05).
/// </summary>
public static class WhisperModelCatalog
{
    public static IReadOnlyList<WhisperModel> All { get; } = new[]
    {
        // Large v3 avec un décodeur allégé : précision proche de large-v3, bien plus rapide.
        new WhisperModel("large-v3-turbo", "Whisper Large v3 Turbo", "ggml-large-v3-turbo.bin", 1_624_555_275,
            "1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69", "Voice.ModelTurbo"),
        // Même modèle quantifié sur 5 bits : trois fois plus léger, pour un PC sans GPU.
        new WhisperModel("large-v3-turbo-q5_0", "Whisper Large v3 Turbo Q5", "ggml-large-v3-turbo-q5_0.bin", 574_041_195,
            "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2", "Voice.ModelTurboCompact"),
        // Le plus précis, mais deux fois plus lourd et nettement plus lent que turbo.
        new WhisperModel("large-v3", "Whisper Large v3", "ggml-large-v3.bin", 3_095_033_483,
            "64d182b440b98d5203c4f9bd541544d84c605196c4f7b845dfa11fb23594d1e2", "Voice.ModelLarge"),
    };

    public static WhisperModel Default => All[0];

    /// <summary>Modèle de cet identifiant, ou le modèle par défaut s'il est inconnu.</summary>
    public static WhisperModel Find(string? id) =>
        All.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Default;
}
