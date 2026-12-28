// Created on 2026-12-28 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Environment;
using Egodystonic.TinyFFR.Environment.Local;
using Egodystonic.TinyFFR.Threading;

namespace Egodystonic.TinyFFR.Testing;

public delegate Task TestLoopRunner(ILocalApplicationLoopBuilder loopBuilder, Func<TimeSpan, ApplicationLoop, bool> tickCallback, int? frameRateCapHz);

public static class TestLoopExtensions {
	public static TestLoopRunner LoopRunner { get; set; } = RunDesktopLoop;

	public static Task RunTestLoopAsync(this ILocalApplicationLoopBuilder @this, Func<TimeSpan, ApplicationLoop, bool> tickCallback, int? frameRateCapHz = null) {
		return LoopRunner(@this, tickCallback, frameRateCapHz);
	}

	public static async Task<T> RunTestLoopUntilCompleteAsync<T>(this ILocalApplicationLoopBuilder @this, TinyFfrAsyncOperation<T> operation, TimeSpan timeout, Action? tickAction = null) {
		var operationTask = AwaitOperation();
		await RunTestLoopUntilCompleteAsync(@this, operationTask, timeout, tickAction);
		return await operationTask;

		async Task<T> AwaitOperation() => await operation;
	}

	public static async Task RunTestLoopUntilCompleteAsync(this ILocalApplicationLoopBuilder @this, TinyFfrAsyncOperation operation, TimeSpan timeout, Action? tickAction = null) {
		await RunTestLoopUntilCompleteAsync(@this, AwaitOperation(), timeout, tickAction);

		async Task AwaitOperation() => await operation;
	}

	static async Task RunTestLoopUntilCompleteAsync(ILocalApplicationLoopBuilder loopBuilder, Task operationTask, TimeSpan timeout, Action? tickAction) {
		await loopBuilder.RunTestLoopAsync((_, loop) => {
			if (operationTask.IsCompleted) return false;
			tickAction?.Invoke();
			return loop.TotalIteratedTime < timeout;
		});
		if (!operationTask.IsCompleted) throw new TimeoutException($"Asynchronous operation did not complete within {timeout}.");
		await operationTask;
	}

	static Task RunDesktopLoop(ILocalApplicationLoopBuilder loopBuilder, Func<TimeSpan, ApplicationLoop, bool> tickCallback, int? frameRateCapHz) {
		loopBuilder.StartDesktopLoop(tickCallback, frameRateCapHz);
		return Task.CompletedTask;
	}
}
