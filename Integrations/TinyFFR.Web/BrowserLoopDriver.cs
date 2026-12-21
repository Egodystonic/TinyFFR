using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Input;

namespace Egodystonic.TinyFFR.Web;

[SupportedOSPlatform("browser")]
static partial class BrowserLoopDriver {
	static readonly List<BrowserLoopRegistration> _registrations = new();

	public static BrowserLoopRegistration Register(ApplicationLoop loop, Action<TimeSpan>? tickCallback, Action<TimeSpan, ILatestInputRetriever>? tickCallbackWithInput) {
		var registration = new BrowserLoopRegistration(loop, tickCallback, tickCallbackWithInput);
		_registrations.Add(registration);
		return registration;
	}

	public static void Unregister(BrowserLoopRegistration registration) => _registrations.Remove(registration);

	[JSExport]
	internal static void Tick(double timestampMilliseconds) {
		for (var i = _registrations.Count - 1; i >= 0; --i) {
			if (i >= _registrations.Count) continue;
			_registrations[i].Tick();
		}
	}
}

[SupportedOSPlatform("browser")]
sealed class BrowserLoopRegistration : IDisposable {
	readonly ApplicationLoop _loop;
	readonly Action<TimeSpan>? _tickCallback;
	readonly Action<TimeSpan, ILatestInputRetriever>? _tickCallbackWithInput;
	TaskCompletionSource? _completionSource;
	CancellationTokenRegistration _cancellationRegistration;
	bool _isDisposed;

	public BrowserLoopRegistration(ApplicationLoop loop, Action<TimeSpan>? tickCallback, Action<TimeSpan, ILatestInputRetriever>? tickCallbackWithInput) {
		_loop = loop;
		_tickCallback = tickCallback;
		_tickCallbackWithInput = tickCallbackWithInput;
	}

	public Task RunUntilStoppedAsync(CancellationToken cancellationToken) {
		_completionSource = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		if (cancellationToken.CanBeCanceled) {
			_cancellationRegistration = cancellationToken.Register(static state => ((BrowserLoopRegistration) state!).Dispose(), this);
		}
		return _completionSource.Task;
	}

	public void Tick() {
		if (_isDisposed || !_loop.TryIterateOnce(out var deltaTime)) return;
		try {
			if (_tickCallbackWithInput != null) _tickCallbackWithInput(deltaTime, _loop.Input);
			else _tickCallback?.Invoke(deltaTime);
		}
		catch (Exception e) when (_completionSource != null) {
			Stop();
			_completionSource.TrySetException(e);
		}
	}

	public void Dispose() {
		if (_isDisposed) return;
		Stop();
		_completionSource?.TrySetResult();
	}

	void Stop() {
		if (_isDisposed) return;
		_isDisposed = true;
		BrowserLoopDriver.Unregister(this);
		_cancellationRegistration.Dispose();
		_loop.Dispose();
	}
}
