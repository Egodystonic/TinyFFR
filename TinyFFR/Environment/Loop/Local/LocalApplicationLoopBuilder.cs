// Created on 2024-01-18 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System;
using System.Diagnostics;
using System.Reflection.Metadata;
using System.Security;
using System.Threading;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Environment.Input.Local;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Resources;
using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;

namespace Egodystonic.TinyFFR.Environment.Local;

[SuppressUnmanagedCodeSecurity]
sealed class LocalApplicationLoopBuilder : ILocalApplicationLoopBuilder, IApplicationLoopImplProvider, IResourceDirectory<ApplicationLoop>, IDisposable, ILocalResourceImplProvider {
	readonly record struct HandleTrackingData(
		TimeSpan MaxCpuBusyWaitTime, 
		TimeSpan FrameInterval, 
		long PreviousIterationScheduledStartTimestamp, 
		long PreviousIterationReturnTimestamp, 
		long PreviousIterationPollTimestamp,
		long SmoothedIterationPollInterval,
		TimeSpan TotalIteratedTime,
		TimeSpan CooperativeTaskTimeSinceLastIteration,
		TimeSpan BaselineIterationInterval,
		bool ShouldIterateInput,
		bool ShouldTranscribeText,
		InputKeyRepeatMode KeyRepeatMode,
		float? CooperativeTaskTimeFraction
	);
	readonly record struct IterationTimingData(
		PooledHeapMemory<TimeSpan> TimingBuffer,
		int PreviousIterationSlot,
		bool TimingBufferIsFilled
	) {
		public int NumSlotsWritten => TimingBufferIsFilled ? TimingBuffer.Span.Length : (PreviousIterationSlot + 1); 
	}

	const string DefaultLoopName = "Unnamed Loop";
	const double BaselineIterationIntervalSmoothingFactor = 0.1d;
	const long IterationPollIntervalSmoothingDivisor = 8L;
	readonly LocalFactoryGlobalObjectGroup _globals;
	readonly ArrayPoolBackedMap<ResourceHandle<ApplicationLoop>, HandleTrackingData> _handleDataMap = new();
	readonly ArrayPoolBackedMap<ResourceHandle<ApplicationLoop>, IterationTimingData> _iterationTimingsMap = new();
#pragma warning disable CA2213 // Wants us to dispose _latestInputRetriever, but this is taken care of by the LocalInputManager
	readonly LocalLatestInputRetriever? _latestInputRetriever;
	readonly int _iterationTimingBufferMask;
#pragma warning restore CA2213
	nuint _prevHandleId = 0;
	readonly float? _defaultCooperativeTaskTimeFractionPerIteration;
	readonly InputKeyRepeatMode _defaultKeyRepeatMode;
	bool _isDisposed = false;

	public LocalApplicationLoopBuilder(LocalApplicationLoopBuilderConfig config, LocalFactoryGlobalObjectGroup globals) {
		ArgumentNullException.ThrowIfNull(globals);

		_globals = globals;
		_latestInputRetriever = globals.InHeadlessEnvironment ? null : LocalInputManager.IncrementRefCountAndGetRetriever();
		_iterationTimingBufferMask = (1 << config.FrameRateBufferSizeLog2) - 1;
		_defaultCooperativeTaskTimeFractionPerIteration = config.TargetPerFrameAsyncCooperativeTaskTimeFraction;
		_defaultKeyRepeatMode = config.InputKeyRepeatMode;
	}

	public ApplicationLoop CreateLoop(in LocalApplicationLoopCreationConfig config) {
		ThrowIfThisIsDisposed();
		config.ThrowIfInvalid();

		var curTime = Stopwatch.GetTimestamp();
		var handle = (ResourceHandle<ApplicationLoop>) (++_prevHandleId);
		var existingLoopIteratesInput = false;
		foreach (var existingLoop in _handleDataMap.Values) {
			if (existingLoop.ShouldIterateInput) {
				existingLoopIteratesInput = true;
				break;
			}
		}
		var shouldIterateInput = (config.IterationShouldPumpSystemEventQueue ?? !existingLoopIteratesInput) && !_globals.InHeadlessEnvironment;
		_handleDataMap.Add(handle, new(config.MaxCpuBusyWaitTime, config.BaseConfig.FrameInterval, curTime, curTime, curTime, 0L, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, shouldIterateInput, false, _defaultKeyRepeatMode, _defaultCooperativeTaskTimeFractionPerIteration));
		_iterationTimingsMap.Add(handle, new(_globals.HeapPool.Borrow<TimeSpan>(_iterationTimingBufferMask + 1), -1, false));
		_globals.StoreResourceNameOrDefaultIfEmpty(handle.Ident, config.BaseConfig.Name, DefaultLoopName);
		return new(handle, this);
	}

	public ILatestInputRetriever GetInputStateProvider(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _latestInputRetriever ?? throw new InvalidOperationException("Input is not available in headless mode.");
	}

	public bool GetEnableInputTextTranscription(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _handleDataMap[handle].ShouldTranscribeText;
	}
	public void SetEnableInputTextTranscription(ResourceHandle<ApplicationLoop> handle, bool enable) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_handleDataMap[handle] = _handleDataMap[handle] with { ShouldTranscribeText = enable };
	}

	public InputKeyRepeatMode GetInputKeyRepeatMode(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _handleDataMap[handle].KeyRepeatMode;
	}
	public void SetInputKeyRepeatMode(ResourceHandle<ApplicationLoop> handle, InputKeyRepeatMode mode) {
		ThrowIfThisOrHandleIsDisposed(handle);
		if (!Enum.IsDefined(mode)) {
			throw new ArgumentOutOfRangeException(nameof(mode), mode, $"Must be a defined {nameof(InputKeyRepeatMode)} value.");
		}
		_handleDataMap[handle] = _handleDataMap[handle] with { KeyRepeatMode = mode };
	}

	long GetNextIterationScheduledStartTimestamp(ResourceHandle<ApplicationLoop> handle) {
		var data = _handleDataMap[handle];
		return data.PreviousIterationScheduledStartTimestamp + data.FrameInterval.ToStopwatchTicks();
	}
	TimeSpan GetWaitTimeUntilNextFrameStart(ResourceHandle<ApplicationLoop> handle) {
		var result = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), GetNextIterationScheduledStartTimestamp(handle));
		return result > TimeSpan.Zero ? result : TimeSpan.Zero;
	}
	void AdvanceIterationSchedule(ResourceHandle<ApplicationLoop> handle) {
		var data = _handleDataMap[handle];
		var intervalStopwatchTicks = data.FrameInterval.ToStopwatchTicks();
		var iterationStartTimestamp = Stopwatch.GetTimestamp();
		_handleDataMap[handle] = data with {
			PreviousIterationScheduledStartTimestamp = Math.Max(data.PreviousIterationScheduledStartTimestamp + intervalStopwatchTicks, iterationStartTimestamp - intervalStopwatchTicks)
		};
	}
	TimeSpan? GetCooperativeTaskBudget(ResourceHandle<ApplicationLoop> handle) {
		if (_handleDataMap[handle].CooperativeTaskTimeFraction is not { } configuredFraction) return null;
		if (configuredFraction <= 0f) return TimeSpan.Zero;
		var baselineInterval = _handleDataMap[handle].BaselineIterationInterval;
		if (baselineInterval <= TimeSpan.Zero) return TimeSpan.Zero;
		return baselineInterval * configuredFraction;
	}

	void ExecuteCooperativeTasksAndRecordElapsedTime(ResourceHandle<ApplicationLoop> handle) {
		var startTimestamp = Stopwatch.GetTimestamp();
		_globals.ExecutePendingCooperativePrimaryThreadJobs(GetCooperativeTaskBudget(handle));
		_handleDataMap[handle] = _handleDataMap[handle] with {
			CooperativeTaskTimeSinceLastIteration = _handleDataMap[handle].CooperativeTaskTimeSinceLastIteration + Stopwatch.GetElapsedTime(startTimestamp)
		};
	}

	void UpdateBaselineIterationInterval(ResourceHandle<ApplicationLoop> handle, TimeSpan deltaTime) {
		var curData = _handleDataMap[handle];
		var intervalExcludingCooperativeTasks = deltaTime - curData.CooperativeTaskTimeSinceLastIteration;
		if (intervalExcludingCooperativeTasks < TimeSpan.Zero) intervalExcludingCooperativeTasks = TimeSpan.Zero;
		_handleDataMap[handle] = curData with {
			BaselineIterationInterval = curData.BaselineIterationInterval <= TimeSpan.Zero
				? intervalExcludingCooperativeTasks
				: curData.BaselineIterationInterval + (intervalExcludingCooperativeTasks - curData.BaselineIterationInterval) * BaselineIterationIntervalSmoothingFactor,
			CooperativeTaskTimeSinceLastIteration = TimeSpan.Zero
		};
	}
	void ExecuteIteration(ResourceHandle<ApplicationLoop> handle) {
		var data = _handleDataMap[handle];
		if (!data.ShouldIterateInput) return;
		_latestInputRetriever?.IterateSystemWideInput(
			data.ShouldTranscribeText, 
			data.KeyRepeatMode == InputKeyRepeatMode.Always || (data.ShouldTranscribeText && data.KeyRepeatMode == InputKeyRepeatMode.WhileTranscribingText)
		);
	}

	public TimeSpan IterateOnce(ResourceHandle<ApplicationLoop> handle, bool executePendingPrimaryThreadCooperativeTasks) {
		ThrowIfThisOrHandleIsDisposed(handle);
		if (_globals.InBrowserEnvironment) {
			throw new NotSupportedException(
				$"{nameof(ApplicationLoop.IterateOnce)} is not supported in browser mode, because it waits until the next frame is due and the browser's single thread can not wait. " +
				$"Use {nameof(ApplicationLoop.TryIterateOnce)} from a browser frame callback instead (e.g. StartBrowserLoop or RunBrowserLoopAsync in Egodystonic.TinyFFR.Web)."
			);
		}

		static void WaitUntilTimestamp(long targetTimestamp, TimeSpan maxCpuBusyWaitTime) {
			while (true) {
				var remainingTime = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), targetTimestamp);
				if (remainingTime <= TimeSpan.Zero) return;
				var sleepMilliseconds = maxCpuBusyWaitTime > TimeSpan.Zero
					? Math.Floor((remainingTime - maxCpuBusyWaitTime).TotalMilliseconds)
					: Math.Ceiling(remainingTime.TotalMilliseconds);
				if (sleepMilliseconds < 1d) break;
				Thread.Sleep((int) Math.Min(sleepMilliseconds, Int32.MaxValue));
			}
			var spinWaiter = new SpinWait();
			while (Stopwatch.GetTimestamp() < targetTimestamp) spinWaiter.SpinOnce(sleep1Threshold: -1);
		}
		
		if (executePendingPrimaryThreadCooperativeTasks) {
			FixedByteSlabPool.NudgeLiveInstanceTimers();
			ExecuteCooperativeTasksAndRecordElapsedTime(handle);
		}

		WaitUntilTimestamp(GetNextIterationScheduledStartTimestamp(handle), _handleDataMap[handle].MaxCpuBusyWaitTime);
		AdvanceIterationSchedule(handle);
		ExecuteIteration(handle);

		var dt = Stopwatch.GetElapsedTime(_handleDataMap[handle].PreviousIterationReturnTimestamp);
		_handleDataMap[handle] = _handleDataMap[handle] with {
			PreviousIterationReturnTimestamp = Stopwatch.GetTimestamp(),
			TotalIteratedTime = _handleDataMap[handle].TotalIteratedTime + dt
		};
		UpdateBaselineIterationInterval(handle, dt);
		LogIterationTiming(handle, dt);
		return dt;
	}
	public bool TryIterateOnce(ResourceHandle<ApplicationLoop> handle, out TimeSpan outDeltaTime, bool executePendingPrimaryThreadCooperativeTasks) {
		ThrowIfThisOrHandleIsDisposed(handle);
		static long CalculateSmoothedIterationPollInterval(long previousSmoothedPollInterval, long intervalStopwatchTicks, long previousPollTimestamp, long currentTimestamp) {
			var pollInterval = Math.Clamp(currentTimestamp - previousPollTimestamp, 0L, intervalStopwatchTicks);
			if (previousSmoothedPollInterval <= 0L) return pollInterval;
			return previousSmoothedPollInterval + (pollInterval - previousSmoothedPollInterval) / IterationPollIntervalSmoothingDivisor;
		}
		static bool IsPolledIterationDue(long nextIterationScheduledStartTimestamp, long intervalStopwatchTicks, long smoothedPollInterval, long currentTimestamp) {
			return currentTimestamp + Math.Min(smoothedPollInterval, intervalStopwatchTicks) / 2L >= nextIterationScheduledStartTimestamp;
		}
		
		if (executePendingPrimaryThreadCooperativeTasks) {
			FixedByteSlabPool.NudgeLiveInstanceTimers();
			ExecuteCooperativeTasksAndRecordElapsedTime(handle);
		}

		var currentTimestamp = Stopwatch.GetTimestamp();
		var intervalStopwatchTicks = _handleDataMap[handle].FrameInterval.ToStopwatchTicks();
		var smoothedPollInterval = CalculateSmoothedIterationPollInterval(_handleDataMap[handle].SmoothedIterationPollInterval, intervalStopwatchTicks, _handleDataMap[handle].PreviousIterationPollTimestamp, currentTimestamp);

		_handleDataMap[handle] = _handleDataMap[handle] with {
			PreviousIterationPollTimestamp = currentTimestamp,
			SmoothedIterationPollInterval = smoothedPollInterval
		};
		if (!IsPolledIterationDue(GetNextIterationScheduledStartTimestamp(handle), intervalStopwatchTicks, smoothedPollInterval, currentTimestamp)) {
			outDeltaTime = default;
			return false;
		}

		AdvanceIterationSchedule(handle);
		ExecuteIteration(handle);

		var dt = Stopwatch.GetElapsedTime(_handleDataMap[handle].PreviousIterationReturnTimestamp);
		_handleDataMap[handle] = _handleDataMap[handle] with {
			PreviousIterationReturnTimestamp = Stopwatch.GetTimestamp(),
			TotalIteratedTime = _handleDataMap[handle].TotalIteratedTime + dt
		};
		UpdateBaselineIterationInterval(handle, dt);
		LogIterationTiming(handle, dt);
		outDeltaTime = dt;
		return true;
	}

	public TimeSpan GetTimeUntilNextIteration(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return GetWaitTimeUntilNextFrameStart(handle);
	}
	public TimeSpan GetTotalIteratedTime(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _handleDataMap[handle].TotalIteratedTime;
	}
	public void SetTotalIteratedTime(ResourceHandle<ApplicationLoop> handle, TimeSpan newValue) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_handleDataMap[handle] = _handleDataMap[handle] with { TotalIteratedTime = newValue };
	}
	public void SetTargetIterationInterval(ResourceHandle<ApplicationLoop> handle, TimeSpan newValue) {
		ThrowIfThisOrHandleIsDisposed(handle);
		if (newValue < TimeSpan.Zero) {
			throw new ArgumentOutOfRangeException(nameof(newValue), newValue, "Target iteration interval must be positive or zero (use zero for no cap).");
		}
		_handleDataMap[handle] = _handleDataMap[handle] with { FrameInterval = newValue };
	}

	public float? GetTargetPerFrameAsyncCooperativeTaskTimeFraction(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _handleDataMap[handle].CooperativeTaskTimeFraction;
	}

	public void SetTargetPerFrameAsyncCooperativeTaskTimeFraction(ResourceHandle<ApplicationLoop> handle, float? newValue) {
		ThrowIfThisOrHandleIsDisposed(handle);
		if (newValue is { } v && !v.IsNonNegativeAndFinite()) {
			throw new ArgumentOutOfRangeException(nameof(newValue), newValue, "Must be a finite, non-negative value (use null for no limit).");
		}
		_handleDataMap[handle] = _handleDataMap[handle] with { CooperativeTaskTimeFraction = newValue };
	}

	public TimeSpan GetTargetIterationInterval(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _handleDataMap[handle].FrameInterval;
	}
	
	void LogIterationTiming(ResourceHandle<ApplicationLoop> handle, TimeSpan deltaTime) {
		var curBufferData = _iterationTimingsMap[handle];
		var iterationSlotIncremented = curBufferData.PreviousIterationSlot + 1;
		curBufferData = curBufferData with { PreviousIterationSlot = iterationSlotIncremented & _iterationTimingBufferMask };
		curBufferData = curBufferData with { TimingBufferIsFilled = curBufferData.TimingBufferIsFilled || curBufferData.PreviousIterationSlot < iterationSlotIncremented };
		curBufferData.TimingBuffer.Span[curBufferData.PreviousIterationSlot] = deltaTime;
		_iterationTimingsMap[handle] = curBufferData;
	}
	
	static float ConvertTimeSpanToFpsValue(TimeSpan ts) {
		var result = 1f / ts.AsDeltaTime();
		return result.IsPositiveAndFinite() ? result : 0f;
	}

	public float GetFramesPerSecondLatest(ResourceHandle<ApplicationLoop> handle) => ConvertTimeSpanToFpsValue(GetFrameTimeLatest(handle));
	public float GetFramesPerSecondRecentAverage(ResourceHandle<ApplicationLoop> handle) => ConvertTimeSpanToFpsValue(GetFrameTimeRecentAverage(handle));
	public float GetFramesPerSecondRecentMin(ResourceHandle<ApplicationLoop> handle) => ConvertTimeSpanToFpsValue(GetFrameTimeRecentMax(handle));
	public float GetFramesPerSecondRecentMax(ResourceHandle<ApplicationLoop> handle) => ConvertTimeSpanToFpsValue(GetFrameTimeRecentMin(handle));

	public TimeSpan GetFrameTimeLatest(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var timingBufferData = _iterationTimingsMap[handle];
		if (timingBufferData.PreviousIterationSlot < 0) return TimeSpan.Zero;
		return timingBufferData.TimingBuffer.Span[timingBufferData.PreviousIterationSlot];
	}
	public TimeSpan GetFrameTimeRecentAverage(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var timingBufferData = _iterationTimingsMap[handle];
		if (timingBufferData.NumSlotsWritten == 0) return TimeSpan.Zero;
		var sum = TimeSpan.Zero;
		for (var i = 0; i < timingBufferData.NumSlotsWritten; ++i) {
			sum += timingBufferData.TimingBuffer.Span[i];
		}
		return TimeSpan.FromTicks(sum.Ticks / timingBufferData.NumSlotsWritten);
	}
	public TimeSpan GetFrameTimeRecentMin(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var timingBufferData = _iterationTimingsMap[handle];
		if (timingBufferData.NumSlotsWritten == 0) return TimeSpan.Zero;
		var lowestValue = TimeSpan.MaxValue;
		for (var i = 0; i < timingBufferData.NumSlotsWritten; ++i) {
			var val = timingBufferData.TimingBuffer.Span[i];
			if (val < lowestValue) lowestValue = val;
		}
		return lowestValue;
	}
	public TimeSpan GetFrameTimeRecentMax(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		var timingBufferData = _iterationTimingsMap[handle];
		var highestValue = TimeSpan.Zero;
		for (var i = 0; i < timingBufferData.NumSlotsWritten; ++i) {
			var val = timingBufferData.TimingBuffer.Span[i];
			if (val > highestValue) highestValue = val;
		}
		return highestValue;
	}

	public string GetNameAsNewStringObject(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return new String(_globals.GetResourceName(handle.Ident, DefaultLoopName));
	}
	public int GetNameLength(ResourceHandle<ApplicationLoop> handle) {
		ThrowIfThisOrHandleIsDisposed(handle);
		return _globals.GetResourceName(handle.Ident, DefaultLoopName).Length;
	}
	public void CopyName(ResourceHandle<ApplicationLoop> handle, Span<char> destinationBuffer) {
		ThrowIfThisOrHandleIsDisposed(handle);
		_globals.CopyResourceName(handle.Ident, DefaultLoopName, destinationBuffer);
	}

	public override string ToString() => _isDisposed ? "TinyFFR Local Application Loop Builder [Disposed]" : "TinyFFR Local Application Loop Builder";

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	ApplicationLoop HandleToInstance(ResourceHandle<ApplicationLoop> h) => new(h, this);
	
	#region Resource Directory
	public unsafe IndirectEnumerable<object, ApplicationLoop> AllActiveInstances {
		get {
			static LocalApplicationLoopBuilder CastSelf(object self) => self as LocalApplicationLoopBuilder ?? throw new InvalidOperationException($"Enumeration invoked on {self?.GetType().Name}.");
			static int GetCount(object self) => CastSelf(self)._handleDataMap.Count;
			static int GetVersion(object self) => CastSelf(self)._handleDataMap.Version;
			static ApplicationLoop GetItem(object self, int index) => CastSelf(self).HandleToInstance(CastSelf(self)._handleDataMap.GetPairAtIndex(index).Key);
			
			ThrowIfThisIsDisposed();
			return new(
				this,
				GetVersion(this),
				&GetCount,
				&GetVersion,
				&GetItem
			);
		}
	}
	public bool ResourceNameMatchIsMatching(ApplicationLoop resource, ReadOnlySpan<char> name, bool allowPartialMatch, StringComparison comparisonType) {
		var handle = resource.GetHandleWithoutDisposeCheck();
		ThrowIfThisOrHandleIsDisposed(handle);
		return allowPartialMatch
			? _globals.GetResourceName(handle.Ident, DefaultLoopName).Contains(name, comparisonType)
			: _globals.GetResourceName(handle.Ident, DefaultLoopName).Equals(name, comparisonType);
	}
	#endregion

	#region Disposal
	public void Dispose(ResourceHandle<ApplicationLoop> handle) => Dispose(handle, removeFromMaps: true);
	void Dispose(ResourceHandle<ApplicationLoop> handle, bool removeFromMaps) {
		if (IsDisposed(handle)) return;
		_globals.DependencyTracker.ThrowForPrematureDisposalIfTargetHasDependents(HandleToInstance(handle));
		_globals.DisposeResourceNameIfExists(handle.Ident);
		_iterationTimingsMap[handle].TimingBuffer.Dispose();
		if (!removeFromMaps) return;
		_handleDataMap.Remove(handle);
		_iterationTimingsMap.Remove(handle);
	}
	public bool IsDisposed(ResourceHandle<ApplicationLoop> handle) {
		return _isDisposed || !_handleDataMap.ContainsKey(handle);
	}

	public void Dispose() {
		if (_isDisposed) return;
		try {
			foreach (var kvp in _handleDataMap) Dispose(kvp.Key, removeFromMaps: false);
			_handleDataMap.Dispose();
			_iterationTimingsMap.Dispose();
			if (_latestInputRetriever != null) LocalInputManager.DecrementRefCount();
		}
		finally {
			_isDisposed = true;
		}
	}

	void ThrowIfThisOrHandleIsDisposed(ResourceHandle<ApplicationLoop> handle) => ObjectDisposedException.ThrowIf(IsDisposed(handle), typeof(ApplicationLoop));
	void ThrowIfThisIsDisposed() => ObjectDisposedException.ThrowIf(_isDisposed, this);
	#endregion
}