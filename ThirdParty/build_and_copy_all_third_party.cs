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

const string DesktopTarget = "desktop";
const string WebTarget = "web";
var targets = new[] { DesktopTarget, WebTarget };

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
//		Add toolset on Windows
var windowsToolsetArg = OperatingSystem.IsWindows() ? "-T v143 " : "";

//		Set up web args
const string WebHostToolsDirName = "host_tools";
const string WebCompileFlags = "-fwasm-exceptions -sWASM_LEGACY_EXCEPTIONS=0 -msimd128 -Wno-unused-template";
string[] webHostToolTargets = ["matc", "resgen", "cmgen"];
string[] webFilamentTargets = ["filament", "backend", "utils", "filabridge", "filaflat", "geometry", "ibl", "image", "ktxreader", "zstd"];
string[] webFilamentHeaderDirs = [
	"filament/include", "filament/backend/include", "libs/filabridge/include", "libs/filaflat/include", "libs/geometry/include", "libs/ibl/include",
	"libs/image/include", "libs/ktxreader/include", "libs/math/include", "libs/utils/include", "third_party/robin-map/include"
];
var webCmakeArgs = new Dictionary<string, string> {
	[LibSdl] = "-DSDL_SHARED=OFF -DSDL_STATIC=ON -DSDL_TEST=OFF -DSDL_THREADS=OFF",
	[LibAssimp] = "-DBUILD_SHARED_LIBS=OFF -DASSIMP_BUILD_TESTS=OFF -DASSIMP_BUILD_ASSIMP_TOOLS=OFF -DASSIMP_BUILD_SAMPLES=OFF -DASSIMP_BUILD_ZLIB=ON " +
		"-DASSIMP_INSTALL=ON -DASSIMP_WARNINGS_AS_ERRORS=OFF -DASSIMP_INSTALL_PDB=OFF"
};

//		> Assimp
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

//		> SDL
commandLists[LibSdl].AddRange(
	$"cmake {windowsToolsetArg}-DCMAKE_INSTALL_PREFIX={InterimInstallDirName} -DCMAKE_BUILD_TYPE={ConfigurationToken} \"{RepoRootDirToken}/CMakeLists.txt\"",
	$"cmake --build . --config {ConfigurationToken}",
	$"cmake --build . --target install --config {ConfigurationToken}"
);

//		> Filament
if (OperatingSystem.IsMacOS()) {
	commandLists[LibFilament].AddRange(
		$"/bin/bash \"{RepoRootDirToken}/build.sh\" -c -i {ConfigurationToken}",
		$"/bin/bash -c \"rm -rf \\\"{InterimInstallDirName}\"\\\"",
		$"/bin/bash -c \"mkdir -p \\\"{InterimInstallDirName}\"\\\"",
		$"/bin/bash -c \"cp -R \\\"{RepoRootDirToken}/out/{ConfigurationToLowerToken}/filament/.\\\" \\\"{InterimInstallDirName}\\\"\""
	);
}
else {
	if (OperatingSystem.IsWindows()) {
		commandLists[LibFilament].AddRange(
			$"cmake {windowsToolsetArg}-DCMAKE_INSTALL_PREFIX={InterimInstallDirName} " +
				$"-DFILAMENT_SUPPORTS_OPENGL=OFF -DFILAMENT_INSTALL_BACKEND_TEST=OFF -DFILAMENT_SKIP_SAMPLES=ON -DFILAMENT_SUPPORTS_METAL=OFF -DFILAMENT_SUPPORTS_VULKAN=ON -DFILAMENT_ENABLE_RTTI=ON " +
				$"\"{RepoRootDirToken}/CMakeLists.txt\"",
			$"cmake --build . --config {ConfigurationToken}"
		);
	}
	else if (OperatingSystem.IsLinux()) {
		commandLists[LibFilament].AddRange(
			$"cmake -G Ninja -DCMAKE_INSTALL_PREFIX={InterimInstallDirName} -DCMAKE_BUILD_TYPE={ConfigurationToken} " +
				$"-DFILAMENT_SUPPORTS_OPENGL=OFF -DFILAMENT_INSTALL_BACKEND_TEST=OFF -DFILAMENT_SKIP_SAMPLES=ON -DFILAMENT_SUPPORTS_METAL=OFF -DFILAMENT_SUPPORTS_VULKAN=ON -DFILAMENT_SUPPORTS_WAYLAND=ON -DFILAMENT_ENABLE_RTTI=ON " +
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
var commandLineLibArgs = libs.Where(l => Environment.GetCommandLineArgs().Any(a => a.Equals(l, StringComparison.OrdinalIgnoreCase))).ToArray();
var selectedLibs = commandLineLibArgs.Length == 0 ? libs : commandLineLibArgs;
var commandLineTargetArgs = targets.Where(t => Environment.GetCommandLineArgs().Any(a => a.Equals(t, StringComparison.OrdinalIgnoreCase))).ToArray();
var selectedTargets = commandLineTargetArgs.Length == 0 ? targets : commandLineTargetArgs;
var commandLineConfigArg = configurations.FirstOrDefault(c => Environment.GetCommandLineArgs().Any(a => a.Equals(c, StringComparison.OrdinalIgnoreCase)));
var commandLineStepArg = stepNames.FirstOrDefault(s => Environment.GetCommandLineArgs().Any(a => a.Equals(s, StringComparison.OrdinalIgnoreCase)));

Console.WriteLine($"Script Dir: {scriptDir}");
Console.WriteLine($"Interim Build Output Dir: {interimBuildOutputDir}");
Console.WriteLine($"Third Party Native Dir: {thirdPartyNativeDir}");
Console.WriteLine($"Executing for target platform(s): {String.Join(", ", selectedTargets)}.");
if (commandLineLibArgs.Length == 0) {
	Console.WriteLine("Executing for all third-party dependencies.");
}
else {
	Console.WriteLine($"Executing for '{String.Join("', '", commandLineLibArgs)}' only.");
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

// 3 -- Execute according to commandline
if (commandLineStepArg == null || commandLineStepArg == BuildStep) {
	var webEnvironment = new Dictionary<string, string?>();
	if (selectedTargets.Contains(WebTarget)) {
		webEnvironment = CreateWebEnvironment();
		if (selectedLibs.Contains(LibFilament)) BuildWebHostTools();
	}

	foreach (var configuration in configurations) {
		if (commandLineConfigArg != null && configuration != commandLineConfigArg) continue;

		foreach (var lib in selectedLibs) {
			if (selectedTargets.Contains(DesktopTarget)) BuildLib(lib, configuration);
			if (selectedTargets.Contains(WebTarget)) BuildWebLib(lib, configuration, webEnvironment);
		}
	}
}
if (commandLineStepArg == null || commandLineStepArg == CopyStep) {
	foreach (var configuration in configurations) {
		if (commandLineConfigArg != null && configuration != commandLineConfigArg) continue;

		if (selectedTargets.Contains(WebTarget) && commandLineLibArgs.Length == 0) DeleteStaleWebLibs(configuration);
		foreach (var lib in selectedLibs) {
			if (selectedTargets.Contains(DesktopTarget)) CopyLib(lib, configuration);
			if (selectedTargets.Contains(WebTarget)) CopyWebLib(lib, configuration);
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

string GetWebRootPath() {
	return Path.Combine(interimBuildOutputDir, WebTarget);
}
string GetWebDawnBuildPath() {
	return Path.Combine(GetWebRootPath(), "dawn");
}
string GetWebDawnPackagePath() {
	return Path.Combine(GetWebDawnBuildPath(), "emdawnwebgpu_pkg");
}
string GetWebDawnObjectPath(string configuration) {
	return Path.Combine(GetWebRootPath(), configuration, "emdawnwebgpu_obj");
}
string GetWebLibBuildPath(string lib, string configuration) {
	return Path.Combine(GetWebRootPath(), lib, configuration);
}
string GetWebHostToolsPath() {
	return Path.Combine(GetWebRootPath(), WebHostToolsDirName);
}

void BuildWebHostTools() {
	Console.WriteLine();
	Console.WriteLine($"===============================================");
	Console.WriteLine($"BUILD | WEB HOST TOOLS | {ReleaseConfiguration}");
	Console.WriteLine($"===============================================");

	var environment = new Dictionary<string, string?>();
	if (OperatingSystem.IsLinux()) environment["CXXFLAGS"] = "-stdlib=libc++";
	if (OperatingSystem.IsWindows()) environment["CXXFLAGS"] = "/D__EXCEPTIONS";

	if (!File.Exists(Path.Combine(GetWebHostToolsPath(), $"ImportExecutables-{ReleaseConfiguration}.cmake"))) {
		var platformArgs = OperatingSystem.IsWindows()
			? $"{windowsToolsetArg}-DCMAKE_CONFIGURATION_TYPES={ReleaseConfiguration} "
			: "-G Ninja ";
		if (OperatingSystem.IsLinux()) platformArgs += "-DFILAMENT_SUPPORTS_WAYLAND=ON -DDAWN_USE_X11=OFF ";
		RunWebCommand(GetWebHostToolsPath(), "cmake",
			$"{platformArgs}-DCMAKE_BUILD_TYPE={ReleaseConfiguration} -DFILAMENT_SUPPORTS_WEBGPU=ON -DFILAMENT_SKIP_SAMPLES=ON -DFILAMENT_INSTALL_BACKEND_TEST=OFF " +
			$"{GetWebHostToolsImportArg()} {GetWebPythonCmakeArg()}\"{GetThirdPartyRepoRootPath(LibFilament)}\"",
			environment
		);
	}
	RunWebCommand(GetWebHostToolsPath(), "cmake", $"--build . --config {ReleaseConfiguration} --target {String.Join(' ', webHostToolTargets)}", environment);
}

string GetWebHostToolsImportArg() {
	return $"-DIMPORT_EXECUTABLES_DIR=\"{Path.GetRelativePath(GetThirdPartyRepoRootPath(LibFilament), GetWebHostToolsPath()).Replace('\\', '/')}\"";
}

void BuildWebLib(string lib, string configuration, Dictionary<string, string?> environment) {
	Console.WriteLine();
	Console.WriteLine($"===============================================");
	Console.WriteLine($"BUILD | WEB {lib.ToUpperInvariant()} | {configuration}");
	Console.WriteLine($"===============================================");

	var emscriptenDir = Path.Combine(environment["EMSDK_PATH"]!, "emscripten");
	var toolchainArg = $"\"-DCMAKE_TOOLCHAIN_FILE={Path.Combine(emscriptenDir, "cmake", "Modules", "Platform", "Emscripten.cmake").Replace('\\', '/')}\"";

	if (lib == LibFilament) {
		BuildWebFilament(configuration, environment, emscriptenDir, toolchainArg);
	}
	else {
		var buildDir = GetWebLibBuildPath(lib, configuration);
		if (!File.Exists(Path.Combine(buildDir, "build.ninja"))) {
			RunWebCommand(buildDir, "cmake",
				$"\"{GetThirdPartyRepoRootPath(lib)}\" -G Ninja {toolchainArg} -DCMAKE_BUILD_TYPE={configuration} -DCMAKE_INSTALL_PREFIX=\"{Path.Combine(buildDir, InterimInstallDirName)}\" " +
				$"{webCmakeArgs[lib]} \"-DCMAKE_C_FLAGS={WebCompileFlags}\" \"-DCMAKE_CXX_FLAGS={WebCompileFlags}\"",
				environment
			);
		}
		RunWebCommand(buildDir, "cmake", "--build . --target install", environment);
	}

	Console.WriteLine($"Finished {BuildStep} for {WebTarget}:{lib}:{configuration}.");
}

void BuildWebFilament(string configuration, Dictionary<string, string?> environment, string emscriptenDir, string toolchainArg) {
	var filamentRepoDir = GetThirdPartyRepoRootPath(LibFilament);
	var emscriptenToolSuffix = OperatingSystem.IsWindows() ? ".bat" : "";

	if (!File.Exists(Path.Combine(GetWebDawnBuildPath(), "build.ninja"))) {
		RunWebCommand(GetWebDawnBuildPath(), "cmake",
			$"\"{Path.Combine(filamentRepoDir, "third_party", "dawn")}\" -G Ninja {toolchainArg} {GetWebPythonCmakeArg()}-DCMAKE_BUILD_TYPE=Release " +
			$"-DDAWN_ABSEIL_DIR=\"{Path.Combine(filamentRepoDir, "third_party", "abseil")}\" -DDAWN_BUILD_TESTS=OFF -DDAWN_BUILD_SAMPLES=OFF " +
			$"-DDAWN_BUILD_PROTOBUF=OFF -DDAWN_SUPPORTS_CXX_MODULES=OFF -DTINT_BUILD_TESTS=OFF -DTINT_BUILD_BENCHMARKS=OFF",
			environment
		);
	}
	RunWebCommand(GetWebDawnBuildPath(), "cmake", "--build . --target emdawnwebgpu_pkg", environment);

	RunWebCommand(GetWebDawnObjectPath(configuration), Path.Combine(emscriptenDir, $"em++{emscriptenToolSuffix}"),
		$"-c \"{Path.Combine(GetWebDawnPackagePath(), "webgpu", "src", "webgpu.cpp")}\" -o webgpu.o -std=c++20 -O2 -DNDEBUG -fno-exceptions -msimd128 " +
		$"-isystem \"{Path.Combine(GetWebDawnPackagePath(), "webgpu", "include")}\"",
		environment
	);
	RunWebCommand(GetWebDawnObjectPath(configuration), Path.Combine(emscriptenDir, $"emar{emscriptenToolSuffix}"), "rcs libemdawnwebgpu.a webgpu.o", environment);

	var portFile = Path.Combine(GetWebDawnPackagePath(), "emdawnwebgpu.port.py").Replace('\\', '/');
	RunWebCommand(GetWebLibBuildPath(LibFilament, configuration), "cmake",
		$"-G Ninja {toolchainArg} -DCMAKE_BUILD_TYPE={configuration} " +
		$"-DWASM=1 -DFILAMENT_SUPPORTS_WEBGPU=ON -DFILAMENT_SUPPORTS_OPENGL=OFF -DFILAMENT_SKIP_SAMPLES=ON -DTFFR_WASM_DESKTOP_SHADER_MODEL=ON -DFILAMENT_DISABLE_MATOPT=OFF {GetWebHostToolsImportArg()} " +
		$"\"-DCMAKE_CXX_FLAGS=--use-port={portFile} {WebCompileFlags}\" \"-DCMAKE_C_FLAGS=--use-port={portFile} {WebCompileFlags}\" " +
		$"\"{filamentRepoDir}\"",
		environment
	);
	RunWebCommand(GetWebLibBuildPath(LibFilament, configuration), "cmake", $"--build . --target {String.Join(' ', webFilamentTargets)}", environment);
}

string GetWebLibOutputPath(string configuration) {
	return Path.Combine(GetWebRootPath(), configuration, "lib");
}

void DeleteStaleWebLibs(string configuration) {
	if (!Directory.Exists(GetWebLibOutputPath(configuration))) return;
	foreach (var staleLib in Directory.GetFiles(GetWebLibOutputPath(configuration), "*.a")) {
		if (!Path.GetFileName(staleLib).Equals("TinyFFR.Native.a", StringComparison.Ordinal)) File.Delete(staleLib);
	}
}

void CopyWebLib(string lib, string configuration) {
	Console.WriteLine();
	Console.WriteLine($"===============================================");
	Console.WriteLine($"COPY | WEB {lib.ToUpperInvariant()} | {configuration}");
	Console.WriteLine($"===============================================");

	var buildDir = GetWebLibBuildPath(lib, configuration);
	var headersOutputDir = Path.Combine(GetWebRootPath(), configuration, "headers", lib);
	if (Directory.Exists(headersOutputDir)) Directory.Delete(headersOutputDir, true);
	Directory.CreateDirectory(GetWebLibOutputPath(configuration));

	string[] builtLibs;
	if (lib == LibFilament) {
		builtLibs = webFilamentTargets
			.Select(t => Directory.GetFiles(buildDir, $"lib{t}.a", SearchOption.AllDirectories).FirstOrDefault()
				?? throw new InvalidOperationException($"Could not find built web library 'lib{t}.a' under '{buildDir}'."))
			.Append(Path.Combine(GetWebDawnObjectPath(configuration), "libemdawnwebgpu.a"))
			.ToArray();

		var portJsOutputDir = Path.Combine(GetWebRootPath(), "emdawnwebgpu");
		Directory.CreateDirectory(portJsOutputDir);
		foreach (var jsFile in Directory.GetFiles(Path.Combine(GetWebDawnPackagePath(), "webgpu", "src"), "*.js")) {
			File.Copy(jsFile, Path.Combine(portJsOutputDir, Path.GetFileName(jsFile)), overwrite: true);
		}

		foreach (var headerDir in webFilamentHeaderDirs) CopyDirectoryContents(Path.Combine(GetThirdPartyRepoRootPath(lib), headerDir), headersOutputDir);
		foreach (var (source, destination) in additionalHeaderSourceFiles[lib]) {
			var destinationFile = Path.Combine(headersOutputDir, destination);
			Directory.CreateDirectory(Path.GetDirectoryName(destinationFile)!);
			File.Copy(Path.Combine(GetThirdPartyRepoRootPath(lib), source), destinationFile, overwrite: true);
		}
	}
	else {
		var installDir = Path.Combine(buildDir, InterimInstallDirName);
		builtLibs = Directory.GetFiles(Path.Combine(installDir, "lib"), "*.a")
			.Where(l => !Path.GetFileName(l).Contains("main", StringComparison.OrdinalIgnoreCase))
			.ToArray();
		CopyDirectoryContents(Path.Combine(installDir, "include", lib == LibSdl ? "SDL2" : lib), headersOutputDir);
	}

	foreach (var builtLib in builtLibs) {
		Console.WriteLine($"\t{Path.GetRelativePath(GetWebRootPath(), builtLib).Replace('\\', '/')}   ->   {configuration}/lib/{Path.GetFileName(builtLib)}");
		File.Copy(builtLib, Path.Combine(GetWebLibOutputPath(configuration), Path.GetFileName(builtLib)), overwrite: true);
	}
	Console.WriteLine($"Finished {CopyStep} for {WebTarget}:{lib}:{configuration}.");
}

string? FindEmscriptenPackToolsDir(string packKind) {
	var platformName = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
	var architectureName = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
	var packsDir = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "packs"));
	if (!Directory.Exists(packsDir)) return null;
	return Directory.GetDirectories(packsDir, $"Microsoft.NET.Runtime.Emscripten.*.{packKind}.{platformName}-{architectureName}")
		.OrderByDescending(d => d, StringComparer.Ordinal)
		.SelectMany(d => Directory.GetDirectories(d).OrderByDescending(v => v, StringComparer.Ordinal))
		.Select(d => Path.Combine(d, "tools"))
		.FirstOrDefault();
}

string? FindWebPythonExecutable() {
	var pythonToolsDir = FindEmscriptenPackToolsDir("Python");
	if (pythonToolsDir == null) return null;
	return OperatingSystem.IsWindows() ? Path.Combine(pythonToolsDir, "python.exe") : Path.Combine(pythonToolsDir, "bin", "python3");
}

string GetWebPythonCmakeArg() {
	var pythonExecutable = FindWebPythonExecutable();
	return pythonExecutable == null ? "" : $"\"-DPython3_EXECUTABLE={pythonExecutable.Replace('\\', '/')}\" ";
}

string? FindVisualStudioNinjaDir() {
	var vsWherePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio", "Installer", "vswhere.exe");
	if (!File.Exists(vsWherePath)) return null;
	var vsWhere = Process.Start(new ProcessStartInfo(vsWherePath, "-latest -products * -find **\\ninja.exe") { RedirectStandardOutput = true });
	var ninjaPath = vsWhere?.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
	return Path.GetDirectoryName(ninjaPath);
}

Dictionary<string, string?> CreateWebEnvironment() {
	string FindPackToolsDir(string packKind) {
		return FindEmscriptenPackToolsDir(packKind) ?? throw new InvalidOperationException(
			$"Could not find the Emscripten {packKind} pack, which is needed to build for the web. Install it with 'dotnet workload install wasm-tools', " +
			$"or pass '{DesktopTarget}' to leave out the web build."
		);
	}

	var emsdkToolsDir = Environment.GetEnvironmentVariable("EMSDK_PATH");
	if (String.IsNullOrWhiteSpace(emsdkToolsDir)) emsdkToolsDir = FindPackToolsDir("Sdk");
	var nodeExecutable = Path.Combine(FindPackToolsDir("Node"), "bin", OperatingSystem.IsWindows() ? "node.exe" : "node");
	var frozenCacheDir = Path.Combine(FindPackToolsDir("Cache"), "emscripten", "cache");

	var pathEntries = new List<string> { Path.Combine(emsdkToolsDir, "emscripten"), Path.Combine(emsdkToolsDir, "bin") };
	pathEntries.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
	if (OperatingSystem.IsWindows() && !pathEntries.Any(p => File.Exists(Path.Combine(p, "ninja.exe")))) {
		pathEntries.Add(FindVisualStudioNinjaDir() ?? throw new InvalidOperationException("Could not find ninja.exe. Install the 'C++ CMake tools for Windows' component of Visual Studio or add Ninja to your PATH."));
	}

	var writableCacheDir = Path.Combine(GetWebRootPath(), "emscripten_cache");
	if (!File.Exists(Path.Combine(writableCacheDir, "sysroot_install.stamp"))) {
		Console.WriteLine($"Seeding writable Emscripten cache '{writableCacheDir}' from '{frozenCacheDir}'...");
		CopyDirectoryContents(frozenCacheDir, writableCacheDir);
	}

	var result = new Dictionary<string, string?> {
		["CC"] = null,
		["CXX"] = null,
		["CXXFLAGS"] = null,
		["EMSDK_PATH"] = emsdkToolsDir,
		["DOTNET_EMSCRIPTEN_LLVM_ROOT"] = Path.Combine(emsdkToolsDir, "bin"),
		["DOTNET_EMSCRIPTEN_BINARYEN_ROOT"] = emsdkToolsDir,
		["DOTNET_EMSCRIPTEN_NODE_JS"] = nodeExecutable,
		["EM_CACHE"] = writableCacheDir,
		["EM_FROZEN_CACHE"] = "0",
		["EMCC_CFLAGS"] = "-Wno-unused-template",
		["PATH"] = String.Join(Path.PathSeparator, pathEntries)
	};
	if (FindWebPythonExecutable() is { } pythonExecutable) result["EMSDK_PYTHON"] = pythonExecutable;
	Console.WriteLine($"Using Emscripten from '{emsdkToolsDir}'.");
	return result;
}

void RunWebCommand(string workingDir, string command, string args, Dictionary<string, string?> environment) {
	Directory.CreateDirectory(workingDir);
	Console.WriteLine();
	Console.WriteLine($"[{workingDir}] > {command} {args}");
	var startInfo = new ProcessStartInfo(command, args) { WorkingDirectory = workingDir };
	foreach (var (name, value) in environment) {
		if (value == null) startInfo.Environment.Remove(name);
		else startInfo.Environment[name] = value;
	}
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
