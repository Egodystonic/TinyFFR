// Created on 2024-01-18 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using System;
using System.Diagnostics.CodeAnalysis;
using System.Security;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.Resources.Memory;

namespace Egodystonic.TinyFFR.Environment.Input.Local;

[SuppressUnmanagedCodeSecurity]
static unsafe class LocalInputManager {
	static LocalLatestInputRetriever? _liveInstance = null;
	static int _instanceRefCount = 0;

	public static LocalLatestInputRetriever IncrementRefCountAndGetRetriever() {
		_instanceRefCount++;
		if (_liveInstance != null) return _liveInstance;

		SetEventPollDelegates(
			(void*) (delegate* unmanaged<int*, InteropBool>) &FilterAndTranslateKeycode,
			(void*) (delegate* unmanaged<KeyboardOrMouseKeyEvent*>) &ResizeCurrentPollInstanceKbmEventBuffer,
			(void*) (delegate* unmanaged<RawLocalGameControllerButtonEvent*>) &ResizeCurrentPollInstanceControllerEventBuffer,
			(void*) (delegate* unmanaged<MouseClickEvent*>) &ResizeCurrentPollInstanceClickEventBuffer,
			(void*) (delegate* unmanaged<byte*>) &ResizeCurrentPollInstanceTextInputBuffer,
			(void*) (delegate* unmanaged<UIntPtr, byte*, int, void>) &HandlePotentialNewController
		).ThrowIfFailure();

		_liveInstance = new LocalLatestInputRetriever();
		_liveInstance.GetEventBufferPointers(
			out var kbmEventBufferPtr,
			out var kbmEventBufferLen,
			out var controllerEventBufferPtr,
			out var controllerEventBufferLen,
			out var clickEventBufferPtr,
			out var clickEventBufferLen,
			out var textInputBufferPtr,
			out var textInputBufferLen
		);

		SetEventPollBufferPointers(
			kbmEventBufferPtr,
			kbmEventBufferLen,
			controllerEventBufferPtr,
			controllerEventBufferLen,
			clickEventBufferPtr,
			clickEventBufferLen,
			textInputBufferPtr,
			textInputBufferLen
		);

		_liveInstance.GetWindowEventBufferPointer(out var windowEventBufferPtr, out var windowEventBufferLen);
		SetWindowEventPollBuffer(windowEventBufferPtr, windowEventBufferLen, (void*) (delegate* unmanaged<RawLocalWindowEvent*>) &ResizeCurrentPollInstanceWindowEventBuffer).ThrowIfFailure();

		_liveInstance.Initialize();
		return _liveInstance;
	}

	public static void DecrementRefCount() {
		_instanceRefCount--;
		if (_instanceRefCount < 0) throw new InvalidOperationException("Erroneous live instance ref count decrement in input manager.");
		else if (_instanceRefCount == 0) {
			_liveInstance!.Dispose();
			_liveInstance = null;
		}
	}

	#region Native Methods
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "set_event_poll_delegates")]
	static extern InteropResult SetEventPollDelegates(
		void* filterTranslateKeycapValueDelegate,
		void* doubleKbmEventBufferDelegate,
		void* doubleControllerEventBufferDelegate,
		void* doubleClickEventBufferDelegate,
		void* doubleTextInputBufferDelegate,
		void* handleNewControllerDelegate
	);
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "set_event_poll_buffer_pointers")]
	static extern InteropResult SetEventPollBufferPointers(
		KeyboardOrMouseKeyEvent* kbmEventBufferPtr,
		int kbmEventBufferLen,
		RawLocalGameControllerButtonEvent* controllerEventBufferPtr,
		int controllerEventBufferLen,
		MouseClickEvent* clickEventBufferPtr,
		int clickEventBufferLen,
		byte* textInputBufferPtr,
		int textInputBufferLen
	);
	
	[DllImport(LocalNativeUtils.NativeLibName, EntryPoint = "set_window_event_poll_buffer")]
	static extern InteropResult SetWindowEventPollBuffer(
		RawLocalWindowEvent* windowEventBufferPtr,
		int windowEventBufferLen,
		void* doubleWindowEventBufferDelegate
	);

	[UnmanagedCallersOnly]
	static RawLocalWindowEvent* ResizeCurrentPollInstanceWindowEventBuffer() {
		ThrowIfNoLiveInstance();
		return _liveInstance.DoubleWindowEventBufferSize();
	}
	[UnmanagedCallersOnly]
	static KeyboardOrMouseKeyEvent* ResizeCurrentPollInstanceKbmEventBuffer() {
		ThrowIfNoLiveInstance();
		return _liveInstance.DoubleKbmEventBufferSize();
	}
	[UnmanagedCallersOnly]
	static RawLocalGameControllerButtonEvent* ResizeCurrentPollInstanceControllerEventBuffer() {
		ThrowIfNoLiveInstance();
		return _liveInstance.DoubleControllerEventBufferSize();
	}
	[UnmanagedCallersOnly]
	static MouseClickEvent* ResizeCurrentPollInstanceClickEventBuffer() {
		ThrowIfNoLiveInstance();
		return _liveInstance.DoubleClickEventBufferSize();
	}
	[UnmanagedCallersOnly]
	static byte* ResizeCurrentPollInstanceTextInputBuffer() {
		ThrowIfNoLiveInstance();
		return _liveInstance.DoubleTextInputBufferSize();
	}
	[UnmanagedCallersOnly]
	static InteropBool FilterAndTranslateKeycode(int* keycode) {
		*keycode |= (~*keycode & KeyboardOrMouseKeyExtensions.SdlScancodeToKeycodeBit) >> KeyboardOrMouseKeyExtensions.CharBasedValueBitDistanceToScancodeBit;
		return Enum.IsDefined((KeyboardOrMouseKey) (*keycode));
	}

	[UnmanagedCallersOnly]
	static void HandlePotentialNewController(UIntPtr handle, byte* utf8NamePtr, int utf8NameLen) {
		ThrowIfNoLiveInstance();
		_liveInstance.HandlePotentialNewController(handle, utf8NamePtr, utf8NameLen);
	}
	#endregion

	[MemberNotNull(nameof(_liveInstance))]
	static void ThrowIfNoLiveInstance() {
		if (_liveInstance == null) throw new InvalidOperationException("No live instance registered in input manager.");
	}
}