// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using static Egodystonic.TinyFFR.IConfigStruct;

namespace Egodystonic.TinyFFR.NoesisGui;

public readonly ref struct NoesisSceneCreationConfig : IConfigStruct<NoesisSceneCreationConfig> {
	public const bool DefaultPreferCpuRenderBuffer = false;
	public const bool DefaultManageCursor = true;
	public const bool DefaultManageClipboard = true;
	public const bool DefaultAutoManageTextInputTranscription = true;
	public const bool DefaultSynthesizeKeyRepeat = true;
	public static readonly TimeSpan DefaultKeyRepeatDelay = TimeSpan.FromMilliseconds(450d);
	public static readonly TimeSpan DefaultKeyRepeatInterval = TimeSpan.FromMilliseconds(33d);

	public bool PreferCpuRenderBuffer { get; init; } = DefaultPreferCpuRenderBuffer;
	public bool ManageCursor { get; init; } = DefaultManageCursor;
	public bool ManageClipboard { get; init; } = DefaultManageClipboard;
	public bool AutoManageTextInputTranscription { get; init; } = DefaultAutoManageTextInputTranscription;
	public bool SynthesizeKeyRepeat { get; init; } = DefaultSynthesizeKeyRepeat;
	public TimeSpan KeyRepeatDelay { get; init; } = DefaultKeyRepeatDelay;
	public TimeSpan KeyRepeatInterval { get; init; } = DefaultKeyRepeatInterval;
	public ReadOnlySpan<char> Name { get; init; }

	public NoesisSceneCreationConfig() { }

	internal void ThrowIfInvalid() {
		if (KeyRepeatDelay < TimeSpan.Zero) {
			throw new ArgumentOutOfRangeException(nameof(KeyRepeatDelay), KeyRepeatDelay, $"{nameof(KeyRepeatDelay)} must not be negative.");
		}
		if (KeyRepeatInterval <= TimeSpan.Zero) {
			throw new ArgumentOutOfRangeException(nameof(KeyRepeatInterval), KeyRepeatInterval, $"{nameof(KeyRepeatInterval)} must be positive.");
		}
	}

	public static int GetHeapStorageFormattedLength(in NoesisSceneCreationConfig src) {
		return SerializationSizeOfBool()
			+ SerializationSizeOfBool()
			+ SerializationSizeOfBool()
			+ SerializationSizeOfBool()
			+ SerializationSizeOfBool()
			+ SerializationSizeOfLong()
			+ SerializationSizeOfLong()
			+ SerializationSizeOfString(src.Name);
	}
	public static void AllocateAndConvertToHeapStorage(Span<byte> dest, in NoesisSceneCreationConfig src) {
		SerializationWriteBool(ref dest, src.PreferCpuRenderBuffer);
		SerializationWriteBool(ref dest, src.ManageCursor);
		SerializationWriteBool(ref dest, src.ManageClipboard);
		SerializationWriteBool(ref dest, src.AutoManageTextInputTranscription);
		SerializationWriteBool(ref dest, src.SynthesizeKeyRepeat);
		SerializationWriteLong(ref dest, src.KeyRepeatDelay.Ticks);
		SerializationWriteLong(ref dest, src.KeyRepeatInterval.Ticks);
		SerializationWriteString(ref dest, src.Name);
	}
	public static NoesisSceneCreationConfig ConvertFromAllocatedHeapStorage(ReadOnlySpan<byte> src) {
		var preferCpuRenderBuffer = SerializationReadBool(ref src);
		var manageCursor = SerializationReadBool(ref src);
		var manageClipboard = SerializationReadBool(ref src);
		var autoManageTextInputTranscription = SerializationReadBool(ref src);
		var synthesizeKeyRepeat = SerializationReadBool(ref src);
		var keyRepeatDelay = TimeSpan.FromTicks(SerializationReadLong(ref src));
		var keyRepeatInterval = TimeSpan.FromTicks(SerializationReadLong(ref src));
		var name = SerializationReadString(ref src);
		return new() {
			PreferCpuRenderBuffer = preferCpuRenderBuffer,
			ManageCursor = manageCursor,
			ManageClipboard = manageClipboard,
			AutoManageTextInputTranscription = autoManageTextInputTranscription,
			SynthesizeKeyRepeat = synthesizeKeyRepeat,
			KeyRepeatDelay = keyRepeatDelay,
			KeyRepeatInterval = keyRepeatInterval,
			Name = name
		};
	}
	public static void DisposeAllocatedHeapStorage(ReadOnlySpan<byte> src) { }
}
