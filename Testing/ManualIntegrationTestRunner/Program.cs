using System.Globalization;
using Egodystonic.TinyFFR;

var tests = IntegrationTestCatalog.FindAllForDesktop();

Console.WriteLine("Select test to run (or 'q' to quit):");

for (var i = 0; i < tests.Length; ++i) {
	Console.WriteLine($"\t{i,7} {tests[i].Name}");
}

if (!Int32.TryParse(Console.ReadLine(), NumberStyles.Integer, CultureInfo.InstalledUICulture, out var index) || index < 0 || index >= tests.Length) return;

var testType = tests[index];

Console.WriteLine();
Console.WriteLine("=================================");
Console.WriteLine(testType.Name);
Console.WriteLine("=================================");
Console.WriteLine();

Console.WriteLine($"> {nameof(GlobalSetup)}.{nameof(GlobalSetup.TestSetup)}()");
new GlobalSetup().TestSetup();
Console.WriteLine();

await IntegrationTestCatalog.RunAsync(testType);

Console.WriteLine("Done!");
