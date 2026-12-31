using System.Reflection;
using System.Runtime.Versioning;
using Egodystonic.TinyFFR;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Testing;
using Egodystonic.TinyFFR.Web;

namespace TinyFFR.Tests.Integrations.Web;

[SupportedOSPlatform("browser")]
static class Program {
	public static async Task Main() {
		await TestSite.InitializeAsync();
		Console.SetOut(new TestSiteLogWriter());
		CommonTestAssets.RemoteAssetFetcher = RemoteTestAssets.Fetch;
		TestLoopExtensions.LoopRunner = RunWebLoop;

		var tests = IntegrationTestCatalog.FindAllForWeb().OrderBy(t => t.Name, StringComparer.Ordinal).ToArray();
		foreach (var test in tests) TestSite.AddTest(test.Name, GetIgnoreReason(test) ?? "");

		var requestedTestName = TestSite.GetRequestedTestName();
		if (requestedTestName == null) return;

		var requestedTest = Array.Find(tests, t => t.Name.Equals(requestedTestName, StringComparison.OrdinalIgnoreCase));
		if (requestedTest == null) {
			TestSite.SetStatus("failed", $"There is no test named '{requestedTestName}'.");
			return;
		}
		if (GetIgnoreReason(requestedTest) is { } ignoreReason) {
			TestSite.SetStatus("ignored", $"Not run in a browser: {ignoreReason}");
			return;
		}

		TestSite.SetStatus("running", "Running");
		try {
			await IntegrationTestCatalog.RunAsync(requestedTest);
			TestSite.SetStatus("done", "Done");
		}
		catch (Exception e) {
			Console.WriteLine(e);
			TestSite.SetStatus("failed", $"Failed: {e.GetType().Name}: {e.Message}");
		}
	}

	static string? GetIgnoreReason(Type test) => test.GetCustomAttribute<IgnoredOnWebAttribute>()?.Reason;

	static async Task RunWebLoop(ILocalApplicationLoopBuilder loopBuilder, Func<TimeSpan, ApplicationLoop, bool> tickCallback, int? frameRateCapHz) {
		using var stopSource = new CancellationTokenSource();
		await loopBuilder.StartWebBrowserUiLoopAsync(
			(deltaTime, loop) => {
				if (!tickCallback(deltaTime, loop)) stopSource.Cancel();
			},
			frameRateCapHz,
			cancellationToken: stopSource.Token
		);
	}
}
