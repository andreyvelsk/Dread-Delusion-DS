using System;
using System.Collections.Generic;
using System.IO;
using AssetRipper.Primitives;
using Cpp2IL.Core;
using Cpp2IL.Core.Api;
using Cpp2IL.Core.InstructionSets;
using Cpp2IL.Core.OutputFormats;
using Cpp2IL.Core.ProcessingLayers;
using Il2CppInterop.Generator;
using Il2CppInterop.Generator.Runners;
using LibCpp2IL;

namespace InteropGen
{
    /// <summary>
    /// Offline generation of BepInEx 6 IL2CPP interop assemblies.
    ///
    /// Repeats exactly what BepInEx.Unity.IL2CPP.Il2CppInteropManager does:
    ///   1) Cpp2IL.Core builds dummy assemblies from GameAssembly.dll + global-metadata.dat
    ///      (in memory, as AsmResolver objects);
    ///   2) Il2CppInterop.Generator turns them into interop assemblies in BepInEx/interop.
    ///
    /// Needed because on the device (Wine/Box64) step (1) crashes with
    /// AccessViolationException. Here it runs natively on a Mac.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length < 3)
            {
                Console.Error.WriteLine(
                    "usage: interop-gen <GameAssembly.dll> <global-metadata.dat> <outputDir> [unityLibsDir] [unityVersion]");
                return 2;
            }

            string gameAssembly = args[0];
            string globalMetadata = args[1];
            string outputDir = args[2];
            string unityLibsDir = args.Length > 3 ? args[3] : null;
            string unityVersion = args.Length > 4 ? args[4] : "2022.3.60f1";

            Directory.CreateDirectory(outputDir);

            try
            {
                Console.WriteLine($"[cpp2il] init: assembly={gameAssembly}");
                Console.WriteLine($"[cpp2il] init: metadata={globalMetadata}");
                Console.WriteLine($"[cpp2il] init: unity={unityVersion}");

                InstructionSetRegistry.RegisterInstructionSet<X86InstructionSet>(DefaultInstructionSets.X86_32);
                InstructionSetRegistry.RegisterInstructionSet<X86InstructionSet>(DefaultInstructionSets.X86_64);
                LibCpp2IlBinaryRegistry.RegisterBuiltInBinarySupport();

                Cpp2IlApi.InitializeLibCpp2Il(gameAssembly, globalMetadata, ParseUnityVersion(unityVersion));

                var layers = new List<Cpp2IlProcessingLayer> { new AttributeInjectorProcessingLayer() };
                foreach (Cpp2IlProcessingLayer layer in layers)
                {
                    layer.PreProcess(Cpp2IlApi.CurrentAppContext, layers);
                }

                foreach (Cpp2IlProcessingLayer layer in layers)
                {
                    layer.Process(Cpp2IlApi.CurrentAppContext);
                }

                Console.WriteLine("[cpp2il] building dummy assemblies...");
                var assemblies = new AsmResolverDllOutputFormatDefault().BuildAssemblies(Cpp2IlApi.CurrentAppContext);
                Console.WriteLine($"[cpp2il] built {assemblies.Count} assemblies");

                LibCpp2IlMain.Reset();
                Cpp2IlApi.CurrentAppContext = null;

                var options = new GeneratorOptions
                {
                    GameAssemblyPath = null,
                    Source = assemblies,
                    OutputDir = outputDir,
                    UnityBaseLibsDir = (unityLibsDir != null && Directory.Exists(unityLibsDir)) ? unityLibsDir : null,
                    ObfuscatedNamesRegex = null
                };

                Console.WriteLine("[interop] generating interop assemblies...");
                Il2CppInteropGenerator.Create(options).AddInteropAssemblyGenerator().Run();
                Console.WriteLine("[interop] done");

                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[fatal] " + ex);
                return 1;
            }
        }

        /// <summary>Parses a string like "2022.3.60f1" into a UnityVersion.</summary>
        private static UnityVersion ParseUnityVersion(string s)
        {
            string core = s ?? "";
            int suffix = core.IndexOfAny(new[] { 'f', 'a', 'b', 'p', 'x' });
            if (suffix >= 0)
            {
                core = core.Substring(0, suffix);
            }

            string[] parts = core.Split('.');
            ushort major = parts.Length > 0 && ushort.TryParse(parts[0], out ushort m0) ? m0 : (ushort)0;
            ushort minor = parts.Length > 1 && ushort.TryParse(parts[1], out ushort m1) ? m1 : (ushort)0;
            ushort build = parts.Length > 2 && ushort.TryParse(parts[2], out ushort m2) ? m2 : (ushort)0;
            return new UnityVersion(major, minor, build);
        }
    }
}
