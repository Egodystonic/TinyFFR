using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

// ===================================================================================================================================
// Script constants
// ===================================================================================================================================

// Directory structures + command tokens
const string ScriptDirName = "build";
const string NativeProjDirName = "TinyFFR.Native";
const string BuildOutputDirName = "build_output";
const string BuildSpaceDirName = "tffr_native_build_script_intermediate";
const string ThirdPartyBinariesDirPath = "third_party/binaries/";
const string WebArg = "web";
const string WebLibraryFileName = "TinyFFR.Native.a";
const string DebugConfiguration = "Debug";
const string ReleaseConfiguration = "Release";
var configurations = new[] { DebugConfiguration, ReleaseConfiguration };

// Script actions
void ExecuteLinux(string nativeProjDir, string config, List<string> thirdPartyBinaryFiles, string ultimateOutputDir) {
	const string ExpectedBuiltLibraryFileName = "libTinyFFR.Native.so";
	Environment.SetEnvironmentVariable("CC", "/usr/bin/clang");
	Environment.SetEnvironmentVariable("CXX", "/usr/bin/clang++");
	Environment.SetEnvironmentVariable("CXXFLAGS", "-stdlib=libc++");

	var createFilesArgs = $"\"{Path.Combine(nativeProjDir, "CMakeLists.txt")}\" -DCMAKE_C_COMPILER=clang -DCMAKE_BUILD_TYPE={config} -DCMAKE_CXX_COMPILER=clang++";
	Console.WriteLine($"> cmake {createFilesArgs}");
	var cmakeCreateFiles = Process.Start("cmake", createFilesArgs);
	cmakeCreateFiles.WaitForExit();
	if (cmakeCreateFiles.ExitCode != 0) throw new InvalidOperationException($"CMAKE files creation process exit code was 0x{cmakeCreateFiles.ExitCode:X}!");

	var buildArgs = $"--build . --config {config}";
	Console.WriteLine($"> cmake {buildArgs}");
	var cmakeBuild = Process.Start("cmake", buildArgs);
	cmakeBuild.WaitForExit();
	if (cmakeBuild.ExitCode != 0) throw new InvalidOperationException($"CMAKE build process exit code was 0x{cmakeCreateFiles.ExitCode:X}!");

	if (!File.Exists(ExpectedBuiltLibraryFileName)) {
		throw new InvalidOperationException($"Expected build script to create output file '{ExpectedBuiltLibraryFileName}' in {Environment.CurrentDirectory}; but no such file exists.");
	}

	Console.WriteLine($"Copying {ExpectedBuiltLibraryFileName} to {ultimateOutputDir}");

	File.Copy(ExpectedBuiltLibraryFileName, Path.Combine(ultimateOutputDir, ExpectedBuiltLibraryFileName), overwrite: true);

	foreach (var file in thirdPartyBinaryFiles) {
		var fileName = Path.GetFileName(file);
		Console.WriteLine($"Copying {fileName} to {ultimateOutputDir}");
		File.Copy(file, Path.Combine(ultimateOutputDir, fileName), overwrite: true);
	}
}
void ExecuteMacOS(string nativeProjDir, string config, List<string> thirdPartyBinaryFiles, string ultimateOutputDir) {
	const string ExpectedBuiltLibraryFileName = "libTinyFFR.Native.dylib";

	var createFilesArgs = $"\"{Path.Combine(nativeProjDir, "CMakeLists.txt")}\" -DCMAKE_BUILD_TYPE={config}";
	Console.WriteLine($"> cmake {createFilesArgs}");
	var cmakeCreateFiles = Process.Start("cmake", createFilesArgs);
	cmakeCreateFiles.WaitForExit();
	if (cmakeCreateFiles.ExitCode != 0) throw new InvalidOperationException($"CMAKE files creation process exit code was 0x{cmakeCreateFiles.ExitCode:X}!");

	var buildArgs = $"--build . --config {config}";
	Console.WriteLine($"> cmake {buildArgs}");
	var cmakeBuild = Process.Start("cmake", buildArgs);
	cmakeBuild.WaitForExit();
	if (cmakeBuild.ExitCode != 0) throw new InvalidOperationException($"CMAKE build process exit code was 0x{cmakeCreateFiles.ExitCode:X}!");

	if (!File.Exists(ExpectedBuiltLibraryFileName)) {
		throw new InvalidOperationException($"Expected build script to create output file '{ExpectedBuiltLibraryFileName}' in {Environment.CurrentDirectory}; but no such file exists.");
	}

	Console.WriteLine($"Copying {ExpectedBuiltLibraryFileName} to {ultimateOutputDir}");

	File.Copy(ExpectedBuiltLibraryFileName, Path.Combine(ultimateOutputDir, ExpectedBuiltLibraryFileName), overwrite: true);

	foreach (var file in thirdPartyBinaryFiles) {
		var fileName = Path.GetFileName(file);
		Console.WriteLine($"Copying {fileName} to {ultimateOutputDir}");
		File.Copy(file, Path.Combine(ultimateOutputDir, fileName), overwrite: true);
	}
}
void ExecuteWindows(string nativeProjDir, string config, List<string> thirdPartyBinaryFiles, string ultimateOutputDir) {
	const string MsBuildPathName = @"msbuild";
	const string MsBuildEnterpriseLocation = @"%ProgramFiles%\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe";
	const string MsBuildCommunityLocation = @"%ProgramFiles%\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe";

	var expandedEnterpriseLocation = Environment.ExpandEnvironmentVariables(MsBuildEnterpriseLocation);
	var expandedCommunityLocation = Environment.ExpandEnvironmentVariables(MsBuildCommunityLocation);

	string msBuildLocation;
	var whereProc = Process.Start("where", MsBuildPathName);
	whereProc.WaitForExit();
	if (whereProc.ExitCode == 0) msBuildLocation = MsBuildPathName;
	else if (File.Exists(expandedEnterpriseLocation)) msBuildLocation = expandedEnterpriseLocation;
	else if (File.Exists(expandedCommunityLocation)) msBuildLocation = expandedCommunityLocation;
	else throw new InvalidOperationException($"Can not locate MSBuild.exe; looked in: \"{expandedCommunityLocation}\", \"{expandedEnterpriseLocation}\", \"{MsBuildPathName}\" on path");

	Console.WriteLine($"Using msbuild at '{msBuildLocation}'");
	var buildArgs = $"\"{nativeProjDir}/TinyFFR.Native.vcxproj\" /property:Configuration={config} /property:Platform=x64";
	Console.WriteLine($"> MSBuild.exe {buildArgs}");
	var msBuild = Process.Start(msBuildLocation, buildArgs);
	msBuild.WaitForExit();
	if (msBuild.ExitCode != 0) throw new InvalidOperationException($"MSBUILD process exit code was 0x{msBuild.ExitCode:X}!");

	var buildArtifactsDir = Path.Combine(nativeProjDir, "build_output", config);
	if (!Directory.Exists(buildArtifactsDir)) throw new InvalidOperationException($"Could not find expected build artifacts dir at '{buildArtifactsDir}'.");
	foreach (var file in Directory.GetFiles(buildArtifactsDir)) {
		var fileName = Path.GetFileName(file);
		Console.WriteLine($"Copying {fileName} to {ultimateOutputDir}");
		File.Copy(file, Path.Combine(ultimateOutputDir, fileName), overwrite: true);
	}
}

// ===================================================================================================================================
// Script starts here
// ===================================================================================================================================

// 1 -- Set up directories
Console.WriteLine("Starting Native Lib Build");

var scriptDir = Directory.GetCurrentDirectory();

if (!Path.GetFileName(scriptDir)?.Equals(ScriptDirName, StringComparison.OrdinalIgnoreCase) ?? false) {
	throw new InvalidOperationException($"You must execute this script from within the '{ScriptDirName}' directory (current dir = '{Path.GetFileName(scriptDir)}').");
}
var nativeProjDir = Directory.GetParent(scriptDir);
if (nativeProjDir?.Name != NativeProjDirName) {
	throw new InvalidOperationException($"You must execute this script in '{NativeProjDirName}/{ScriptDirName}' (actual path = '{nativeProjDir?.Name}/{ScriptDirName}').");
}

var repoRootFullPath = Directory.GetParent(nativeProjDir.FullName)?.FullName;
if (repoRootFullPath == null) {
	throw new InvalidOperationException($"Could not get repository root dir (parent of {NativeProjDirName} did not exist).");
}

var interimBuildOutputDir = Path.Combine(
	repoRootFullPath,
	BuildOutputDirName,
	BuildSpaceDirName
);
var ultimateOutputStartDir = Path.Combine(
	repoRootFullPath,
	BuildOutputDirName
);

var thirdPartyBinariesFullPath = Path.Combine(
	nativeProjDir.FullName,
	ThirdPartyBinariesDirPath
);

var commandLineConfigArg = configurations.FirstOrDefault(c => Environment.GetCommandLineArgs().Any(a => a.Equals(c, StringComparison.OrdinalIgnoreCase)));

Console.WriteLine($"\tScript Dir: {scriptDir}");
Console.WriteLine($"\tNative Dir: {nativeProjDir.FullName}");
Console.WriteLine($"\tRepo Root Dir: {repoRootFullPath}");
Console.WriteLine($"\tInterim Build Dir: {interimBuildOutputDir}");
Console.WriteLine($"\tOutput Dir: {ultimateOutputStartDir}");
Console.WriteLine($"\tThird Party Binaries Dir: {thirdPartyBinariesFullPath}");
if (commandLineConfigArg == null) {
	Console.WriteLine($"\tExecuting for all configurations");
}
else {
	Console.WriteLine($"\tExecuting for '{commandLineConfigArg}' configuration only");
}

if (Environment.GetCommandLineArgs().Any(a => a.Equals(WebArg, StringComparison.OrdinalIgnoreCase))) {
	if (!OperatingSystem.IsLinux()) throw new InvalidOperationException("The web build is only supported on Linux.");
	foreach (var configuration in configurations) {
		if (commandLineConfigArg != null && !configuration.Equals(commandLineConfigArg, StringComparison.OrdinalIgnoreCase)) continue;
		ExecuteWeb(nativeProjDir.FullName, repoRootFullPath, configuration);
	}
	return;
}

foreach (var configuration in configurations) {
	if (commandLineConfigArg != null && !configuration.Equals(commandLineConfigArg, StringComparison.OrdinalIgnoreCase)) continue;
	Environment.CurrentDirectory = scriptDir;
	if (Directory.Exists(interimBuildOutputDir)) Directory.Delete(interimBuildOutputDir, true);
	Directory.CreateDirectory(interimBuildOutputDir);
	Environment.CurrentDirectory = interimBuildOutputDir;
	var ultimateOutputDir = Path.Combine(ultimateOutputStartDir, configuration);
	Directory.CreateDirectory(ultimateOutputDir);

	var thirdPartyFilesList = Directory.GetDirectories(thirdPartyBinariesFullPath)
		.SelectMany(d => {
			var configDir = Path.Combine(d, configuration.ToLowerInvariant());
			if (!Directory.Exists(configDir)) {
				Console.WriteLine($"(Could not find {configDir}, skipping binary discovery for {d})");
				return Array.Empty<string>();
			}
			return Directory.GetFiles(configDir, "*", SearchOption.TopDirectoryOnly);
		})
		.ToList();

	if (OperatingSystem.IsWindows()) {
		Console.WriteLine($"\tExecuting for Windows / {configuration}...");
		ExecuteWindows(nativeProjDir.FullName, configuration, thirdPartyFilesList, ultimateOutputDir);
	}
	else if (OperatingSystem.IsLinux()) {
		Console.WriteLine($"\tExecuting for Linux / {configuration}...");
		ExecuteLinux(nativeProjDir.FullName, configuration, thirdPartyFilesList, ultimateOutputDir);
	}
	else if (OperatingSystem.IsMacOS()) {
		Console.WriteLine($"\tExecuting for MacOS / {configuration}...");
		ExecuteMacOS(nativeProjDir.FullName, configuration, thirdPartyFilesList, ultimateOutputDir);
	}
	else {
		throw new InvalidOperationException($"Unsupported OS '{Environment.OSVersion}'.");
	}
}

void ExecuteWeb(string nativeProjDir, string repoRootDir, string config) {
	Console.WriteLine($"\tExecuting for Web / {config}...");
	var webThirdPartyRoot = Path.Combine(repoRootDir, "ThirdParty", BuildOutputDirName, "web");
	var webThirdPartyConfigDir = Path.Combine(webThirdPartyRoot, config);
	if (!Directory.Exists(Path.Combine(webThirdPartyConfigDir, "lib"))) {
		throw new InvalidOperationException($"'{webThirdPartyConfigDir}' does not exist. Build the web third-party libraries first: cd ThirdParty && dotnet run build_and_copy_all_third_party.cs -- web {config.ToLowerInvariant()}");
	}

	var packsDir = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "packs"));
	string FindPackToolsDir(string packKind) {
		var packDir = Directory.GetDirectories(packsDir, $"Microsoft.NET.Runtime.Emscripten.*.{packKind}.linux-x64")
			.OrderByDescending(d => d, StringComparer.Ordinal)
			.FirstOrDefault()
			?? throw new InvalidOperationException($"Could not find the Emscripten {packKind} pack under '{packsDir}'. Install it with: dotnet workload install wasm-tools");
		return Path.Combine(Directory.GetDirectories(packDir).OrderByDescending(d => d, StringComparer.Ordinal).First(), "tools");
	}
	var emsdkToolsDir = Environment.GetEnvironmentVariable("EMSDK_PATH");
	if (String.IsNullOrWhiteSpace(emsdkToolsDir)) emsdkToolsDir = FindPackToolsDir("Sdk");
	var writableCacheDir = Path.Combine(webThirdPartyRoot, "emscripten_cache");
	if (!File.Exists(Path.Combine(writableCacheDir, "sysroot_install.stamp"))) {
		throw new InvalidOperationException($"'{writableCacheDir}' is not seeded. Build the web third-party libraries first.");
	}
	Environment.SetEnvironmentVariable("CC", null);
	Environment.SetEnvironmentVariable("CXX", null);
	Environment.SetEnvironmentVariable("CXXFLAGS", null);
	Environment.SetEnvironmentVariable("EMSDK_PATH", emsdkToolsDir);
	Environment.SetEnvironmentVariable("DOTNET_EMSCRIPTEN_LLVM_ROOT", Path.Combine(emsdkToolsDir, "bin"));
	Environment.SetEnvironmentVariable("DOTNET_EMSCRIPTEN_BINARYEN_ROOT", emsdkToolsDir);
	Environment.SetEnvironmentVariable("DOTNET_EMSCRIPTEN_NODE_JS", Path.Combine(FindPackToolsDir("Node"), "bin", "node"));
	Environment.SetEnvironmentVariable("EM_CACHE", writableCacheDir);
	Environment.SetEnvironmentVariable("EM_FROZEN_CACHE", "0");
	Environment.SetEnvironmentVariable("EMCC_CFLAGS", "-Wno-unused-template");
	Environment.SetEnvironmentVariable("PATH", $"{Path.Combine(emsdkToolsDir, "emscripten")}:{Path.Combine(emsdkToolsDir, "bin")}:{Environment.GetEnvironmentVariable("PATH")}");

	var buildDir = Path.Combine(repoRootDir, BuildOutputDirName, "tffr_native_web", config);
	Directory.CreateDirectory(buildDir);
	void Run(string command, string args) {
		Console.WriteLine($"> {command} {args}");
		var process = Process.Start(new ProcessStartInfo(command, args) { WorkingDirectory = buildDir }) ?? throw new InvalidOperationException($"Could not start '{command}'.");
		process.WaitForExit();
		if (process.ExitCode != 0) throw new InvalidOperationException($"'{command}' exited with code 0x{process.ExitCode:X}.");
	}
	if (!File.Exists(Path.Combine(buildDir, "build.ninja"))) {
		Run("emcmake", $"cmake \"{nativeProjDir}\" -G Ninja -DCMAKE_BUILD_TYPE={config} \"-DTFFR_WEB_THIRD_PARTY_DIR={webThirdPartyConfigDir}\"");
	}
	Run("ninja", "");

	var builtLibrary = Path.Combine(buildDir, "lib" + WebLibraryFileName);
	if (!File.Exists(builtLibrary)) throw new InvalidOperationException($"Expected '{builtLibrary}' to exist after the web build.");
	File.Copy(builtLibrary, Path.Combine(webThirdPartyConfigDir, "lib", WebLibraryFileName), overwrite: true);
	Console.WriteLine($"Copied {WebLibraryFileName} to '{Path.Combine(webThirdPartyConfigDir, "lib")}'.");
}
