using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

// ===================================================================================================================================
// Script constants
// ===================================================================================================================================

// Directory structures
const string ScriptDirName = "ThirdParty";
const string BuildOutputDirName = "build_output";
const string InterimInstallDirName = "install";
const string ThirdPartyNativeDirPath = "TinyFFR.Native/third_party";
const string ThirdPartyNativeBinariesDirName = "binaries";
const string ThirdPartyNativeHeadersDirName = "headers";
var interimInstallBinaryFolderNames = new[] { "bin", "lib" };
var interimInstallHeaderFolderNames = new[] { "include" };

// Commandline args of each third-party dependency
const string LibAssimp = "assimp";
const string LibFilament = "filament";
const string LibSdl = "sdl";
var libs = new[] { LibAssimp, LibFilament, LibSdl };

// Build incantations for each lib
const string RepoRootDirToken = "%REPODIR%";
const string BuildOutputDirToken = "%BUILDOUTDIR%";
const string ConfigurationToken = "%CONFIG%";
const string ConfigurationToLowerToken = "%CONFIG_LOWER%";
var commandLists = new Dictionary<string, List<string>> { [LibAssimp] = new(), [LibFilament] = new(), [LibSdl] = new() };

//		Use clang on Linux
if (OperatingSystem.IsLinux()) {
	Environment.SetEnvironmentVariable("CC", "/usr/bin/clang");
	Environment.SetEnvironmentVariable("CXX", "/usr/bin/clang++");
}

var windowsToolsetArg = OperatingSystem.IsWindows() ? "-T v143 " : "";

const string WebGpuArg = "webgpu";
var webGpuRequested = Environment.GetCommandLineArgs().Any(a => a.Equals(WebGpuArg, StringComparison.OrdinalIgnoreCase));
var filamentWebGpuCmakeArg = !webGpuRequested ? "" : OperatingSystem.IsLinux() ? "-DFILAMENT_SUPPORTS_WEBGPU=ON -DDAWN_USE_X11=OFF " : "-DFILAMENT_SUPPORTS_WEBGPU=ON ";
var filamentWebGpuBuildShArg = webGpuRequested ? "-W " : "";

const string WebArg = "web";
const string WebOutputDirName = "web";
const string WebCompileFlags = "-fwasm-exceptions -sWASM_LEGACY_EXCEPTIONS=0 -msimd128 -Wno-unused-template";
var webRequested = Environment.GetCommandLineArgs().Any(a => a.Equals(WebArg, StringComparison.OrdinalIgnoreCase));
string[] webFilamentTargets = ["filament", "backend", "utils", "filabridge", "filaflat", "geometry", "ibl", "image", "ktxreader", "zstd"];

//		Assimp
if (OperatingSystem.IsMacOS()) {
	commandLists[LibAssimp].AddRange(
		$"cmake -DCMAKE_INSTALL_PREFIX={InterimInstallDirName} -DCMAKE_BUILD_TYPE={ConfigurationToken} -DASSIMP_BUILD_ZLIB=OFF -DASSIMP_INSTALL=ON -DASSIMP_BUILD_TESTS=OFF \"{RepoRootDirToken}/CMakeLists.txt\"",
		$"cmake --build . --config {ConfigurationToken}",
		$"cmake --build . --target install --config {ConfigurationToken}"
	);
}
else {
	commandLists[LibAssimp].AddRange(
		$"cmake {windowsToolsetArg}-DCMAKE_INSTALL_PREFIX={InterimInstallDirName} -DCMAKE_BUILD_TYPE={ConfigurationToken} -DASSIMP_INSTALL=ON -DASSIMP_BUILD_TESTS=OFF \"{RepoRootDirToken}/CMakeLists.txt\"",
		$"cmake --build . --config {ConfigurationToken}",
		$"cmake --build . --target install --config {ConfigurationToken}"
	);
}

//		SDL
commandLists[LibSdl].AddRange(
	$"cmake {windowsToolsetArg}-DCMAKE_INSTALL_PREFIX={InterimInstallDirName} -DCMAKE_BUILD_TYPE={ConfigurationToken} \"{RepoRootDirToken}/CMakeLists.txt\"",
	$"cmake --build . --config {ConfigurationToken}",
	$"cmake --build . --target install --config {ConfigurationToken}"
);

//		Filament
if (OperatingSystem.IsMacOS()) {
	commandLists[LibFilament].AddRange(
		$"/bin/bash \"{RepoRootDirToken}/build.sh\" -c -i {filamentWebGpuBuildShArg}{ConfigurationToken}",
		$"/bin/bash -c \"rm -rf \\\"{InterimInstallDirName}\"\\\"",
		$"/bin/bash -c \"mkdir -p \\\"{InterimInstallDirName}\"\\\"",
		$"/bin/bash -c \"cp -R \\\"{RepoRootDirToken}/out/{ConfigurationToLowerToken}/filament/.\\\" \\\"{InterimInstallDirName}\\\"\""
	);
}
else {
	if (OperatingSystem.IsWindows()) {
		commandLists[LibFilament].AddRange(
			$"cmake {windowsToolsetArg}-DCMAKE_INSTALL_PREFIX={InterimInstallDirName} " +
				$"-DFILAMENT_SUPPORTS_OPENGL=ON -DFILAMENT_INSTALL_BACKEND_TEST=OFF -DFILAMENT_SKIP_SAMPLES=ON -DFILAMENT_SUPPORTS_METAL=OFF -DFILAMENT_SUPPORTS_VULKAN=ON -DFILAMENT_ENABLE_RTTI=ON {filamentWebGpuCmakeArg}" +
				$"\"{RepoRootDirToken}/CMakeLists.txt\"",
			$"cmake --build . --config {ConfigurationToken}"
		);
	}
	else if (OperatingSystem.IsLinux()) {
		commandLists[LibFilament].AddRange(
			$"cmake -G Ninja -DCMAKE_INSTALL_PREFIX={InterimInstallDirName} -DCMAKE_BUILD_TYPE={ConfigurationToken} " +
				$"-DFILAMENT_SUPPORTS_OPENGL=ON -DFILAMENT_INSTALL_BACKEND_TEST=OFF -DFILAMENT_SKIP_SAMPLES=ON -DFILAMENT_SUPPORTS_METAL=OFF -DFILAMENT_SUPPORTS_VULKAN=ON -DFILAMENT_SUPPORTS_WAYLAND=ON -DFILAMENT_ENABLE_RTTI=ON {filamentWebGpuCmakeArg}" +
				$"\"{RepoRootDirToken}/CMakeLists.txt\"",
			$"ninja"
		);
	}
	else {
		throw new InvalidOperationException($"Unsupported OS '{Environment.OSVersion}'.");
	}
	commandLists[LibFilament].AddRange(
		$"cmake --build . --target install --config {ConfigurationToken}"
	);
}



// Commandline args + ordering of build configurations in this script
const string DebugConfiguration = "Debug";
const string ReleaseConfiguration = "Release";
var configurations = new[] { DebugConfiguration, ReleaseConfiguration };

// Commandline args + ordering of steps in this script
const string BuildStep = "build";
const string CopyStep = "copy";
var stepNames = new[] { BuildStep, CopyStep };

// Translates source file destination locations
// Returning null indicates "skip this file"
// Otherwise function is expected to return new relative path (fileData.RelativeDestination if untouched)
// All path slashes are forward-slash, never backslash
var installDirTranslations = new Dictionary<string, Func<TargetFileData, string?>> {
	[LibAssimp] = fileData => {
		if (fileData.RelativeSource.Contains("cmake/")) return null;

		return fileData.RelativeDestination.Replace("assimp/", "");
	},
	[LibFilament] = fileData => {
		if (fileData.RelativeSource.Contains("bin/")) return null;

		return fileData.RelativeDestination
			.Replace("pkgconfig/", "")
			.Replace("x86_64/", "")
			.Replace("arm64/", "");
	},
	[LibSdl] = fileData => {
		return fileData.RelativeDestination.Replace("SDL2/", "");
	}
};

// Additional header source directories that we need to build TinyFFR.Native (not always exported by default)
var additionalHeaderSourceDirs = new Dictionary<string, string[]> {
	[LibAssimp] = [],
	[LibFilament] = ["libs/bluevk/include"],
	[LibSdl] = []
};

// Additional header source files that we need to build TinyFFR.Native (not always exported by default)
var additionalHeaderSourceFiles = new Dictionary<string, (string Source, string Destination)[]> {
	[LibAssimp] = [],
	[LibFilament] = [
		("third_party/tinyexr/tinyexr.h", "tinyexr/tinyexr.h"),
		("third_party/tinyexr/exr_reader.hh", "tinyexr/exr_reader.hh"),
		("third_party/tinyexr/streamreader.hh", "tinyexr/streamreader.hh"),
		("third_party/libz/zlib.h", "zlib/zlib.h"),
		("third_party/libz/zconf.h", "zlib/zconf.h"),
		("libs/utils/include/utils/JobSystem.h", "utils/JobSystem.h"),
		("libs/utils/include/utils/WorkStealingDequeue.h", "utils/WorkStealingDequeue.h"),
		("libs/utils/include/utils/Condition.h", "utils/Condition.h"),
		("libs/utils/include/utils/generic/Condition.h", "utils/generic/Condition.h"),
		("libs/utils/include/utils/architecture.h", "utils/architecture.h")
	],
	[LibSdl] = []
};

// Additional binaries that we want to link against to build TinyFFR.Native
var additionalBinarySources = new Dictionary<string, (string RelativeDir, string LibName)[]> {
	[LibAssimp] = [],
	[LibFilament] = [("third_party/libz/tnt", "z")],
	[LibSdl] = []
};

// ===================================================================================================================================
// Script starts here
// ===================================================================================================================================

// 1 -- Set up directories
Console.WriteLine("Starting Third Party Build & Copy");

var scriptDir = Directory.GetCurrentDirectory();

if (!Path.GetFileName(scriptDir)?.Equals(ScriptDirName, StringComparison.OrdinalIgnoreCase) ?? false) {
	throw new InvalidOperationException($"You must execute this script from within the '{ScriptDirName}' directory (current dir = '{Path.GetFileName(scriptDir)}').");
}

var interimBuildOutputDir = Directory
	.GetDirectories(scriptDir)
	.SingleOrDefault(d => Path.GetFileName(d)?.Equals(BuildOutputDirName, StringComparison.OrdinalIgnoreCase) ?? false);

if (interimBuildOutputDir == null) {
	interimBuildOutputDir = Directory.CreateDirectory(BuildOutputDirName).FullName;
}

var repositoryRootDir = Directory.GetParent(scriptDir)?.FullName;

if (repositoryRootDir == null) {
	throw new InvalidOperationException($"Can not find repository root (should be parent of {scriptDir} but this dir has no parent).");
}
var thirdPartyNativeDir = Path.Combine(repositoryRootDir, ThirdPartyNativeDirPath);

if (!Directory.Exists(thirdPartyNativeDir)) {
	_ = Directory.CreateDirectory(thirdPartyNativeDir);
}

string GetBuildOutputPath(string lib, string configuration) {
	return Path.Combine(interimBuildOutputDir, lib, configuration);
}
string GetThirdPartyRepoRootPath(string lib) {
	return Path.Combine(scriptDir, lib);
}
string GetInterimInstallDirPath(string lib, string configuration) {
	return Path.Combine(interimBuildOutputDir, lib, configuration, InterimInstallDirName);
}
string GetDestinationBinariesPath(string lib, string configuration) {
	return Path.Combine(thirdPartyNativeDir, ThirdPartyNativeBinariesDirName, lib.ToLowerInvariant(), configuration.ToLowerInvariant());
}
string GetDestinationHeadersPath(string lib) {
	return Path.Combine(thirdPartyNativeDir, ThirdPartyNativeHeadersDirName, lib.ToLowerInvariant());
}


// 2 -- Parse command line args
var commandLineLibArg = libs.FirstOrDefault(l => Environment.GetCommandLineArgs().Any(a => a.Equals(l, StringComparison.OrdinalIgnoreCase)));
var commandLineConfigArg = configurations.FirstOrDefault(c => Environment.GetCommandLineArgs().Any(a => a.Equals(c, StringComparison.OrdinalIgnoreCase)));
var commandLineStepArg = stepNames.FirstOrDefault(s => Environment.GetCommandLineArgs().Any(a => a.Equals(s, StringComparison.OrdinalIgnoreCase)));

Console.WriteLine($"Script Dir: {scriptDir}");
Console.WriteLine($"Interim Build Output Dir: {interimBuildOutputDir}");
Console.WriteLine($"Third Party Native Dir: {thirdPartyNativeDir}");
if (commandLineLibArg == null) {
	Console.WriteLine("Executing for all third-party dependencies.");
}
else {
	Console.WriteLine($"Executing for dependency '{commandLineLibArg}' only.");
}
if (commandLineConfigArg == null) {
	Console.WriteLine("Executing for all configurations.");
}
else {
	Console.WriteLine($"Executing for configuration '{commandLineConfigArg}' only.");
}
if (commandLineStepArg == null) {
	Console.WriteLine("Executing all steps.");
}
else {
	Console.WriteLine($"Executing step '{commandLineStepArg}' only.");
}
Console.WriteLine($"Filament WebGPU backend: {(webGpuRequested ? "included" : "not included")} (pass '{WebGpuArg}' to include it).");

// 3 -- Execute according to commandline
if (webRequested) {
	if (!OperatingSystem.IsLinux()) throw new InvalidOperationException("The web build is only supported on Linux.");
	foreach (var configuration in configurations) {
		if (commandLineConfigArg != null && configuration != commandLineConfigArg) continue;
		BuildWeb(configuration);
	}
	Console.WriteLine("Script completed successfully.");
	return;
}

if (commandLineStepArg == null || commandLineStepArg == BuildStep) {
	foreach (var configuration in configurations) {
		if (commandLineConfigArg != null && configuration != commandLineConfigArg) continue;

		if (commandLineLibArg != null) {
			BuildLib(commandLineLibArg, configuration);
		}
		else {
			BuildLib(LibAssimp, configuration);
			BuildLib(LibFilament, configuration);
			BuildLib(LibSdl, configuration);
		}
	}
}
if (commandLineStepArg == null || commandLineStepArg == CopyStep) {
	foreach (var configuration in configurations) {
		if (commandLineConfigArg != null && configuration != commandLineConfigArg) continue;

		if (commandLineLibArg != null) {
			CopyLib(commandLineLibArg, configuration);
		}
		else {
			CopyLib(LibAssimp, configuration);
			CopyLib(LibFilament, configuration);
			CopyLib(LibSdl, configuration);
		}
	}
}

Console.WriteLine("Script completed successfully.");

// 4 -- Local functions for each step
void BuildLib(string lib, string configuration) {
	try {
		Console.WriteLine();
		Console.WriteLine($"===============================================");
		Console.WriteLine($"BUILD | {lib.ToUpperInvariant()} | {configuration}");
		Console.WriteLine($"===============================================");
		Console.WriteLine($"Beginning build for {lib}...");
		if (OperatingSystem.IsLinux()) Environment.SetEnvironmentVariable("CXXFLAGS", lib == LibAssimp ? null : "-stdlib=libc++");
		if (OperatingSystem.IsWindows()) Environment.SetEnvironmentVariable("CXXFLAGS", lib == LibFilament ? "/D__EXCEPTIONS" : null);
		var buildOutputDir = GetBuildOutputPath(lib, configuration);
		var thirdPartyRepoRootDir = GetThirdPartyRepoRootPath(lib);
		if (Directory.Exists(buildOutputDir)) Directory.Delete(buildOutputDir, true);
		Directory.CreateDirectory(buildOutputDir);
		Directory.SetCurrentDirectory(buildOutputDir);
		Console.WriteLine($"Build output directory: {buildOutputDir}");
		Console.WriteLine($"Repository root directory: {thirdPartyRepoRootDir}");
		Console.WriteLine();

		foreach (var invocation in commandLists[lib]) {
			var parsedInvocation = invocation
				.Replace(RepoRootDirToken, thirdPartyRepoRootDir)
				.Replace(BuildOutputDirToken, buildOutputDir)
				.Replace(ConfigurationToken, configuration)
				.Replace(ConfigurationToLowerToken, configuration.ToLowerInvariant());

			var invocationSplit = parsedInvocation.Split(' ');
			var commandletName = invocationSplit[0];
			var args = String.Join(' ', invocationSplit[1..]);

			Console.WriteLine();
			Console.WriteLine($"> {commandletName} {args}");
			var process = Process.Start(commandletName, args);
			process.WaitForExit();
			if (process.ExitCode != 0) throw new InvalidOperationException($"Process exit code was 0x{process.ExitCode:X}!");
			Console.WriteLine();
		}

		if (OperatingSystem.IsMacOS()) {
			foreach (var (relativeDir, libName) in additionalBinarySources[lib]) {
				var sourceFile = FindAdditionalBinary(lib, configuration, relativeDir, libName);
				var destinationDir = Path.Combine(buildOutputDir, relativeDir);
				Directory.CreateDirectory(destinationDir);
				File.Copy(sourceFile, Path.Combine(destinationDir, Path.GetFileName(sourceFile)), overwrite: true);
				Console.WriteLine($"Preserved {sourceFile} in {destinationDir}");
			}
		}

		Console.WriteLine($"Finished {BuildStep} for {lib}:{configuration}.");
		Console.WriteLine();
		Console.WriteLine();
	}
	catch {
		Console.WriteLine($"Error occurred during {BuildStep} for {lib}:{configuration}!");
		throw;
	}
	finally {
		Directory.SetCurrentDirectory(scriptDir);
	}
}

void CopyLib(string lib, string configuration) {
	try {
		Console.WriteLine();
		Console.WriteLine($"===============================================");
		Console.WriteLine($"COPY | {lib.ToUpperInvariant()} | {configuration}");
		Console.WriteLine($"===============================================");
		var interimInstallDir = GetInterimInstallDirPath(lib, configuration);
		if (commandLineConfigArg != null || configuration == ReleaseConfiguration) {
			var destinationHeadersDir = GetDestinationHeadersPath(lib);
			Console.WriteLine($"Writing to '{destinationHeadersDir.Replace('\\', '/')}'...");
			if (Directory.Exists(destinationHeadersDir)) Directory.Delete(destinationHeadersDir, true);
			Directory.CreateDirectory(destinationHeadersDir);
			foreach (var h in interimInstallHeaderFolderNames) {
				var interimHeaderDir = Path.Combine(interimInstallDir, h);
				if (!Directory.Exists(interimHeaderDir)) {
					continue;
				}

				CopyDirectory(interimInstallDir, destinationHeadersDir, h, installDirTranslations[lib]);
			}
			foreach (var additionalDir in additionalHeaderSourceDirs[lib]) {
				var additionalDirFullPath = Path.Combine(GetThirdPartyRepoRootPath(lib), additionalDir);
				if (!Directory.Exists(additionalDirFullPath)) {
					throw new InvalidOperationException($"Additional header source directory '{additionalDirFullPath}' for {lib} does not exist.");
				}

				CopyDirectory(Path.GetDirectoryName(additionalDirFullPath)!, destinationHeadersDir, Path.GetFileName(additionalDirFullPath), fileData => fileData.RelativeDestination);
			}
			foreach (var (additionalFile, relativeDestination) in additionalHeaderSourceFiles[lib]) {
				var additionalFileFullPath = Path.Combine(GetThirdPartyRepoRootPath(lib), additionalFile);
				if (!File.Exists(additionalFileFullPath)) {
					throw new InvalidOperationException($"Additional header source file '{additionalFileFullPath}' for {lib} does not exist.");
				}

				var destinationFilePath = Path.Combine(destinationHeadersDir, relativeDestination);
				var destinationFileDir = Path.GetDirectoryName(destinationFilePath);
				if (destinationFileDir != null) Directory.CreateDirectory(destinationFileDir);
				Console.WriteLine($"\t{additionalFile}   ->   {relativeDestination}");
				File.Copy(additionalFileFullPath, destinationFilePath, overwrite: true);
			}
		}

		var destinationBinariesDir = GetDestinationBinariesPath(lib, configuration);
		Console.WriteLine($"Writing to '{destinationBinariesDir.Replace('\\', '/')}'...");
		if (Directory.Exists(destinationBinariesDir)) Directory.Delete(destinationBinariesDir, true);
		Directory.CreateDirectory(destinationBinariesDir);
		foreach (var b in interimInstallBinaryFolderNames) {
			var interimBinaryDir = Path.Combine(interimInstallDir, b);
			if (!Directory.Exists(interimBinaryDir)) {
				continue;
			}

			CopyDirectory(interimInstallDir, destinationBinariesDir, b, installDirTranslations[lib]);
		}
		foreach (var (relativeDir, libName) in additionalBinarySources[lib]) {
			var sourceFile = FindAdditionalBinary(lib, configuration, relativeDir, libName);
			Console.WriteLine($"\t{relativeDir}/{Path.GetFileName(sourceFile)}   ->   {Path.GetFileName(sourceFile)}");
			File.Copy(sourceFile, Path.Combine(destinationBinariesDir, Path.GetFileName(sourceFile)), overwrite: true);
		}

		Console.WriteLine($"Finished {CopyStep} for {lib}:{configuration}.");
		Console.WriteLine();
		Console.WriteLine();
	}
	catch {
		Console.WriteLine($"Error occurred during {CopyStep} for {lib}:{configuration}!");
		throw;
	}
}

string FindAdditionalBinary(string lib, string configuration, string relativeDir, string libName) {
	var candidateBuildTreeRoots = new[] {
		GetBuildOutputPath(lib, configuration),
		Path.Combine(GetThirdPartyRepoRootPath(lib), "out", $"cmake-{configuration.ToLowerInvariant()}")
	};
	var candidateFileNames = new[] { $"lib{libName}.a", $"{libName}.lib" };

	foreach (var root in candidateBuildTreeRoots) {
		var dir = Path.Combine(root, relativeDir);
		if (!Directory.Exists(dir)) continue;

		foreach (var searchDir in new[] { dir, Path.Combine(dir, configuration) }) {
			foreach (var fileName in candidateFileNames) {
				var candidate = Path.Combine(searchDir, fileName);
				if (File.Exists(candidate)) return candidate;
			}
		}
	}

	throw new InvalidOperationException($"Could not find built library '{libName}' under '{relativeDir}' for {lib}:{configuration} (searched {String.Join(", ", candidateBuildTreeRoots)}).");
}

void CopyDirectory(string interimInstallRootDir, string destinationRootDir, string curSubDir, Func<TargetFileData, string?> relativeFilePathMutator) {
	var sourceDirInfo = new DirectoryInfo(Path.Combine(interimInstallRootDir, curSubDir));

	foreach (var file in sourceDirInfo.GetFiles()) {
		var relativeDestSplit = curSubDir.TrimStart(Path.DirectorySeparatorChar, '/', '\\')
			.Split([Path.DirectorySeparatorChar, '/', '\\'], StringSplitOptions.RemoveEmptyEntries);
		var relativeDest = Path.Combine(
			String.Join(Path.DirectorySeparatorChar, relativeDestSplit[1..]),
			file.Name
		);

		var fileData = new TargetFileData(
			FullSource: file.FullName.Replace('\\', '/').Replace(Path.DirectorySeparatorChar, '/'),
			RelativeSource: Path.GetRelativePath(interimInstallRootDir, file.FullName).Replace('\\', '/').Replace(Path.DirectorySeparatorChar, '/'),
			FullDestination: Path.Combine(destinationRootDir, relativeDest).Replace('\\', '/').Replace(Path.DirectorySeparatorChar, '/'),
			RelativeDestination: relativeDest.Replace('\\', '/').Replace(Path.DirectorySeparatorChar, '/')
		);

		var mutatedRelativeDest = relativeFilePathMutator(fileData);
		if (mutatedRelativeDest == null) {
			Console.WriteLine($"\t{fileData.RelativeSource}   ->   [skip]");
		}
		else {
			Console.WriteLine($"\t{fileData.RelativeSource}   ->   {mutatedRelativeDest}");
			var finalizedDest = Path.Combine(destinationRootDir, mutatedRelativeDest.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));
			var destDir = Path.GetDirectoryName(finalizedDest);
			if (destDir != null && !Directory.Exists(destDir)) Directory.CreateDirectory(destDir);
			file.CopyTo(finalizedDest);
		}
	}

	foreach (var subDir in sourceDirInfo.GetDirectories()) {
		CopyDirectory(interimInstallRootDir, destinationRootDir, Path.GetRelativePath(interimInstallRootDir, subDir.FullName), relativeFilePathMutator);
	}
}

void BuildWeb(string configuration) {
	Console.WriteLine();
	Console.WriteLine($"===============================================");
	Console.WriteLine($"BUILD | WEB | {configuration}");
	Console.WriteLine($"===============================================");

	var webRoot = Path.Combine(interimBuildOutputDir, WebOutputDirName);
	var emsdkToolsDir = PrepareEmscriptenEnvironment(webRoot);
	var filamentRepoDir = GetThirdPartyRepoRootPath(LibFilament);
	var importExecutablesFile = Path.Combine(filamentRepoDir, $"ImportExecutables-{configuration}.cmake");
	if (!File.Exists(importExecutablesFile)) {
		throw new InvalidOperationException(
			$"'{importExecutablesFile}' does not exist. The web build needs WebGPU-capable Filament host tools; " +
			$"build desktop Filament with WebGPU first: dotnet run build_and_copy_all_third_party.cs -- {LibFilament} {configuration.ToLowerInvariant()} {WebGpuArg}"
		);
	}

	var libOutputDir = Path.Combine(webRoot, configuration, "lib");
	var headersOutputDir = Path.Combine(webRoot, configuration, "headers");
	if (Directory.Exists(libOutputDir)) {
		foreach (var staleLib in Directory.GetFiles(libOutputDir, "*.a")) {
			if (!Path.GetFileName(staleLib).Equals("TinyFFR.Native.a", StringComparison.Ordinal)) File.Delete(staleLib);
		}
	}
	Directory.CreateDirectory(libOutputDir);
	Directory.CreateDirectory(headersOutputDir);

	var dawnBuildDir = Path.Combine(webRoot, "dawn");
	var portPackageDir = Path.Combine(dawnBuildDir, "emdawnwebgpu_pkg");
	if (!File.Exists(Path.Combine(dawnBuildDir, "build.ninja"))) {
		RunWebCommand(dawnBuildDir, "emcmake",
			$"cmake \"{Path.Combine(filamentRepoDir, "third_party", "dawn")}\" -G Ninja -DCMAKE_BUILD_TYPE=Release " +
			$"-DDAWN_ABSEIL_DIR=\"{Path.Combine(filamentRepoDir, "third_party", "abseil")}\" -DDAWN_BUILD_TESTS=OFF -DDAWN_BUILD_SAMPLES=OFF " +
			$"-DDAWN_BUILD_PROTOBUF=OFF -DDAWN_SUPPORTS_CXX_MODULES=OFF -DTINT_BUILD_TESTS=OFF -DTINT_BUILD_BENCHMARKS=OFF"
		);
	}
	RunWebCommand(dawnBuildDir, "cmake", "--build . --target emdawnwebgpu_pkg");

	var portSourceDir = Path.Combine(portPackageDir, "webgpu", "src");
	var portJsOutputDir = Path.Combine(webRoot, "emdawnwebgpu");
	Directory.CreateDirectory(portJsOutputDir);
	foreach (var jsFile in Directory.GetFiles(portSourceDir, "*.js")) {
		File.Copy(jsFile, Path.Combine(portJsOutputDir, Path.GetFileName(jsFile)), overwrite: true);
	}
	var portObjectDir = Path.Combine(webRoot, configuration, "emdawnwebgpu_obj");
	RunWebCommand(portObjectDir, "em++",
		$"-c \"{Path.Combine(portSourceDir, "webgpu.cpp")}\" -o webgpu.o -std=c++20 -O2 -DNDEBUG -fno-exceptions -msimd128 " +
		$"-isystem \"{Path.Combine(portPackageDir, "webgpu", "include")}\""
	);
	RunWebCommand(portObjectDir, "emar", $"rcs \"{Path.Combine(libOutputDir, "libemdawnwebgpu.a")}\" webgpu.o");

	var filamentBuildDir = Path.Combine(webRoot, LibFilament, configuration);
	var portFile = Path.Combine(portPackageDir, "emdawnwebgpu.port.py");
	if (!File.Exists(Path.Combine(filamentBuildDir, "build.ninja"))) {
		var toolchainFile = Path.Combine(emsdkToolsDir, "emscripten", "cmake", "Modules", "Platform", "Emscripten.cmake");
		RunWebCommand(filamentBuildDir, "cmake",
			$"-G Ninja -DCMAKE_TOOLCHAIN_FILE=\"{toolchainFile}\" -DCMAKE_BUILD_TYPE={configuration} " +
			$"-DWASM=1 -DFILAMENT_SUPPORTS_WEBGPU=ON -DFILAMENT_SUPPORTS_OPENGL=OFF -DFILAMENT_SKIP_SAMPLES=ON -DTFFR_WASM_DESKTOP_SHADER_MODEL=ON " +
			$"\"-DCMAKE_CXX_FLAGS=--use-port={portFile} {WebCompileFlags}\" \"-DCMAKE_C_FLAGS=--use-port={portFile} {WebCompileFlags}\" " +
			$"\"{filamentRepoDir}\""
		);
	}
	RunWebCommand(filamentBuildDir, "ninja", String.Join(' ', webFilamentTargets));
	foreach (var target in webFilamentTargets) {
		var builtLib = Directory.GetFiles(filamentBuildDir, $"lib{target}.a", SearchOption.AllDirectories).FirstOrDefault()
			?? throw new InvalidOperationException($"Could not find built web library 'lib{target}.a' under '{filamentBuildDir}'.");
		File.Copy(builtLib, Path.Combine(libOutputDir, Path.GetFileName(builtLib)), overwrite: true);
	}

	BuildWebCMakeLib(webRoot, configuration, LibSdl, libOutputDir, Path.Combine(headersOutputDir, "sdl"), "SDL2",
		"-DSDL_SHARED=OFF -DSDL_STATIC=ON -DSDL_TEST=OFF -DSDL_THREADS=OFF"
	);
	BuildWebCMakeLib(webRoot, configuration, LibAssimp, libOutputDir, Path.Combine(headersOutputDir, "assimp"), "assimp",
		"-DBUILD_SHARED_LIBS=OFF -DASSIMP_BUILD_TESTS=OFF -DASSIMP_BUILD_ASSIMP_TOOLS=OFF -DASSIMP_BUILD_SAMPLES=OFF -DASSIMP_BUILD_ZLIB=ON " +
		"-DASSIMP_INSTALL=ON -DASSIMP_WARNINGS_AS_ERRORS=OFF -DASSIMP_INSTALL_PDB=OFF"
	);

	Console.WriteLine($"Web libraries written to '{libOutputDir}'.");
	Console.WriteLine($"Web headers written to '{headersOutputDir}'.");
	Console.WriteLine($"WebGPU JS libraries written to '{portJsOutputDir}'.");
	Console.WriteLine($"Finished web build for {configuration}.");
}

void BuildWebCMakeLib(string webRoot, string configuration, string lib, string libOutputDir, string headersDestinationDir, string installedHeaderSubDir, string cmakeArgs) {
	var buildDir = Path.Combine(webRoot, lib, configuration);
	var installDir = Path.Combine(buildDir, InterimInstallDirName);
	if (!File.Exists(Path.Combine(buildDir, "build.ninja"))) {
		RunWebCommand(buildDir, "emcmake",
			$"cmake \"{GetThirdPartyRepoRootPath(lib)}\" -G Ninja -DCMAKE_BUILD_TYPE={configuration} -DCMAKE_INSTALL_PREFIX=\"{installDir}\" " +
			$"{cmakeArgs} \"-DCMAKE_C_FLAGS={WebCompileFlags}\" \"-DCMAKE_CXX_FLAGS={WebCompileFlags}\""
		);
	}
	RunWebCommand(buildDir, "cmake", "--build . --target install");

	foreach (var builtLib in Directory.GetFiles(Path.Combine(installDir, "lib"), "*.a")) {
		if (Path.GetFileName(builtLib).Contains("main", StringComparison.OrdinalIgnoreCase)) continue;
		File.Copy(builtLib, Path.Combine(libOutputDir, Path.GetFileName(builtLib)), overwrite: true);
	}
	if (Directory.Exists(headersDestinationDir)) Directory.Delete(headersDestinationDir, true);
	CopyDirectoryContents(Path.Combine(installDir, "include", installedHeaderSubDir), headersDestinationDir);
}

string PrepareEmscriptenEnvironment(string webRoot) {
	var emsdkToolsDir = Environment.GetEnvironmentVariable("EMSDK_PATH");
	var packsDir = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "packs"));
	string FindPackToolsDir(string packKind) {
		var packDir = Directory.GetDirectories(packsDir, $"Microsoft.NET.Runtime.Emscripten.*.{packKind}.linux-x64")
			.OrderByDescending(d => d, StringComparer.Ordinal)
			.FirstOrDefault()
			?? throw new InvalidOperationException($"Could not find the Emscripten {packKind} pack under '{packsDir}'. Install it with: dotnet workload install wasm-tools");
		var versionDir = Directory.GetDirectories(packDir).OrderByDescending(d => d, StringComparer.Ordinal).First();
		return Path.Combine(versionDir, "tools");
	}

	if (String.IsNullOrWhiteSpace(emsdkToolsDir)) emsdkToolsDir = FindPackToolsDir("Sdk");
	var nodeExecutable = Path.Combine(FindPackToolsDir("Node"), "bin", "node");
	var frozenCacheDir = Path.Combine(FindPackToolsDir("Cache"), "emscripten", "cache");
	var writableCacheDir = Path.Combine(webRoot, "emscripten_cache");
	if (!File.Exists(Path.Combine(writableCacheDir, "sysroot_install.stamp"))) {
		Console.WriteLine($"Seeding writable Emscripten cache '{writableCacheDir}' from '{frozenCacheDir}'...");
		CopyDirectoryContents(frozenCacheDir, writableCacheDir);
	}

	Environment.SetEnvironmentVariable("CC", null);
	Environment.SetEnvironmentVariable("CXX", null);
	Environment.SetEnvironmentVariable("CXXFLAGS", null);
	Environment.SetEnvironmentVariable("EMSDK_PATH", emsdkToolsDir);
	Environment.SetEnvironmentVariable("DOTNET_EMSCRIPTEN_LLVM_ROOT", Path.Combine(emsdkToolsDir, "bin"));
	Environment.SetEnvironmentVariable("DOTNET_EMSCRIPTEN_BINARYEN_ROOT", emsdkToolsDir);
	Environment.SetEnvironmentVariable("DOTNET_EMSCRIPTEN_NODE_JS", nodeExecutable);
	Environment.SetEnvironmentVariable("EM_CACHE", writableCacheDir);
	Environment.SetEnvironmentVariable("EM_FROZEN_CACHE", "0");
	Environment.SetEnvironmentVariable("EMCC_CFLAGS", "-Wno-unused-template");
	Environment.SetEnvironmentVariable("PATH", $"{Path.Combine(emsdkToolsDir, "emscripten")}:{Path.Combine(emsdkToolsDir, "bin")}:{Environment.GetEnvironmentVariable("PATH")}");
	Console.WriteLine($"Using Emscripten from '{emsdkToolsDir}'.");
	return emsdkToolsDir;
}

void RunWebCommand(string workingDir, string command, string args) {
	Directory.CreateDirectory(workingDir);
	Console.WriteLine();
	Console.WriteLine($"[{workingDir}] > {command} {args}");
	var startInfo = new ProcessStartInfo(command, args) { WorkingDirectory = workingDir };
	var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Could not start '{command}'.");
	process.WaitForExit();
	if (process.ExitCode != 0) throw new InvalidOperationException($"'{command}' exited with code 0x{process.ExitCode:X}.");
}

void CopyDirectoryContents(string sourceDir, string destinationDir) {
	Directory.CreateDirectory(destinationDir);
	foreach (var file in Directory.GetFiles(sourceDir)) {
		File.Copy(file, Path.Combine(destinationDir, Path.GetFileName(file)), overwrite: true);
	}
	foreach (var subDir in Directory.GetDirectories(sourceDir)) {
		CopyDirectoryContents(subDir, Path.Combine(destinationDir, Path.GetFileName(subDir)));
	}
}

sealed record TargetFileData(string FullSource, string RelativeSource, string FullDestination, string RelativeDestination);
