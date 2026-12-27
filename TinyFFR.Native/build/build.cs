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
const string DebugConfiguration = "Debug";
const string ReleaseConfiguration = "Release";
const string DesktopTarget = "desktop";
const string WebTarget = "web";
var configurations = new[] { DebugConfiguration, ReleaseConfiguration };
var targets = new[] { DesktopTarget, WebTarget };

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
string? FindInVisualStudio(string relativePath) {
	var vsWherePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft Visual Studio", "Installer", "vswhere.exe");
	if (!File.Exists(vsWherePath)) return null;
	var vsWhere = Process.Start(new ProcessStartInfo(vsWherePath, $"-latest -products * -find **\\{relativePath}") { RedirectStandardOutput = true });
	return vsWhere?.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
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
	else if (FindInVisualStudio(@"Current\Bin\MSBuild.exe") is { } discoveredLocation) msBuildLocation = discoveredLocation;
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
void ExecuteDesktop(string nativeProjDir, string config, string scriptDir, string interimBuildOutputDir, string ultimateOutputStartDir, string thirdPartyBinariesFullPath) {
	Environment.CurrentDirectory = scriptDir;
	if (Directory.Exists(interimBuildOutputDir)) Directory.Delete(interimBuildOutputDir, true);
	Directory.CreateDirectory(interimBuildOutputDir);
	Environment.CurrentDirectory = interimBuildOutputDir;
	var ultimateOutputDir = Path.Combine(ultimateOutputStartDir, config);
	Directory.CreateDirectory(ultimateOutputDir);

	var thirdPartyFilesList = Directory.GetDirectories(thirdPartyBinariesFullPath)
		.SelectMany(d => {
			var configDir = Path.Combine(d, config.ToLowerInvariant());
			if (!Directory.Exists(configDir)) {
				Console.WriteLine($"(Could not find {configDir}, skipping binary discovery for {d})");
				return Array.Empty<string>();
			}
			return Directory.GetFiles(configDir, "*", SearchOption.TopDirectoryOnly);
		})
		.ToList();

	if (OperatingSystem.IsWindows()) {
		Console.WriteLine($"\tExecuting for Windows / {config}...");
		ExecuteWindows(nativeProjDir, config, thirdPartyFilesList, ultimateOutputDir);
	}
	else if (OperatingSystem.IsLinux()) {
		Console.WriteLine($"\tExecuting for Linux / {config}...");
		ExecuteLinux(nativeProjDir, config, thirdPartyFilesList, ultimateOutputDir);
	}
	else if (OperatingSystem.IsMacOS()) {
		Console.WriteLine($"\tExecuting for MacOS / {config}...");
		ExecuteMacOS(nativeProjDir, config, thirdPartyFilesList, ultimateOutputDir);
	}
	else {
		throw new InvalidOperationException($"Unsupported OS '{Environment.OSVersion}'.");
	}
}
void ExecuteWeb(string nativeProjDir, string repoRootDir, string webThirdPartyRoot, string config, Dictionary<string, string?> environment) {
	const string WebLibraryFileName = "TinyFFR.Native.a";

	Console.WriteLine($"\tExecuting for Web / {config}...");
	var webThirdPartyConfigDir = Path.Combine(webThirdPartyRoot, config);
	var buildDir = Path.Combine(repoRootDir, BuildOutputDirName, "tffr_native_web", config);
	Directory.CreateDirectory(buildDir);
	void RunCmake(string args) {
		Console.WriteLine($"> cmake {args}");
		var startInfo = new ProcessStartInfo("cmake", args) { WorkingDirectory = buildDir };
		foreach (var (name, value) in environment) {
			if (value == null) startInfo.Environment.Remove(name);
			else startInfo.Environment[name] = value;
		}
		var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start 'cmake'.");
		process.WaitForExit();
		if (process.ExitCode != 0) throw new InvalidOperationException($"'cmake' exited with code 0x{process.ExitCode:X}.");
	}
	if (!File.Exists(Path.Combine(buildDir, "build.ninja"))) {
		var toolchainFile = Path.Combine(environment["EMSDK_PATH"]!, "emscripten", "cmake", "Modules", "Platform", "Emscripten.cmake");
		RunCmake($"\"{nativeProjDir}\" -G Ninja \"-DCMAKE_TOOLCHAIN_FILE={toolchainFile.Replace('\\', '/')}\" -DCMAKE_BUILD_TYPE={config} \"-DTFFR_WEB_THIRD_PARTY_DIR={webThirdPartyConfigDir.Replace('\\', '/')}\"");
	}
	RunCmake("--build .");

	var builtLibrary = Path.Combine(buildDir, "lib" + WebLibraryFileName);
	if (!File.Exists(builtLibrary)) throw new InvalidOperationException($"Expected '{builtLibrary}' to exist after the web build.");
	File.Copy(builtLibrary, Path.Combine(webThirdPartyConfigDir, "lib", WebLibraryFileName), overwrite: true);
	Console.WriteLine($"Copied {WebLibraryFileName} to '{Path.Combine(webThirdPartyConfigDir, "lib")}'.");
}
Dictionary<string, string?> CreateWebEnvironment(string webThirdPartyRoot, string[] requiredConfigs) {
	var excludeWebHint = $"or pass '{DesktopTarget}' to leave out the web build";
	var writableCacheDir = Path.Combine(webThirdPartyRoot, "emscripten_cache");
	var missingDir = requiredConfigs.Select(c => Path.Combine(webThirdPartyRoot, c, "lib")).Append(writableCacheDir).FirstOrDefault(d => !Directory.Exists(d));
	if (missingDir != null) {
		throw new InvalidOperationException($"'{missingDir}' does not exist. Build the web third-party libraries first (cd ThirdParty && dotnet run build_and_copy_all_third_party.cs -- web), {excludeWebHint}.");
	}

	string? FindPackToolsDirOrNull(string packKind) {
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
	string FindPackToolsDir(string packKind) {
		return FindPackToolsDirOrNull(packKind)
			?? throw new InvalidOperationException($"Could not find the Emscripten {packKind} pack. Install it with 'dotnet workload install wasm-tools', {excludeWebHint}.");
	}

	var emsdkToolsDir = Environment.GetEnvironmentVariable("EMSDK_PATH");
	if (String.IsNullOrWhiteSpace(emsdkToolsDir)) emsdkToolsDir = FindPackToolsDir("Sdk");
	var pathEntries = new List<string> { Path.Combine(emsdkToolsDir, "emscripten"), Path.Combine(emsdkToolsDir, "bin") };
	pathEntries.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
	if (OperatingSystem.IsWindows() && !pathEntries.Any(p => File.Exists(Path.Combine(p, "ninja.exe")))) {
		pathEntries.Add(Path.GetDirectoryName(FindInVisualStudio("ninja.exe")) ?? throw new InvalidOperationException("Could not find ninja.exe. Install the 'C++ CMake tools for Windows' component of Visual Studio or add Ninja to your PATH."));
	}

	var result = new Dictionary<string, string?> {
		["CC"] = null,
		["CXX"] = null,
		["CXXFLAGS"] = null,
		["EMSDK_PATH"] = emsdkToolsDir,
		["DOTNET_EMSCRIPTEN_LLVM_ROOT"] = Path.Combine(emsdkToolsDir, "bin"),
		["DOTNET_EMSCRIPTEN_BINARYEN_ROOT"] = emsdkToolsDir,
		["DOTNET_EMSCRIPTEN_NODE_JS"] = Path.Combine(FindPackToolsDir("Node"), "bin", OperatingSystem.IsWindows() ? "node.exe" : "node"),
		["EM_CACHE"] = writableCacheDir,
		["EM_FROZEN_CACHE"] = "0",
		["EMCC_CFLAGS"] = "-Wno-unused-template",
		["PATH"] = String.Join(Path.PathSeparator, pathEntries)
	};
	if (FindPackToolsDirOrNull("Python") is { } pythonToolsDir) {
		result["EMSDK_PYTHON"] = OperatingSystem.IsWindows() ? Path.Combine(pythonToolsDir, "python.exe") : Path.Combine(pythonToolsDir, "bin", "python3");
	}
	return result;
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
var webThirdPartyFullPath = Path.Combine(
	repoRootFullPath,
	"ThirdParty",
	BuildOutputDirName,
	WebTarget
);

var commandLineConfigArg = configurations.FirstOrDefault(c => Environment.GetCommandLineArgs().Any(a => a.Equals(c, StringComparison.OrdinalIgnoreCase)));
var commandLineTargetArgs = targets.Where(t => Environment.GetCommandLineArgs().Any(a => a.Equals(t, StringComparison.OrdinalIgnoreCase))).ToArray();
var selectedTargets = commandLineTargetArgs.Length == 0 ? targets : commandLineTargetArgs;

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
Console.WriteLine($"\tExecuting for target platform(s): {String.Join(", ", selectedTargets)}");

var selectedConfigurations = commandLineConfigArg == null ? configurations : [commandLineConfigArg];
var webEnvironment = selectedTargets.Contains(WebTarget) ? CreateWebEnvironment(webThirdPartyFullPath, selectedConfigurations) : new Dictionary<string, string?>();

foreach (var configuration in selectedConfigurations) {
	if (selectedTargets.Contains(DesktopTarget)) {
		ExecuteDesktop(nativeProjDir.FullName, configuration, scriptDir, interimBuildOutputDir, ultimateOutputStartDir, thirdPartyBinariesFullPath);
	}
	if (selectedTargets.Contains(WebTarget)) {
		ExecuteWeb(nativeProjDir.FullName, repoRootFullPath, webThirdPartyFullPath, configuration, webEnvironment);
	}
}
