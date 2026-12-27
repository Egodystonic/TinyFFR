using System;
using System.Threading;
using System.Threading.Tasks;
using Egodystonic.TinyFFR.Environment.Input;

namespace Egodystonic.TinyFFR.Environment;

sealed class UiLoopTaskRunner {
	readonly Action<TimeSpan>? _tickCallback;
	readonly Action<TimeSpan, ILatestInputRetriever>? _tickCallbackWithInput;
	readonly CancellationToken _cancellationToken;
	readonly Thread _uiThread = Thread.CurrentThread;
	readonly SynchronizationContext? _uiSyncContext = SynchronizationContext.Current;
	readonly TaskCompletionSource _completionSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
	CancellationTokenRegistration _cancellationRegistration;
	IDisposable? _loop;
	bool _isStopped;

	public UiLoopTaskRunner(Action<TimeSpan> tickCallback, CancellationToken cancellationToken) {
		ArgumentNullException.ThrowIfNull(tickCallback);
		_tickCallback = tickCallback;
		_cancellationToken = cancellationToken;
	}
	public UiLoopTaskRunner(Action<TimeSpan, ILatestInputRetriever> tickCallback, CancellationToken cancellationToken) {
		ArgumentNullException.ThrowIfNull(tickCallback);
		_tickCallbackWithInput = tickCallback;
		_cancellationToken = cancellationToken;
	}

	public Task RunUntilStoppedAsync(IDisposable loop) {
		ArgumentNullException.ThrowIfNull(loop);
		_loop = loop;
		_cancellationRegistration = _cancellationToken.Register(static state => ((UiLoopTaskRunner) state!).HandleCancellation(), this);
		return _completionSource.Task;
	}

	public void Tick(TimeSpan deltaTime) => ExecuteTick(deltaTime, null);
	public void Tick(TimeSpan deltaTime, ILatestInputRetriever input) => ExecuteTick(deltaTime, input);

	void ExecuteTick(TimeSpan deltaTime, ILatestInputRetriever? input) {
		if (_cancellationToken.IsCancellationRequested) {
			Stop(null);
			return;
		}
		try {
			if (_tickCallbackWithInput != null) _tickCallbackWithInput(deltaTime, input!);
			else _tickCallback!(deltaTime);
		}
		catch (Exception e) when (!_isStopped) {
			Stop(e);
		}
	}

	void HandleCancellation() {
		if (Thread.CurrentThread == _uiThread) Stop(null);
		else _uiSyncContext?.Post(static state => ((UiLoopTaskRunner) state!).Stop(null), this);
	}

	void Stop(Exception? tickException) {
		if (_isStopped) return;
		_isStopped = true;
		_cancellationRegistration.Unregister();
		try {
			_loop?.Dispose();
		}
		finally {
			if (tickException != null) _completionSource.TrySetException(tickException);
			else _completionSource.TrySetResult();
		}
	}
}
