// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using static Egodystonic.TinyFFR.IConfigStruct;

namespace Egodystonic.TinyFFR.NoesisGui;

/// <summary>
/// Controls how a <see cref="NoesisScene"/> is created: how its frames reach TinyFFR, which operating system services it manages, and how keyboard input is repeated.
/// </summary>
public readonly ref struct NoesisSceneCreationConfig : IConfigStruct<NoesisSceneCreationConfig> {
	/// <summary>
	/// The default value for <see cref="PreferCpuRenderBuffer"/>: <see langword="false"/>.
	/// </summary>
	public const bool DefaultPreferCpuRenderBuffer = false;
	/// <summary>
	/// The default value for <see cref="ManageCursor"/>: <see langword="true"/>.
	/// </summary>
	public const bool DefaultManageCursor = true;
	/// <summary>
	/// The default value for <see cref="ManageClipboard"/>: <see langword="true"/>.
	/// </summary>
	public const bool DefaultManageClipboard = true;
	/// <summary>
	/// The default value for <see cref="AutoManageTextInputTranscription"/>: <see langword="true"/>.
	/// </summary>
	public const bool DefaultAutoManageTextInputTranscription = true;
	/// <summary>
	/// The default value for <see cref="SynthesizeKeyRepeat"/>: <see langword="true"/>.
	/// </summary>
	public const bool DefaultSynthesizeKeyRepeat = true;
	/// <summary>
	/// The default value for <see cref="KeyRepeatDelay"/>: 450 milliseconds.
	/// </summary>
	public static readonly TimeSpan DefaultKeyRepeatDelay = TimeSpan.FromMilliseconds(450d);
	/// <summary>
	/// The default value for <see cref="KeyRepeatInterval"/>: 33 milliseconds.
	/// </summary>
	public static readonly TimeSpan DefaultKeyRepeatInterval = TimeSpan.FromMilliseconds(33d);

	/// <summary>
	/// Whether to use CPU-copied frames even when GPU-shared frames are available. Defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// CPU-copied frames work everywhere but cost more per changed frame, as each one is read back from the GPU and uploaded again. This can be changed later via
	/// <see cref="NoesisScene.PreferCpuRenderBuffer"/>.
	/// </remarks>
	public bool PreferCpuRenderBuffer { get; init; } = DefaultPreferCpuRenderBuffer;
	/// <summary>
	/// Whether the cursor shape NoesisGUI requests (e.g. an I-beam over a text box) is applied to the render target whilst the cursor is over the interface.
	/// Defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// This replaces any callback set via <c>Noesis.GUI.SetCursorCallback()</c>.
	/// </remarks>
	public bool ManageCursor { get; init; } = DefaultManageCursor;
	/// <summary>
	/// Whether NoesisGUI's copy and paste use the operating system's clipboard (via the input passed to <c>Update</c>). Defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// This replaces any callbacks set via <c>Noesis.GUI.SetClipboardCallbacks()</c>.
	/// </remarks>
	public bool ManageClipboard { get; init; } = DefaultManageClipboard;
	/// <summary>
	/// Whether the interface keeps the application loop's text transcription setting in step with its own text input needs. Defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// NoesisGUI text controls need the characters a user's keystrokes actually produce rather than raw key codes, which is what
	/// <see cref="Egodystonic.TinyFFR.Environment.ApplicationLoop.EnableInputTextTranscription"/> supplies. Whilst this is enabled, the <see cref="NoesisScene.Update(float, Egodystonic.TinyFFR.Environment.ApplicationLoop, Egodystonic.TinyFFR.Rendering.Renderer, bool, bool)"/>
	/// overload switches that setting on whenever a text control has keyboard focus (see <see cref="NoesisScene.WantsTextInput"/>) and off again afterwards.
	/// </para>
	/// <para>
	/// Disable this if something else also manages the loop's transcription setting (e.g. an ImGui scene drawn alongside this one), and set it yourself instead.
	/// </para>
	/// </remarks>
	public bool AutoManageTextInputTranscription { get; init; } = DefaultAutoManageTextInputTranscription;
	/// <summary>
	/// Whether held keys are repeated (e.g. holding backspace deletes repeatedly). Defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// TinyFFR reports each key press once, so the interface repeats held keys itself (except modifier keys, lock keys, and Escape), after <see cref="KeyRepeatDelay"/>
	/// and then every <see cref="KeyRepeatInterval"/>. Repeated characters (e.g. from holding a letter key) come from the operating system's text input regardless of this setting.
	/// </remarks>
	public bool SynthesizeKeyRepeat { get; init; } = DefaultSynthesizeKeyRepeat;
	/// <summary>
	/// How long a key must be held before <see cref="SynthesizeKeyRepeat"/> starts repeating it. Defaults to <see cref="DefaultKeyRepeatDelay"/>. Must not be negative.
	/// </summary>
	public TimeSpan KeyRepeatDelay { get; init; } = DefaultKeyRepeatDelay;
	/// <summary>
	/// How often <see cref="SynthesizeKeyRepeat"/> repeats a held key once it has started. Defaults to <see cref="DefaultKeyRepeatInterval"/>. Must be positive.
	/// </summary>
	public TimeSpan KeyRepeatInterval { get; init; } = DefaultKeyRepeatInterval;
	/// <summary>
	/// The name given to the scene and the resources it creates. Defaults to "Noesis UI" if left empty.
	/// </summary>
	public ReadOnlySpan<char> Name { get; init; }

	/// <summary>
	/// Creates a new config object with all default values set.
	/// </summary>
	public NoesisSceneCreationConfig() { }

	internal void ThrowIfInvalid() {
		if (KeyRepeatDelay < TimeSpan.Zero) {
			throw new ArgumentOutOfRangeException(nameof(KeyRepeatDelay), KeyRepeatDelay, $"{nameof(KeyRepeatDelay)} must not be negative.");
		}
		if (KeyRepeatInterval <= TimeSpan.Zero) {
			throw new ArgumentOutOfRangeException(nameof(KeyRepeatInterval), KeyRepeatInterval, $"{nameof(KeyRepeatInterval)} must be positive.");
		}
	}

	/// <inheritdoc cref="IConfigStruct{TSelf}.GetHeapStorageFormattedLength"/>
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
	/// <inheritdoc cref="IConfigStruct{TSelf}.AllocateAndConvertToHeapStorage"/>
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
	/// <inheritdoc/>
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
	/// <inheritdoc/>
	public static void DisposeAllocatedHeapStorage(ReadOnlySpan<byte> src) { }
}
