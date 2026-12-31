// Created on 2024-01-18 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System;
using System.Text;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.Rendering.Local;
using Egodystonic.TinyFFR.Resources.Memory;
using Microsoft.Extensions.Logging;

namespace Egodystonic.TinyFFR.Factory.Local;

readonly unsafe record struct TemporaryLoadSpaceBuffer(nuint BufferIdentity, UIntPtr DataPtr, int DataLengthBytes) {
	public Span<T> AsSpan<T>() where T : unmanaged => MemoryMarshal.Cast<byte, T>(new Span<byte>((void*) DataPtr, DataLengthBytes));
}

static unsafe class LocalNativeUtils {
	readonly struct ActiveBufferData {
		public readonly ILocalGpuHoldingBufferAllocator Allocator;
		public readonly FixedByteSlabPool.SlabRental Rental;
		public readonly delegate* managed<nuint, Span<byte>, void> OptionalReadbackFunc;

		public ActiveBufferData(ILocalGpuHoldingBufferAllocator allocator, FixedByteSlabPool.SlabRental rental, delegate*<nuint, Span<byte>, void> optionalReadbackFunc) {
			Allocator = allocator;
			Rental = rental;
			OptionalReadbackFunc = optionalReadbackFunc;
		}
	}
	static readonly ArrayPoolBackedMap<nuint, ActiveBufferData> _activeTemporaryBuffers = new();

	public const string NativeLibName = "TinyFFR.Native";
	public const long MaxEstimatedCommandSizeBytesPerOperation = 1024L;
	static bool _nativeLibInitialized = false;
	static bool _sdlInitialized = false;
	static nuint _nextTemporaryBufferId = 0;
	static int _bufferDeallocationDepth = 0;
	static long _queuedCommandFlushThresholdBytes = Int64.MaxValue;

	public static long EstimatedQueuedCommandSizeBytes { get; private set; }

	[DllImport(NativeLibName, EntryPoint = "get_err_buffer")]
	static extern byte* GetErrorBuffer();

	[DllImport(NativeLibName, EntryPoint = "get_err_buffer_length")]
	static extern int GetErrorBufferLength();

	[DllImport(NativeLibName, EntryPoint = "inject_fake_error")]
	public static extern InteropResult InjectFakeError(byte* utf8Message);

	[DllImport(NativeLibName, EntryPoint = "inject_fake_filament_panic")]
	public static extern InteropResult InjectFakeFilamentPanic(byte* utf8Message);

	public static string GetLastError() {
		var bufferLength = GetErrorBufferLength();
		var asSpan = new ReadOnlySpan<byte>(GetErrorBuffer(), bufferLength);
		var firstZero = asSpan.IndexOf((byte) 0);
		return Encoding.UTF8.GetString(asSpan[..(firstZero >= 0 ? firstZero : bufferLength)]);
	}

	[DllImport(NativeLibName, EntryPoint = "exec_once_only_init_sdl")]
	static extern InteropResult ExecOnceOnlyInitSdl();

	public static void InitializeNativeLibIfNecessary(bool headlessMode) {
		if (!_nativeLibInitialized) {
			var expectedPointerSize = OperatingSystem.IsBrowser() ? 4 : 8;
			if (UIntPtr.Size != expectedPointerSize) {
				throw new InvalidOperationException($"Factory construction failed: " +
													$"Expected a platform with a pointer size of {expectedPointerSize * 4}-bit, " +
													$"instead found one with a pointer size of {UIntPtr.Size * 4}-bit.");
			}

			// This curious invocation tells the NVIDIA drivers (if they exist) to force this application to run
			// on the dedicated GPU in systems where that isn't always the default (e.g. gaming laptops).
			// We don't actually need the loaded library handle, and if the load attempt fails 
			// we can just ignore the failure as it means this system probably isn't an NVIDIA one.
			_ = NativeLibrary.TryLoad("nvapi64.dll", out _);

			SetLogNotifyDelegate((void*) (delegate* unmanaged<byte*, int, void>) &HandleLogMessage);
			SetBufferDeallocationDelegate((void*) (delegate* unmanaged<nuint, void>) &DeallocateRentedBufferFromNativeCaller).ThrowIfFailure();
			_nativeLibInitialized = true;
		}

		if (headlessMode || _sdlInitialized) return;
		ExecOnceOnlyInitSdl().ThrowIfFailure();
		_sdlInitialized = true;
	}

	[DllImport(NativeLibName, EntryPoint = "set_buffer_deallocation_delegate")]
	static extern InteropResult SetBufferDeallocationDelegate(
		void* bufferDeallocDelegate
	);

	[DllImport(NativeLibName, EntryPoint = "set_log_notify_delegate")]
	static extern InteropResult SetLogNotifyDelegate(
		void* logNotifyDelegate
	);

	[DllImport(NativeLibName, EntryPoint = "flush_pending_uploads")]
	static extern InteropResult FlushPendingUploads(InteropBool waitForCompletion);

	public static void EnableQueuedCommandFlushing(long guaranteedCommandBufferSizeBytes) {
		_queuedCommandFlushThresholdBytes = guaranteedCommandBufferSizeBytes / 2L;
		EstimatedQueuedCommandSizeBytes = 0L;
	}

	public static void DisableQueuedCommandFlushing() {
		_queuedCommandFlushThresholdBytes = Int64.MaxValue;
		EstimatedQueuedCommandSizeBytes = 0L;
	}

	public static void PrepareToQueueCommands() {
		if (EstimatedQueuedCommandSizeBytes >= _queuedCommandFlushThresholdBytes && _bufferDeallocationDepth == 0) FlushQueuedCommands(false);
		EstimatedQueuedCommandSizeBytes += MaxEstimatedCommandSizeBytesPerOperation;
	}

	public static void RecordQueuedCommandPayload(int payloadSizeBytes) => EstimatedQueuedCommandSizeBytes += payloadSizeBytes;

	static void FlushQueuedCommands(bool waitForCompletion) {
		EstimatedQueuedCommandSizeBytes = 0L;
		FlushPendingUploads(waitForCompletion).ThrowIfFailure();
	}

	[UnmanagedCallersOnly]
	static void DeallocateRentedBufferFromNativeCaller(nuint bufferId) => DeallocateRentedBuffer(bufferId);

	public static void DeallocateRentedBuffer(nuint bufferId) {
		if (!_activeTemporaryBuffers.Remove(bufferId, out var tuple)) {
			throw new InvalidOperationException($"Buffer '{bufferId}' has already been deallocated.");
		}
		++_bufferDeallocationDepth;
		try {
			if (tuple.OptionalReadbackFunc != null) tuple.OptionalReadbackFunc(bufferId, tuple.Rental.AsByteSpan);
		}
		finally {
			--_bufferDeallocationDepth;
		}
		var allocator = tuple.Allocator;
		allocator.GpuHoldingBufferPool.Return(tuple.Rental);
		if (allocator.IsDisposed) DisposeTemporaryCpuBufferPoolIfSafe(allocator);
	}

	static void ReleaseCompletedUploadsIfOverBudget(ILocalGpuHoldingBufferAllocator allocator, int sizeBytes, bool permitStalling) {
		var pool = allocator.GpuHoldingBufferPool;
		if (pool.CurrentlyLeasedTotalBytes + sizeBytes <= allocator.GpuHoldingBufferFlushThresholdBytes) return;
		FlushQueuedCommands(false);
		
		var shouldStall = permitStalling 
					&& !LocalFrameSynchronizationManager.IsInMultiRenderFrameScope
					&& pool.CurrentlyLeasedTotalBytes + sizeBytes > Int64.Max(allocator.GpuHoldingBufferStallThresholdBytes, 2L * sizeBytes);
		if (shouldStall) FlushQueuedCommands(true);
	}

	[UnmanagedCallersOnly]
	static void HandleLogMessage(byte* message, int level) {
		const int NativeLogLevelInfo = 0;
		const int NativeLogLevelWarning = 1;
		const int NativeLogLevelError = 2;
		const int NativeLogLevelDebug = 3;
		const int NativeLogLevelVerbose = 4;
		
		if (message == null) return;

#pragma warning disable CA1031 // Warning against general catch clause - necessary to stop user logging provider causing an exception here because the UnmanagedCallersOnly attribute means the whole app will tear down without much explanation
		try {
			var logLevel = level switch {
				NativeLogLevelVerbose => LogLevel.Trace,
				NativeLogLevelDebug => LogLevel.Debug,
				NativeLogLevelWarning => LogLevel.Warning,
				NativeLogLevelError => LogLevel.Error,
				NativeLogLevelInfo => LogLevel.Information,
				_ => LogLevel.Warning
			};
			if (!Log.IsEnabled(logLevel)) return;

			var trimmedUtf8Span = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(message);
			while (trimmedUtf8Span.Length > 0 && (trimmedUtf8Span[^1] == (byte) '\n' || trimmedUtf8Span[^1] == (byte) '\r')) trimmedUtf8Span = trimmedUtf8Span[..^1];
			Log.EmitMessage(logLevel, Encoding.UTF8.GetString(trimmedUtf8Span));
		}
		// ReSharper disable once EmptyGeneralCatchClause
		catch { }
#pragma warning restore CA1031
	}

	public static void DisposeTemporaryCpuBufferPoolIfSafe(ILocalGpuHoldingBufferAllocator allocator) {
		foreach (var kvp in _activeTemporaryBuffers) {
			if (ReferenceEquals(kvp.Value.Allocator, allocator)) return;
		}

		allocator.GpuHoldingBufferPool.Dispose();
	}

	public static TemporaryLoadSpaceBuffer CreateGpuHoldingBufferAndCopyData<T>(ILocalGpuHoldingBufferAllocator allocator, ReadOnlySpan<T> data) where T : unmanaged {
		var buffer = CreateGpuHoldingBuffer<T>(allocator, data.Length);
		data.CopyTo(buffer.AsSpan<T>());
		return buffer;
	}

	public static TemporaryLoadSpaceBuffer CreateGpuHoldingBuffer<T>(ILocalGpuHoldingBufferAllocator allocator, int numElements) where T : unmanaged {
		var sizeBytes = sizeof(T) * numElements;
		return CreateGpuHoldingBuffer(allocator, sizeBytes);
	}

	public static TemporaryLoadSpaceBuffer CreateGpuHoldingBuffer(ILocalGpuHoldingBufferAllocator allocator, int sizeBytes) {
		return CreateGpuHoldingBuffer(allocator, sizeBytes, null);
	}

	public static TemporaryLoadSpaceBuffer CreateGpuHoldingBuffer(ILocalGpuHoldingBufferAllocator allocator, int sizeBytes, delegate* managed<nuint, Span<byte>, void> optionalReadbackFunc) {
		ObjectDisposedException.ThrowIf(allocator.IsDisposed, allocator);
		if (optionalReadbackFunc == null) {
			PrepareToQueueCommands();
			if (_bufferDeallocationDepth == 0) ReleaseCompletedUploadsIfOverBudget(allocator, sizeBytes, allocator.PermitStallingOnUpload);
		}
		var bufferId = _nextTemporaryBufferId++;
		var rental = allocator.GpuHoldingBufferPool.Rent(sizeBytes);
		_activeTemporaryBuffers.Add(bufferId, new(allocator, rental, optionalReadbackFunc));
		return new(bufferId, rental.SlotPtr, sizeBytes);
	}
}