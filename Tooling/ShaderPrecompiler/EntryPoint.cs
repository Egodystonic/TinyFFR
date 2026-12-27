using Egodystonic.TinyFFR;

Console.Clear();

var solutionDir = Directory.GetCurrentDirectory();
while (!Path.GetFileName(solutionDir).Equals("Tooling")) {
	solutionDir	= Directory.GetParent(solutionDir)?.FullName ?? throw new ApplicationException("Can't find tooling dir");
}
solutionDir = Directory.GetParent(solutionDir)?.FullName ?? throw new ApplicationException("Can't find solution dir");

var matcBuildDir = Path.Combine(solutionDir, "ThirdParty", "build_output", "web", "host_tools", "tools", "matc");
var matcFileName = OperatingSystem.IsWindows() ? "matc.exe" : "matc";
string[] possibleMatcLocations = [
	Path.Combine(matcBuildDir, "Release", matcFileName),
	Path.Combine(matcBuildDir, matcFileName)
];
var matcLocation = possibleMatcLocations.FirstOrDefault(File.Exists) ?? possibleMatcLocations[0];

var shaderSourcesLocation = Path.Combine(
	solutionDir,
	"TinyFFR", "Assets", "Materials", "Local", "Shaders"
);

CompilationTarget[] targets = [
	new(
		Name: "desktop",
		DestinationDir: Path.Combine(shaderSourcesLocation, "CompiledObjects"),
		MatcApiArgs: "-a vulkan -a metal",
		FeatureLevel: 3,
		IsWeb: false
	),
	new(
		Name: "web",
		DestinationDir: Path.Combine(solutionDir, "Integrations", "TinyFFR.Web", "Assets", "Materials", "CompiledObjects"),
		MatcApiArgs: "-a webgpu",
		FeatureLevel: 2,
		IsWeb: true
	)
];
foreach (var target in targets) Directory.CreateDirectory(target.DestinationDir);

Console.WriteLine("Key directories:");
Console.WriteLine();
Console.WriteLine("\tmatc");
Console.WriteLine("\t\t" + matcLocation);
Console.WriteLine("\t\tExists: " + File.Exists(matcLocation));
if (!File.Exists(matcLocation)) {
	Console.WriteLine();
	Console.WriteLine("Build matc first: cd ThirdParty && dotnet run build_and_copy_all_third_party.cs -- web release");
	return;
}
Console.WriteLine();
foreach (var target in targets) {
	Console.WriteLine($"\tTarget folder ({target.Name})");
	Console.WriteLine("\t\t" + target.DestinationDir);
	Console.WriteLine("\t\tExists: " + Directory.Exists(target.DestinationDir));
	Console.WriteLine();
}
Console.WriteLine("\tShaders");
Console.WriteLine("\t\t" + shaderSourcesLocation);
Console.WriteLine("\t\tExists: " + Directory.Exists(shaderSourcesLocation));

Console.WriteLine();
Console.WriteLine();
Console.WriteLine();
Console.WriteLine("Continue? (Y/n)");
var userSelectedContinue = false;
while (!userSelectedContinue) {
	switch (Console.ReadLine()?.ToLowerInvariant()) {
		case "y": userSelectedContinue = true; break;
		case "n": return;
	}
}
Console.WriteLine();
Console.WriteLine();

Console.WriteLine();
var allShaderSourceFiles = Directory.GetFiles(shaderSourcesLocation, "shader_*.txt");
Console.WriteLine("Shader source files found:");
foreach (var sourceFile in allShaderSourceFiles) {
	Console.WriteLine("\t" + Path.GetFileName(sourceFile));
}

Console.WriteLine();
Console.WriteLine("Enter a filter string to only (re)compile matching shader file(s), or leave empty to compile all:");
var filter = Console.ReadLine()?.Trim();
var filterIsActive = !String.IsNullOrEmpty(filter);

var shaderSourceFiles = filterIsActive
	? allShaderSourceFiles.Where(f => Path.GetFileName(f).Contains(filter!, StringComparison.OrdinalIgnoreCase)).ToArray()
	: allShaderSourceFiles;

if (shaderSourceFiles.Length == 0) {
	Console.WriteLine();
	Console.WriteLine("No shader source files matched filter '" + filter + "'. Nothing to do.");
	return;
}

if (filterIsActive) {
	Console.WriteLine();
	Console.WriteLine("Shader source files matching filter '" + filter + "':");
	foreach (var sourceFile in shaderSourceFiles) {
		Console.WriteLine("\t" + Path.GetFileName(sourceFile));
	}
}

// Map each compiled object to the source file it was produced from (its longest matching name-start owner),
// so that when a filter is active we only delete objects that this run will also recreate.
static string DestinationNameStart(string sourceFile) => Path.GetFileNameWithoutExtension(sourceFile)["shader_".Length..];
var allSourceNameStarts = allShaderSourceFiles.Select(DestinationNameStart).ToArray();
var selectedSourceNameStarts = shaderSourceFiles.Select(DestinationNameStart).ToHashSet(StringComparer.OrdinalIgnoreCase);

bool ObjectIsOwnedBySelectedSource(string objFilePath) {
	var objName = Path.GetFileName(objFilePath);
	string? owner = null;
	foreach (var nameStart in allSourceNameStarts) {
		var isOwnedByNameStart = objName.StartsWith(nameStart + "_", StringComparison.OrdinalIgnoreCase)
								|| objName.StartsWith(nameStart + ".", StringComparison.OrdinalIgnoreCase);
		if (isOwnedByNameStart && (owner == null || nameStart.Length > owner.Length)) owner = nameStart;
	}
	return owner != null && selectedSourceNameStarts.Contains(owner);
}

Console.WriteLine();
var allCompiledObjects = targets.SelectMany(t => Directory.GetFiles(t.DestinationDir, "*.zip")).ToArray();
var compiledObjectsToDelete = filterIsActive
	? allCompiledObjects.Where(ObjectIsOwnedBySelectedSource).ToArray()
	: allCompiledObjects;
Console.WriteLine("Previous compiled objects to be deleted:");
foreach (var objFile in compiledObjectsToDelete) {
	Console.WriteLine("\t" + Path.GetRelativePath(solutionDir, objFile));
}

Console.WriteLine();
Console.WriteLine();
Console.WriteLine();
Console.WriteLine("Continue? (Y/n)");
userSelectedContinue = false;
while (!userSelectedContinue) {
	switch (Console.ReadLine()?.ToLowerInvariant()) {
		case "y": userSelectedContinue = true; break;
		case "n": return;
	}
}
Console.WriteLine();

CompilerRunner.Execute(matcLocation, targets, shaderSourceFiles, compiledObjectsToDelete);