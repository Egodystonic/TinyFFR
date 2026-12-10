using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Egodystonic.TinyFFR.Factory;

namespace Egodystonic.TinyFFR.Testing;

public static class CommonTestSupportFunctions {
	const string BuildOutputDir = "build_output";
#if DEBUG
	const string ConfiguredBuildDir = "Debug";
#else
	const string ConfiguredBuildDir = "Release";
#endif
	static readonly Func<string, string>[] PossibleFileNameMutations = [
		f => $"{f}.dll",
		f => $"{f}.so",
		f => $"lib{f}.so",
		f => $"{f}.dylib",
		f => $"lib{f}.dylib",
		f => $"lib{f}",
	]; 

	public static void ResolveNativeAssembliesFromBuildOutputDir() {
		NativeLibrary.SetDllImportResolver(
			typeof(ITinyFfrFactory).Assembly,
			(libName, assy, searchPath) => {
				var filePath = FindNativeLibraryInBuildOutputDir(libName);
				return filePath == null ? IntPtr.Zero : NativeLibrary.Load(filePath, assy, searchPath);
			}
		);
	}

	public static string? FindNativeLibraryInBuildOutputDir(string libName) {
		var curDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

		while (curDir != null) {
			var containedDirectories = Directory.GetDirectories(curDir).Select(Path.GetFileName);
			if (containedDirectories.Any(d => d != null && d.Equals(BuildOutputDir, StringComparison.OrdinalIgnoreCase))) {
				var expectedFilePath = Path.Combine(curDir, "build_output", ConfiguredBuildDir);
				return PossibleFileNameMutations.Select(f => Path.Combine(expectedFilePath, f(libName))).FirstOrDefault(File.Exists);
			}

			curDir = Directory.GetParent(curDir)?.FullName;
		}
		return null;
	}
}