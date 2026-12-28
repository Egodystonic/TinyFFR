using System.IO;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text;

namespace TinyFFR.Tests.Integrations.Web;

[SupportedOSPlatform("browser")]
static partial class TestSite {
	const string ModuleName = "TestSite";

	public static Task InitializeAsync() => JSHost.ImportAsync(ModuleName, "../site.js");

	[JSImport("getRequestedTestName", ModuleName)]
	public static partial string? GetRequestedTestName();

	[JSImport("addTest", ModuleName)]
	public static partial void AddTest(string name, string ignoreReason);

	[JSImport("setStatus", ModuleName)]
	public static partial void SetStatus(string state, string text);

	[JSImport("appendLog", ModuleName)]
	public static partial void AppendLog(string text);

	[JSImport("fetchAsset", ModuleName)]
	public static partial byte[]? FetchAsset(string relativePath);
}

[SupportedOSPlatform("browser")]
sealed class TestSiteLogWriter : TextWriter {
	readonly StringBuilder _currentLine = new();

	public override Encoding Encoding => Encoding.UTF8;

	public override void Write(char value) {
		if (value == '\r') return;
		if (value != '\n') {
			_currentLine.Append(value);
			return;
		}
		TestSite.AppendLog(_currentLine.ToString());
		_currentLine.Clear();
	}
}
