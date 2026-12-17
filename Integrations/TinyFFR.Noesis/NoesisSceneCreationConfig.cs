// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using static Egodystonic.TinyFFR.IConfigStruct;

namespace Egodystonic.TinyFFR.NoesisGui;

/// <summary>
/// Controls how a <see cref="NoesisScene"/> is created.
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
	/// With the loop's default <see cref="Egodystonic.TinyFFR.Environment.ApplicationLoop.InputKeyRepeatMode"/>, this also makes keys held down (such as backspace and
	/// the arrow keys) repeat whilst a text control has focus.
	/// </para>
	/// <para>
	/// Disable this if something else also manages the loop's transcription setting (e.g. an ImGui scene drawn alongside this one), and set it yourself instead.
	/// </para>
	/// </remarks>
	public bool AutoManageTextInputTranscription { get; init; } = DefaultAutoManageTextInputTranscription;
	/// <summary>
	/// The name given to the scene and the resources it creates. Defaults to "Noesis UI" if left empty.
	/// </summary>
	public ReadOnlySpan<char> Name { get; init; }

	/// <summary>
	/// Creates a new config object with all default values set.
	/// </summary>
	public NoesisSceneCreationConfig() { }

	/// <inheritdoc cref="IConfigStruct{TSelf}.GetHeapStorageFormattedLength"/>
	public static int GetHeapStorageFormattedLength(in NoesisSceneCreationConfig src) {
		return SerializationSizeOfBool()
			+ SerializationSizeOfBool()
			+ SerializationSizeOfBool()
			+ SerializationSizeOfBool()
			+ SerializationSizeOfString(src.Name);
	}
	/// <inheritdoc cref="IConfigStruct{TSelf}.AllocateAndConvertToHeapStorage"/>
	public static void AllocateAndConvertToHeapStorage(Span<byte> dest, in NoesisSceneCreationConfig src) {
		SerializationWriteBool(ref dest, src.PreferCpuRenderBuffer);
		SerializationWriteBool(ref dest, src.ManageCursor);
		SerializationWriteBool(ref dest, src.ManageClipboard);
		SerializationWriteBool(ref dest, src.AutoManageTextInputTranscription);
		SerializationWriteString(ref dest, src.Name);
	}
	/// <inheritdoc/>
	public static NoesisSceneCreationConfig ConvertFromAllocatedHeapStorage(ReadOnlySpan<byte> src) {
		var preferCpuRenderBuffer = SerializationReadBool(ref src);
		var manageCursor = SerializationReadBool(ref src);
		var manageClipboard = SerializationReadBool(ref src);
		var autoManageTextInputTranscription = SerializationReadBool(ref src);
		var name = SerializationReadString(ref src);
		return new() {
			PreferCpuRenderBuffer = preferCpuRenderBuffer,
			ManageCursor = manageCursor,
			ManageClipboard = manageClipboard,
			AutoManageTextInputTranscription = autoManageTextInputTranscription,
			Name = name
		};
	}
	/// <inheritdoc/>
	public static void DisposeAllocatedHeapStorage(ReadOnlySpan<byte> src) { }
}
