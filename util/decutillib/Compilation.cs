using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using NUnit.Framework;

namespace DecUtilLib
{
    [System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
    public static class Compilation
    {
        private static Dictionary<Assembly, MemoryStream> AssemblyStreams = new Dictionary<Assembly, MemoryStream>();

        public static Assembly Compile(string src, Assembly[] assemblies)
        {
            Capabilities.Require(Capability.RuntimeCompile);
            return CompileWithRoslyn(src, assemblies);
        }

        // Kept out of Compile so a runtime without Roslyn's assemblies (the interpreted wasm cells leave them out) gets as far as the capability check; compiling a method that names Roslyn's types loads them.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Assembly CompileWithRoslyn(string src, Assembly[] assemblies)
        {
            var compilation = Build(src, assemblies, Path.GetRandomFileName() + ".DynComp.dll");

            var ms = new MemoryStream();
            Emit(compilation, ms);
            ms.Seek(0, SeekOrigin.Begin);

            var assembly = AssemblyLoadContext.Default.LoadFromStream(ms);
            AssemblyStreams[assembly] = ms;
            return assembly;
        }

        // Writes the assembly to disk without loading it.
        public static void CompileToFile(string src, Assembly[] assemblies, string assemblyName, string path)
        {
            Capabilities.Require(Capability.RuntimeCompile);
            CompileToFileWithRoslyn(src, assemblies, assemblyName, path);
        }

        // See CompileWithRoslyn.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CompileToFileWithRoslyn(string src, Assembly[] assemblies, string assemblyName, string path)
        {
            var compilation = Build(src, assemblies, assemblyName);

            using (var stream = File.Create(path))
            {
                Emit(compilation, stream);
            }
        }

        private static CSharpCompilation Build(string src, Assembly[] assemblies, string assemblyName)
        {
            var syntaxTree = CSharpSyntaxTree.ParseText(src);
            var refPaths = new[] {
                    typeof(object).GetTypeInfo().Assembly.Location,
                    typeof(Dec.Dec).GetTypeInfo().Assembly.Location,
                    typeof(NUnit.Framework.Assert).GetTypeInfo().Assembly.Location,
                    typeof(Compilation).GetType().GetTypeInfo().Assembly.Location,
                    Path.Combine(Path.GetDirectoryName(typeof(System.Runtime.GCSettings).GetTypeInfo().Assembly.Location), "netstandard.dll"),
                    Path.Combine(Path.GetDirectoryName(typeof(System.Runtime.GCSettings).GetTypeInfo().Assembly.Location), "System.Runtime.dll"),
                    Path.Combine(Path.GetDirectoryName(typeof(System.Runtime.GCSettings).GetTypeInfo().Assembly.Location), "System.Collections.dll"),
                };

            var references = refPaths.Select(r => MetadataReference.CreateFromFile(r)).Concat(assemblies.Select(asm =>
            {
                if (AssemblyStreams.ContainsKey(asm))
                {
                    var stream = AssemblyStreams[asm];
                    stream.Seek(0, SeekOrigin.Begin);
                    return MetadataReference.CreateFromStream(stream);
                }
                else
                {
                    return MetadataReference.CreateFromFile(asm.Location);
                }
            })).ToArray();


            return CSharpCompilation.Create(
                assemblyName,
                syntaxTrees: new[] { syntaxTree },
                references: references,
                options: new CSharpCompilationOptions(Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        }

        private static void Emit(CSharpCompilation compilation, Stream stream)
        {
            var result = compilation.Emit(stream);
            if (!result.Success)
            {
                Assert.IsTrue(false, string.Join("\n", result.Diagnostics.Take(10).Select(err => err.ToString())));
            }
        }
    }
}
