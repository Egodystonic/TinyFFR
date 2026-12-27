using System.Runtime.Versioning;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Local;

namespace Egodystonic.TinyFFR.Web;

[SupportedOSPlatform("browser")]
public static class TinyFfrWebExtensions {
	public static IDisposable StartWebBrowserUiLoop(this ILocalApplicationLoopBuilder @this, Action<TimeSpan> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default) {
		ArgumentNullException.ThrowIfNull(@this);
		ArgumentNullException.ThrowIfNull(tickCallback);
		return BrowserLoopDriver.Register(CreateBrowserLoop(@this, frameRateCapHz, name), tickCallback, null);
	}

	public static IDisposable StartWebBrowserUiLoop(this ILocalApplicationLoopBuilder @this, Action<TimeSpan, ILatestInputRetriever> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default) {
		ArgumentNullException.ThrowIfNull(@this);
		ArgumentNullException.ThrowIfNull(tickCallback);
		return BrowserLoopDriver.Register(CreateBrowserLoop(@this, frameRateCapHz, name), null, tickCallback);
	}

	public static Task StartWebBrowserUiLoopAsync(this ILocalApplicationLoopBuilder @this, Action<TimeSpan> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default, CancellationToken cancellationToken = default) {
		ArgumentNullException.ThrowIfNull(@this);
		ArgumentNullException.ThrowIfNull(tickCallback);
		return BrowserLoopDriver.Register(CreateBrowserLoop(@this, frameRateCapHz, name), tickCallback, null).RunUntilStoppedAsync(cancellationToken);
	}

	public static Task StartWebBrowserUiLoopAsync(this ILocalApplicationLoopBuilder @this, Action<TimeSpan, ILatestInputRetriever> tickCallback, int? frameRateCapHz = null, ReadOnlySpan<char> name = default, CancellationToken cancellationToken = default) {
		ArgumentNullException.ThrowIfNull(@this);
		ArgumentNullException.ThrowIfNull(tickCallback);
		return BrowserLoopDriver.Register(CreateBrowserLoop(@this, frameRateCapHz, name), null, tickCallback).RunUntilStoppedAsync(cancellationToken);
	}

	static ApplicationLoop CreateBrowserLoop(ILocalApplicationLoopBuilder builder, int? frameRateCapHz, ReadOnlySpan<char> name) {
		return builder.CreateLoop(new LocalApplicationLoopCreationConfig {
			FrameRateCapHz = frameRateCapHz,
			Name = name,
			FrameTimingPrecisionBusyWaitTime = TimeSpan.Zero
		});
	}
}
