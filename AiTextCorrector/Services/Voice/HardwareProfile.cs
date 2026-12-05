using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using Whisper.net.LibraryLoader;

namespace AiTextCorrector.Services.Voice;

/// <summary>Carte graphique vue par DirectX, avec sa mémoire vidéo dédiée.</summary>
public sealed record GpuAdapter(string Name, uint VendorId, long DedicatedMemory)
{
    public const uint Nvidia = 0x10DE;
    public bool IsNvidia => VendorId == Nvidia;
}

/// <summary>
/// Ce que la machine sait faire pour la dictée, et ce qu'on en déduit : moteurs à
/// installer, meilleur moteur, modèle conseillé. Détecté une fois par lancement.
///
/// Ordre de préférence des moteurs (le chargeur de Whisper.net suit le même) :
///  1. CUDA 13, puis CUDA 12 : carte NVIDIA, avec les bibliothèques CUDA (cudart,
///     cuBLAS) installées par le kit CUDA de NVIDIA. Le plus rapide sur NVIDIA.
///  2. Vulkan : toute carte graphique dont le pilote fournit Vulkan (NVIDIA, AMD,
///     Intel), sans rien installer d'autre. Gardé en secours derrière CUDA.
///  3. CPU, ou CPU sans AVX pour les processeurs d'avant 2013 : toujours installé,
///     dernier recours si aucun moteur GPU ne démarre.
/// </summary>
public sealed class HardwareProfile
{
    private static readonly Lazy<HardwareProfile> CurrentProfile = new(Detect);

    // En dessous, le modèle Turbo complet (1,6 Go) ne tient pas confortablement en
    // mémoire vidéo avec le reste du bureau : on conseille la version compacte.
    private const long MinDedicatedMemoryForTurbo = 4L * 1024 * 1024 * 1024;

    public HardwareProfile(IReadOnlyList<GpuAdapter> gpus, bool hasVulkan, int cudaMajor, bool cpuHasAvx2)
    {
        Gpus = gpus;
        HasVulkan = hasVulkan;
        CudaMajor = cudaMajor;
        CpuHasAvx2 = cpuHasAvx2;
    }

    /// <summary>Profil de ce PC, détecté au premier appel.</summary>
    public static HardwareProfile Current => CurrentProfile.Value;

    public IReadOnlyList<GpuAdapter> Gpus { get; }

    /// <summary>Pilote graphique avec Vulkan (vulkan-1.dll, installé par les pilotes).</summary>
    public bool HasVulkan { get; }

    /// <summary>13 ou 12 si CUDA est utilisable sur une carte NVIDIA, sinon 0.</summary>
    public int CudaMajor { get; }

    /// <summary>AVX2 et FMA : requis par le moteur CPU standard.</summary>
    public bool CpuHasAvx2 { get; }

    /// <summary>Carte graphique principale : celle qui a le plus de mémoire dédiée.</summary>
    public GpuAdapter? MainGpu => Gpus.OrderByDescending(g => g.DedicatedMemory).FirstOrDefault();

    public RuntimeLibrary BestRuntime =>
        CudaMajor == 13 ? RuntimeLibrary.Cuda :
        CudaMajor == 12 ? RuntimeLibrary.Cuda12 :
        HasVulkan && Gpus.Count > 0 ? RuntimeLibrary.Vulkan :
        CpuRuntime;

    private RuntimeLibrary CpuRuntime => CpuHasAvx2 ? RuntimeLibrary.Cpu : RuntimeLibrary.CpuNoAvx;

    /// <summary>Moteurs à télécharger pour ce PC, du plus rapide au dernier recours.</summary>
    public IReadOnlyList<RuntimeLibrary> RuntimesToInstall
    {
        get
        {
            var list = new List<RuntimeLibrary>();
            if (CudaMajor == 13) list.Add(RuntimeLibrary.Cuda);
            if (CudaMajor == 12) list.Add(RuntimeLibrary.Cuda12);
            if (HasVulkan && Gpus.Count > 0) list.Add(RuntimeLibrary.Vulkan);
            list.Add(CpuRuntime);
            return list;
        }
    }

    /// <summary>Turbo avec une vraie carte graphique, Turbo compact sinon.</summary>
    public WhisperModel RecommendedModel =>
        BestRuntime is RuntimeLibrary.Cuda or RuntimeLibrary.Cuda12 or RuntimeLibrary.Vulkan &&
        MainGpu is { } gpu && gpu.DedicatedMemory >= MinDedicatedMemoryForTurbo
            ? WhisperModelCatalog.Find("large-v3-turbo")
            : WhisperModelCatalog.Find("large-v3-turbo-q5_0");

    /// <summary>Nom lisible d'un moteur, pour la barre d'état et les réglages.</summary>
    public static string Describe(RuntimeLibrary runtime) => runtime switch
    {
        RuntimeLibrary.Cuda => "NVIDIA CUDA",
        RuntimeLibrary.Cuda12 => "NVIDIA CUDA 12",
        RuntimeLibrary.Vulkan => "Vulkan",
        RuntimeLibrary.CpuNoAvx => "CPU (no AVX)",
        _ => "CPU",
    };

    public static HardwareProfile Detect()
    {
        var gpus = SafeDetect(DetectGpus, Array.Empty<GpuAdapter>());
        var hasNvidia = gpus.Any(g => g.IsNvidia);
        var cudaMajor = !hasNvidia ? 0
            : SafeDetect(() => HasCuda(13), false) ? 13
            : SafeDetect(() => HasCuda(12), false) ? 12
            : 0;

        return new HardwareProfile(
            gpus,
            File.Exists(Path.Combine(Environment.SystemDirectory, "vulkan-1.dll")),
            cudaMajor,
            Avx2.IsSupported && Fma.IsSupported);
    }

    // La détection ne doit jamais empêcher la dictée : en cas d'échec, on suppose
    // l'absence de la fonction, et le moteur CPU fera l'affaire.
    private static T SafeDetect<T>(Func<T> detect, T fallback)
    {
        try
        {
            return detect();
        }
        catch
        {
            return fallback;
        }
    }

    /// <summary>
    /// CUDA utilisable : les bibliothèques du kit CUDA de cette version sont
    /// trouvées (PATH), et le pilote voit au moins une carte. C'est ce que vérifie
    /// aussi Whisper.net au chargement ; le tester ici évite de télécharger 150 à
    /// 250 Mo de moteur qui ne pourrait pas démarrer.
    /// </summary>
    private static bool HasCuda(int major)
    {
        if (!NativeLibrary.TryLoad($"cublas64_{major}.dll", out var cublas)) return false;
        NativeLibrary.Free(cublas);

        if (!NativeLibrary.TryLoad($"cudart64_{major}.dll", out var cudart)) return false;
        try
        {
            if (!NativeLibrary.TryGetExport(cudart, "cudaGetDeviceCount", out var export)) return false;
            var getDeviceCount = Marshal.GetDelegateForFunctionPointer<CudaGetDeviceCount>(export);
            return getDeviceCount(out var count) == 0 && count > 0;
        }
        finally
        {
            NativeLibrary.Free(cudart);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int CudaGetDeviceCount(out int count);

    // ---- Cartes graphiques, par DXGI ----------------------------------------------
    // WMI (Win32_VideoController.AdapterRAM) plafonne à 4 Go et compte la mémoire
    // partagée des puces intégrées : DXGI donne la vraie mémoire dédiée.

    private static IReadOnlyList<GpuAdapter> DetectGpus()
    {
        var list = new List<GpuAdapter>();
        var iid = typeof(IDXGIFactory1).GUID;
        if (CreateDXGIFactory1(ref iid, out var factory) != 0) return list;

        try
        {
            for (uint i = 0; factory.EnumAdapters1(i, out var adapter) == 0; i++)
            {
                try
                {
                    adapter.GetDesc1(out var desc);
                    // Rendu logiciel de Microsoft (« Basic Render Driver ») : pas une carte.
                    if ((desc.Flags & DxgiAdapterFlagSoftware) != 0 || desc.VendorId == 0x1414) continue;
                    list.Add(new GpuAdapter(desc.Description.Trim(), desc.VendorId, (long)desc.DedicatedVideoMemory));
                }
                finally
                {
                    Marshal.ReleaseComObject(adapter);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }

        // Une même carte peut être listée deux fois (un écran sur chaque sortie).
        return list.Distinct().ToList();
    }

    private const uint DxgiAdapterFlagSoftware = 2;

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IDXGIFactory1 factory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DxgiAdapterDesc1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    // Interfaces COM déclarées dans l'ordre exact de leur table virtuelle ; les
    // méthodes jamais appelées n'occupent que leur place.
    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        void SetPrivateData();
        void SetPrivateDataInterface();
        void GetPrivateData();
        void GetParent();
        void EnumAdapters();
        void MakeWindowAssociation();
        void GetWindowAssociation();
        void CreateSwapChain();
        void CreateSoftwareAdapter();

        [PreserveSig]
        int EnumAdapters1(uint index, out IDXGIAdapter1 adapter);
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        void SetPrivateData();
        void SetPrivateDataInterface();
        void GetPrivateData();
        void GetParent();
        void EnumOutputs();
        void GetDesc();
        void CheckInterfaceSupport();

        [PreserveSig]
        int GetDesc1(out DxgiAdapterDesc1 desc);
    }
}
