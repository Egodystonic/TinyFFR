// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Egodystonic.TinyFFR;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.DearImGui;
using Egodystonic.TinyFFR.Environment.Input;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.NoesisGui;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.World;
using Hexa.NET.ImGui;

namespace TinyFFR.Tests.Integrations.NoesisGui;

static class HeadlessCheck {
	const int Width = 320;
	const int Height = 240;
	const int Tolerance = 4;
	const string XamlNamespaces = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
	const string BandsXaml = $"""
		<Grid {XamlNamespaces}>
			<Grid.RowDefinitions><RowDefinition/><RowDefinition/><RowDefinition/><RowDefinition/></Grid.RowDefinitions>
			<Border Grid.Row="0" Background="#FFFF0000"/>
			<Border Grid.Row="1" Background="#8000FF00"/>
			<Border Grid.Row="3" Background="#FF0000FF"/>
		</Grid>
		""";
	const string ClippedMovingBlockXaml = $"""
		<Grid {XamlNamespaces}>
			<Grid.Clip><EllipseGeometry Center="160,120" RadiusX="170" RadiusY="130"/></Grid.Clip>
			<Border x:Name="Block" Width="150" Height="200" HorizontalAlignment="Left" Background="#FFFF0000"/>
		</Grid>
		""";
	const string OpacityGroupXaml = $"""
		<Grid {XamlNamespaces}>
			<Border Opacity="0.5" Background="#FFFF0000"/>
		</Grid>
		""";
	const string SolidXamlTemplate =$"""<Grid {XamlNamespaces} Background="COLOR"/>""";
	const string TextBoxXaml = $"""
		<Grid {XamlNamespaces}>
			<TextBox x:Name="Box" Width="200" Height="30">
				<TextBox.Template>
					<ControlTemplate TargetType="TextBox">
						<Border Background="#FF202020"><ScrollViewer x:Name="PART_ContentHost"/></Border>
					</ControlTemplate>
				</TextBox.Template>
			</TextBox>
		</Grid>
		""";
	const string RightHalfRedXaml = $"""
		<Grid {XamlNamespaces}>
			<Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition/></Grid.ColumnDefinitions>
			<Border Grid.Column="1" Background="#FFFF0000"/>
		</Grid>
		""";
	const string LeftPanelTextBoxXaml = $"""
		<Grid {XamlNamespaces}>
			<Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition/></Grid.ColumnDefinitions>
			<Border Grid.Column="0" Background="#FF303030">
				<TextBox x:Name="Box" Width="120" Height="30">
					<TextBox.Template>
						<ControlTemplate TargetType="TextBox">
							<Border Background="#FF202020"><ScrollViewer x:Name="PART_ContentHost"/></Border>
						</ControlTemplate>
					</TextBox.Template>
				</TextBox>
			</Border>
		</Grid>
		""";
	const string SlidingBlockXaml = $"""
		<Grid {XamlNamespaces}>
			<Border x:Name="Block" Width="80" Height="80" HorizontalAlignment="Left" VerticalAlignment="Top" Background="#FFFF0000">
				<Border.RenderTransform><TranslateTransform/></Border.RenderTransform>
				<Border.Triggers>
					<EventTrigger RoutedEvent="FrameworkElement.Loaded">
						<BeginStoryboard>
							<Storyboard RepeatBehavior="Forever">
								<DoubleAnimation Storyboard.TargetName="Block" Storyboard.TargetProperty="(UIElement.RenderTransform).(TranslateTransform.X)" From="0" To="240" Duration="0:0:1"/>
							</Storyboard>
						</BeginStoryboard>
					</EventTrigger>
				</Border.Triggers>
			</Border>
		</Grid>
		""";
	const string ThemedButtonXaml = $$$"""
		<Grid {{{XamlNamespaces}}}>
			<Grid.Resources>
				<Style TargetType="Button" BasedOn="{StaticResource {x:Type Button}}"><Setter Property="Margin" Value="20"/></Style>
			</Grid.Resources>
			<Button x:Name="Button" Focusable="False"/>
		</Grid>
		""";
	static readonly TexelRgba32 Red = new(255, 0, 0, 255);
	static readonly TexelRgba32 TranslucentGreen = new(0, 128, 0, 128);
	static readonly TexelRgba32 Transparent = new(0, 0, 0, 0);
	static readonly TexelRgba32 Blue = new(0, 0, 255, 255);
	static readonly TexelRgba32 Magenta = new(255, 0, 255, 255);
	static int _failures;

	public static int Run() {
		Console.WriteLine("NoesisGUI headless check");
		Console.WriteLine($"  Platform: {System.Runtime.InteropServices.RuntimeInformation.OSDescription} / {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}; licensed: {NoesisTestSetup.IsLicensed}");
		using (var factory = new LocalTinyFfrFactory(factoryConfig: new LocalTinyFfrFactoryConfig { HeadlessMode = true })) {
			foreach (var preferCpu in new[] { false, true }) {
				var path = preferCpu ? "CPU-copied" : "GPU-shared";
				Run($"{path}: bands and orientation", () => CheckBands(factory, preferCpu));
				Run($"{path}: premultiplied blending over a scene", () => CheckBlending(factory, preferCpu));
				Run($"{path}: resize recreates the surface", () => CheckResize(factory, preferCpu));
				Run($"{path}: sub-area", () => CheckSubArea(factory, preferCpu));
				Run($"{path}: changing content leaves no residue of earlier frames", () => CheckNoResidue(factory, preferCpu));
				Run($"{path}: opacity groups", () => CheckOpacityGroup(factory, preferCpu));
			}
			Run("toggling PreferCpuRenderBuffer at runtime", () => CheckToggle(factory));
			Run("an OpenGL error left pending by other code does not fail frame target creation", () => CheckPendingGlError(factory));
			Run("two simultaneous scenes", () => CheckTwoScenes(factory));
			Run("text input focus tracking", () => CheckTextInputFocus(factory));
			Run("key repeat events reach a focused TextBox", () => CheckKeyRepeat(factory));
			Run("repeated create/dispose", () => CheckLifecycle(factory));
			Run("ImGui composited beneath Noesis", () => CheckImGuiBeneathNoesis(factory));
			Run("input arbitration and shared clipboard with ImGui beneath Noesis", () => CheckInputArbitration(factory));
			Run("steady-state frames allocate no managed memory", () => CheckSteadyStateAllocation(factory));
			Run("NoesisTheme variants load and can be switched at runtime", () => CheckThemes(factory));
			Run("weapon item card shown in-world", () => CheckWeaponCard(factory));
		}
		Console.WriteLine(_failures == 0 ? "NOESIS HEADLESS CHECK: ALL PASSED" : $"NOESIS HEADLESS CHECK: {_failures} FAILURE(S)");
		return _failures == 0 ? 0 : 1;
	}

	static void Run(string name, Action check) {
		Console.WriteLine($"- {name}");
		try {
			check();
		}
		catch (Exception e) {
			Fail(name, $"threw {e.GetType().Name}: {e.Message}");
			Console.WriteLine(e);
		}
	}

	static void Expect(bool condition, string description, string detail = "") {
		Console.WriteLine($"  [{(condition ? "PASS" : "FAIL")}] {description}{(condition || detail.Length == 0 ? "" : " (" + detail + ")")}");
		if (!condition) ++_failures;
	}

	static void Fail(string description, string detail) => Expect(false, description, detail);

	static bool Near(TexelRgba32 a, TexelRgba32 b, int tolerance = Tolerance) {
		return Math.Abs(a.R - b.R) <= tolerance && Math.Abs(a.G - b.G) <= tolerance && Math.Abs(a.B - b.B) <= tolerance && Math.Abs(a.A - b.A) <= tolerance;
	}

	static void ExpectColor(TexelRgba32 expected, TexelRgba32 actual, string description) => Expect(Near(expected, actual), description, $"expected {expected}, got {actual}");

	static TexelRgba32 Sample(TexelRgba32[] topToBottom, XYPair<int> size, float fx, float fy) {
		var x = Math.Clamp((int) (fx * size.X), 0, size.X - 1);
		var y = Math.Clamp((int) (fy * size.Y), 0, size.Y - 1);
		return topToBottom[y * size.X + x];
	}

	static TexelRgba32[] Capture(RenderOutputBuffer buffer, Action renderOnce) {
		TexelRgba32[]? captured = null;
		for (var i = 0; i < 6; ++i) renderOnce();
		buffer.ReadNextFrame((_, texels) => captured = texels.ToArray(), presentFrameTopToBottom: true);
		for (var i = 0; i < 30 && captured == null; ++i) renderOnce();
		return captured ?? throw new InvalidOperationException("No frame was captured.");
	}

	sealed class OverlayRig : IDisposable {
		public global::Noesis.View View { get; }
		public NoesisScene Noesis { get; }
		public RenderOutputBuffer Buffer { get; }
		public Renderer Renderer { get; }
		public XYPair<int> Size { get; }

		public OverlayRig(LocalTinyFfrFactory factory, string xaml, bool preferCpu, XYPair<int>? size = null, bool manageClipboard = false, bool manageCursor = false) {
			Size = size ?? new(Width, Height);
			View = NoesisTestSetup.CreateView(xaml);
			Noesis = factory.SceneBuilder.CreateNoesisScene(factory, View, new NoesisSceneCreationConfig { PreferCpuRenderBuffer = preferCpu, ManageCursor = manageCursor, ManageClipboard = manageClipboard });
			Buffer = factory.RendererBuilder.CreateRenderOutputBuffer(Size);
			Renderer = factory.RendererBuilder.CreateRenderer(Noesis, Buffer);
		}

		public void RenderOnce() {
			Noesis.Update(1f / 60f, Renderer);
			Renderer.Render();
		}

		public TexelRgba32[] Capture() => HeadlessCheck.Capture(Buffer, RenderOnce);

		public void Dispose() {
			Renderer.Dispose();
			Noesis.Dispose();
			Buffer.Dispose();
		}
	}

	static void ExpectPath(NoesisScene scene, bool preferCpu) {
		if (preferCpu) Expect(!scene.IsUsingGpuSharedFrames, "uses CPU-copied frames when requested");
		else Expect(scene.IsUsingGpuSharedFrames, "uses GPU-shared frames", scene.GpuSharedFramesUnavailableReason ?? "no reason given");
	}

	static void ExpectBands(TexelRgba32[] pixels, XYPair<int> size, string prefix, float xFraction = 0.5f) {
		ExpectColor(Red, Sample(pixels, size, xFraction, 0.125f), $"{prefix}top band is opaque red");
		ExpectColor(TranslucentGreen, Sample(pixels, size, xFraction, 0.375f), $"{prefix}second band is premultiplied translucent green");
		ExpectColor(Transparent, Sample(pixels, size, xFraction, 0.625f), $"{prefix}third band is transparent");
		ExpectColor(Blue, Sample(pixels, size, xFraction, 0.875f), $"{prefix}bottom band is opaque blue");
	}

	static void CheckBands(LocalTinyFfrFactory factory, bool preferCpu) {
		using var rig = new OverlayRig(factory, BandsXaml, preferCpu);
		var pixels = rig.Capture();
		ExpectPath(rig.Noesis, preferCpu);
		Expect(rig.Noesis.SurfaceDimensions == rig.Size, "surface matches the target size", rig.Noesis.SurfaceDimensions.ToString());
		ExpectBands(pixels, rig.Size, "");
	}

	static void CheckBlending(LocalTinyFfrFactory factory, bool preferCpu) {
		using var rig = new OverlayRig(factory, BandsXaml, preferCpu);
		using var camera = factory.CameraBuilder.CreateCamera();
		using var scene = factory.SceneBuilder.CreateScene();
		scene.SetBackdrop(new ColorVect(0.5f, 0.5f, 0.5f));
		using var sceneRenderer = factory.RendererBuilder.CreateRenderer(scene, camera, rig.Buffer);
		using var compositor = factory.RendererBuilder.CreateCompositor(rig.Buffer);
		compositor.Add(sceneRenderer, RenderCompositionType.Standard);
		compositor.Add(rig.Renderer, RenderCompositionType.RetainPreviousScenes);
		var pixels = Capture(rig.Buffer, () => {
			rig.Noesis.Update(1f / 60f, rig.Renderer);
			compositor.RenderAll();
		});
		var backdrop = Sample(pixels, rig.Size, 0.5f, 0.625f);
		var blended = Sample(pixels, rig.Size, 0.5f, 0.375f);
		var expected = new TexelRgba32((byte) (backdrop.R / 2), (byte) Math.Min(255, 128 + backdrop.G / 2), (byte) (backdrop.B / 2), 255);
		Expect(backdrop.R > 20 && Math.Abs(backdrop.R - backdrop.B) <= 12 && Math.Abs(backdrop.G - backdrop.B) <= 12 && backdrop.A == 255, "transparent band shows the grey backdrop", backdrop.ToString());
		Expect(Near(expected, blended, 6), "translucent band is blended over the backdrop as premultiplied alpha", $"expected about {expected}, got {blended}");
		ExpectColor(Red, Sample(pixels, rig.Size, 0.5f, 0.125f), "opaque band covers the backdrop");
		compositor.Dispose();
	}

	static void CheckResize(LocalTinyFfrFactory factory, bool preferCpu) {
		using var rig = new OverlayRig(factory, BandsXaml, preferCpu);
		_ = rig.Capture();
		var largeSize = new XYPair<int>(Width * 2, (Height * 3) / 2);
		using (var largeBuffer = factory.RendererBuilder.CreateRenderOutputBuffer(largeSize))
		using (var largeRenderer = factory.RendererBuilder.CreateRenderer(rig.Noesis, largeBuffer)) {
			var largePixels = Capture(largeBuffer, () => {
				rig.Noesis.Update(1f / 60f, largeRenderer);
				largeRenderer.Render();
			});
			Expect(rig.Noesis.SurfaceDimensions == largeSize, "surface follows a larger target", rig.Noesis.SurfaceDimensions.ToString());
			ExpectBands(largePixels, largeSize, "larger target: ");
		}
		var pixels = rig.Capture();
		Expect(rig.Noesis.SurfaceDimensions == rig.Size, "surface follows the target back to its original size", rig.Noesis.SurfaceDimensions.ToString());
		ExpectBands(pixels, rig.Size, "original target again: ");
		ExpectPath(rig.Noesis, preferCpu);
	}

	static void CheckSubArea(LocalTinyFfrFactory factory, bool preferCpu) {
		using var rig = new OverlayRig(factory, BandsXaml, preferCpu);
		rig.Renderer.SetRenderSubAreaPixels(Orientation2D.Right, (0, 0), (Width / 2, Height));
		using var camera = factory.CameraBuilder.CreateCamera();
		using var scene = factory.SceneBuilder.CreateScene();
		scene.SetBackdrop(new ColorVect(0.5f, 0.5f, 0.5f));
		using var sceneRenderer = factory.RendererBuilder.CreateRenderer(scene, camera, rig.Buffer);
		using var compositor = factory.RendererBuilder.CreateCompositor(rig.Buffer);
		compositor.Add(sceneRenderer, RenderCompositionType.Standard);
		compositor.Add(rig.Renderer, RenderCompositionType.RetainPreviousScenes);
		var pixels = Capture(rig.Buffer, () => {
			rig.Noesis.Update(1f / 60f, rig.Renderer);
			compositor.RenderAll();
		});
		Expect(rig.Noesis.SurfaceDimensions == new XYPair<int>(Width / 2, Height), "surface matches the sub-area size", rig.Noesis.SurfaceDimensions.ToString());
		var backdrop = Sample(pixels, rig.Size, 0.5f, 0.625f);
		ExpectColor(backdrop, Sample(pixels, rig.Size, 0.25f, 0.125f), "left half (outside the sub-area) shows only the backdrop");
		ExpectColor(Red, Sample(pixels, rig.Size, 0.75f, 0.125f), "right half top band is red");
		ExpectColor(Blue, Sample(pixels, rig.Size, 0.75f, 0.875f), "right half bottom band is blue");
		ExpectColor(Blue, Sample(pixels, rig.Size, 0.52f, 0.875f), "sub-area's left edge is covered");
		ExpectColor(Blue, Sample(pixels, rig.Size, 0.98f, 0.875f), "sub-area's right edge is covered");
		compositor.Dispose();
	}

	static void CheckNoResidue(LocalTinyFfrFactory factory, bool preferCpu) {
		using var rig = new OverlayRig(factory, ClippedMovingBlockXaml, preferCpu);
		var block = (global::Noesis.FrameworkElement) rig.View.Content.FindName("Block");
		for (var i = 0; i < 8; ++i) {
			block.HorizontalAlignment = i % 2 == 0 ? global::Noesis.HorizontalAlignment.Left : global::Noesis.HorizontalAlignment.Right;
			for (var f = 0; f < 3; ++f) rig.RenderOnce();
		}
		block.HorizontalAlignment = global::Noesis.HorizontalAlignment.Right;
		var pixels = rig.Capture();
		ExpectColor(Red, Sample(pixels, rig.Size, 0.75f, 0.5f), "moved block is drawn in its new place");
		ExpectColor(Transparent, Sample(pixels, rig.Size, 0.25f, 0.5f), "block's old place is fully cleared");
	}

	static void CheckOpacityGroup(LocalTinyFfrFactory factory, bool preferCpu) {
		using var rig = new OverlayRig(factory, OpacityGroupXaml, preferCpu);
		var pixels = rig.Capture();
		ExpectPath(rig.Noesis, preferCpu);
		ExpectColor(new TexelRgba32(128, 0, 0, 128), Sample(pixels, rig.Size, 0.5f, 0.5f), "element with Opacity 0.5 is drawn as premultiplied half-transparent red");
	}

	static void CheckToggle(LocalTinyFfrFactory factory) {
		using var rig = new OverlayRig(factory, BandsXaml, preferCpu: false);
		var gpuAvailable = rig.Capture() is { } first && rig.Noesis.IsUsingGpuSharedFrames;
		rig.Noesis.PreferCpuRenderBuffer = true;
		var cpuPixels = rig.Capture();
		Expect(!rig.Noesis.IsUsingGpuSharedFrames, "switches to CPU-copied frames");
		ExpectBands(cpuPixels, rig.Size, "after switching to CPU: ");
		rig.Noesis.PreferCpuRenderBuffer = false;
		var gpuPixels = rig.Capture();
		Expect(rig.Noesis.IsUsingGpuSharedFrames == gpuAvailable, "switches back to GPU-shared frames where available", rig.Noesis.GpuSharedFramesUnavailableReason ?? "");
		ExpectBands(gpuPixels, rig.Size, "after switching back: ");
	}

	static unsafe void CheckPendingGlError(LocalTinyFfrFactory factory) {
		const uint GlFramebufferTarget = 0x8D40;
		const uint GlInvalidOperation = 0x502;
		const uint NeverGeneratedFramebuffer = 0x7FFFFFF0;
		if (!OperatingSystem.IsLinux()) {
			Console.WriteLine("  [SKIP] only the OpenGL producer has pending errors");
			return;
		}
		var egl = System.Runtime.InteropServices.NativeLibrary.Load("libEGL.so.1");
		var getProcAddress = (delegate* unmanaged<byte*, nint>) System.Runtime.InteropServices.NativeLibrary.GetExport(egl, "eglGetProcAddress");
		delegate* unmanaged<uint, uint, void> bindFramebuffer;
		delegate* unmanaged<uint> getError;
		fixed (byte* name = "glBindFramebuffer\0"u8) bindFramebuffer = (delegate* unmanaged<uint, uint, void>) getProcAddress(name);
		fixed (byte* name = "glGetError\0"u8) getError = (delegate* unmanaged<uint>) getProcAddress(name);

		using var rig = new OverlayRig(factory, BandsXaml, preferCpu: false);
		_ = rig.Capture();
		bindFramebuffer(GlFramebufferTarget, NeverGeneratedFramebuffer);
		var raised = getError();
		Expect(raised == GlInvalidOperation, "binding a never-generated framebuffer raises GL_INVALID_OPERATION", $"got 0x{raised:X}");

		bindFramebuffer(GlFramebufferTarget, NeverGeneratedFramebuffer);
		rig.Noesis.PreferCpuRenderBuffer = true;
		var cpuPixels = rig.Capture();
		Expect(!rig.Noesis.IsUsingGpuSharedFrames, "switches to CPU-copied frames with an error pending");
		ExpectBands(cpuPixels, rig.Size, "CPU-copied: ");

		bindFramebuffer(GlFramebufferTarget, NeverGeneratedFramebuffer);
		rig.Noesis.PreferCpuRenderBuffer = false;
		var gpuPixels = rig.Capture();
		Expect(rig.Noesis.IsUsingGpuSharedFrames, "switches back to GPU-shared frames with an error pending", rig.Noesis.GpuSharedFramesUnavailableReason ?? "");
		ExpectBands(gpuPixels, rig.Size, "GPU-shared: ");
	}

	static void CheckTwoScenes(LocalTinyFfrFactory factory) {
		using var red = new OverlayRig(factory, SolidXamlTemplate.Replace("COLOR", "#FFFF0000"), preferCpu: false);
		using var blue = new OverlayRig(factory, SolidXamlTemplate.Replace("COLOR", "#FF0000FF"), preferCpu: false);
		void RenderBoth() {
			red.RenderOnce();
			blue.RenderOnce();
		}
		var redPixels = Capture(red.Buffer, RenderBoth);
		var bluePixels = Capture(blue.Buffer, RenderBoth);
		ExpectColor(Red, Sample(redPixels, red.Size, 0.5f, 0.5f), "first scene shows its own content");
		ExpectColor(Blue, Sample(bluePixels, blue.Size, 0.5f, 0.5f), "second scene shows its own content");
	}

	static void CheckTextInputFocus(LocalTinyFfrFactory factory) {
		using var rig = new OverlayRig(factory, TextBoxXaml, preferCpu: false);
		rig.RenderOnce();
		Expect(!rig.Noesis.WantsTextInput, "no text input wanted before focusing");
		var box = (global::Noesis.TextBox) rig.View.Content.FindName("Box");
		box.Focus();
		rig.RenderOnce();
		Expect(rig.Noesis.WantsTextInput, "text input wanted while a TextBox has focus");
		rig.View.Content.Keyboard.ClearFocus();
		rig.RenderOnce();
		Expect(!rig.Noesis.WantsTextInput, "text input no longer wanted after focus is cleared");
	}

	static void CheckKeyRepeat(LocalTinyFfrFactory factory) {
		using var rig = new OverlayRig(factory, TextBoxXaml, preferCpu: false);
		var input = new ScriptedInput();
		var box = (global::Noesis.TextBox) rig.View.Content.FindName("Box");
		box.Focus();
		var center = new XYPair<int>(Width / 2, Height / 2);
		void Frame(string text = "", params ReadOnlySpan<KeyboardOrMouseKeyEvent> events) {
			input.Step(center, text, events);
			rig.Noesis.Update(1f / 60f, input, rig.Renderer);
		}

		Frame("abcd");
		Expect(box.Text == "abcd", "typed text reaches the TextBox", $"\"{box.Text}\"");
		Frame("", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.Backspace, keyDown: true));
		Expect(box.Text == "abc", "the initial Backspace press deletes one character", $"\"{box.Text}\"");
		Frame("", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.Backspace, keyDown: true, isRepeat: true), new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.Backspace, keyDown: true, isRepeat: true));
		Expect(box.Text == "a", "each Backspace repeat deletes another character", $"\"{box.Text}\"");
		Frame();
		Expect(box.Text == "a", "a held key with no new repeat events deletes nothing more", $"\"{box.Text}\"");
		Frame("", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.Backspace, keyDown: false));
		Frame("xy");
		Frame("", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.ArrowLeft, keyDown: true));
		Frame("", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.ArrowLeft, keyDown: true, isRepeat: true));
		Frame("", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.ArrowLeft, keyDown: false));
		Expect(box.CaretIndex == 1, "ArrowLeft repeats move the caret", $"caret at {box.CaretIndex} in \"{box.Text}\"");
	}

	static void CheckLifecycle(LocalTinyFfrFactory factory) {
		const int Iterations = 20;
		var fdDirectory = OperatingSystem.IsLinux() ? "/proc/self/fd" : null;
		int CountHandles() {
			GC.Collect();
			GC.WaitForPendingFinalizers();
			return fdDirectory == null ? 0 : Directory.GetFiles(fdDirectory).Length;
		}
		using (var warmUp = new OverlayRig(factory, BandsXaml, preferCpu: false)) _ = warmUp.Capture();
		var before = CountHandles();
		for (var i = 0; i < Iterations; ++i) {
			using var rig = new OverlayRig(factory, BandsXaml, preferCpu: i % 2 == 1);
			for (var f = 0; f < 3; ++f) rig.RenderOnce();
		}
		var after = CountHandles();
		Expect(true, $"{Iterations} create/render/dispose cycles completed");
		if (fdDirectory != null) Expect(after - before <= 4, "no file descriptors leaked", $"{before} before, {after} after");
	}

	static void CheckImGuiBeneathNoesis(LocalTinyFfrFactory factory) {
		using var rig = new OverlayRig(factory, RightHalfRedXaml, preferCpu: false);
		using var imgui = factory.SceneBuilder.CreateImGuiScene(factory);
		using var imguiRenderer = factory.RendererBuilder.CreateRenderer(imgui, rig.Buffer);
		using var compositor = factory.RendererBuilder.CreateCompositor(rig.Buffer);
		compositor.Add(imguiRenderer, RenderCompositionType.Standard);
		compositor.Add(rig.Renderer, RenderCompositionType.RetainPreviousScenes);
		var input = new ScriptedInput();
		var pixels = Capture(rig.Buffer, () => {
			input.Step(new(-1, -1), "");
			rig.Noesis.Update(1f / 60f, input, rig.Renderer);
			imgui.BeginFrame(1f / 60f, input, imguiRenderer, acceptMouseInput: !rig.Noesis.WantsMouseInput);
			ImGui.GetBackgroundDrawList().AddRectFilled(new Vector2(0f, 0f), new Vector2(Width, Height), 0xFFFF00FFu);
			imgui.EndFrame();
			compositor.RenderAll();
		});
		ExpectColor(Red, Sample(pixels, rig.Size, 0.75f, 0.5f), "Noesis content is drawn above ImGui");
		ExpectColor(Magenta, Sample(pixels, rig.Size, 0.25f, 0.5f), "ImGui content shows where Noesis draws nothing");
		compositor.Dispose();
	}

	static void CheckInputArbitration(LocalTinyFfrFactory factory) {
		using var rig = new OverlayRig(factory, LeftPanelTextBoxXaml, preferCpu: false, manageClipboard: true);
		using var imgui = factory.SceneBuilder.CreateImGuiScene(factory);
		using var imguiRenderer = factory.RendererBuilder.CreateRenderer(imgui, rig.Buffer);
		using var compositor = factory.RendererBuilder.CreateCompositor(rig.Buffer);
		compositor.Add(imguiRenderer, RenderCompositionType.Standard);
		compositor.Add(rig.Renderer, RenderCompositionType.RetainPreviousScenes);
		var noesisBox = (global::Noesis.TextBox) rig.View.Content.FindName("Box");
		var input = new ScriptedInput();
		var imguiText = "";
		var imguiFieldCenter = new XYPair<int>(-1, -1);
		bool imguiWantsMouse = false, imguiWantsKeyboard = false, imguiWantsText = false;

		void Frame(XYPair<int> cursor, string text = "", params ReadOnlySpan<KeyboardOrMouseKeyEvent> events) {
			input.Step(cursor, text, events);
			rig.Noesis.Update(1f / 60f, input, rig.Renderer, acceptMouseInput: true, acceptKeyboardInput: !imguiWantsKeyboard);
			imgui.BeginFrame(1f / 60f, input, imguiRenderer, acceptMouseInput: !rig.Noesis.WantsMouseInput, acceptKeyboardInput: !rig.Noesis.WantsTextInput);
			ImGui.SetNextWindowPos(new Vector2(120f, 10f));
			ImGui.SetNextWindowSize(new Vector2(190f, 220f));
			if (ImGui.Begin("Arbitration", ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoTitleBar)) {
				ImGui.SetCursorPosX(60f);
				ImGui.InputText("##field", ref imguiText, 64);
				var min = ImGui.GetItemRectMin();
				var max = ImGui.GetItemRectMax();
				imguiFieldCenter = new((int) ((min.X + max.X) * 0.5f), (int) ((min.Y + max.Y) * 0.5f));
			}
			ImGui.End();
			imgui.EndFrame();
			var io = ImGui.GetIO();
			imguiWantsMouse = io.WantCaptureMouse;
			imguiWantsKeyboard = io.WantCaptureKeyboard;
			imguiWantsText = io.WantTextInput;
			compositor.RenderAll();
		}
		void Idle(XYPair<int> cursor, int frames = 3) {
			for (var i = 0; i < frames; ++i) Frame(cursor);
		}
		void Click(XYPair<int> at) {
			Frame(at);
			Frame(at, "", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.MouseLeft, keyDown: true));
			Frame(at, "", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.MouseLeft, keyDown: false));
			Idle(at);
		}

		var overNoesisPanel = new XYPair<int>(80, 200);
		var overNoesisBox = new XYPair<int>(80, 120);
		var overImGuiWindow = new XYPair<int>(240, 200);
		var overNoesisPanelAboveImGuiWindow = new XYPair<int>(140, 200);
		var overNothing = new XYPair<int>(316, 4);

		Idle(overNothing, 5);
		Idle(overNoesisPanel);
		Expect(rig.Noesis.WantsMouseInput && !imguiWantsMouse, "Noesis takes the mouse over its own UI; ImGui beneath does not", $"Noesis {rig.Noesis.WantsMouseInput}, ImGui {imguiWantsMouse}");
		Idle(overNoesisPanelAboveImGuiWindow);
		Expect(rig.Noesis.WantsMouseInput && !imguiWantsMouse, "Noesis takes the mouse where its UI covers an ImGui window", $"Noesis {rig.Noesis.WantsMouseInput}, ImGui {imguiWantsMouse}");
		Idle(overImGuiWindow);
		Expect(!rig.Noesis.WantsMouseInput && imguiWantsMouse, "ImGui takes the mouse where Noesis has no UI", $"Noesis {rig.Noesis.WantsMouseInput}, ImGui {imguiWantsMouse}");

		Frame(overImGuiWindow, "", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.MouseLeft, keyDown: true));
		Idle(overNoesisPanel);
		Expect(!rig.Noesis.WantsMouseInput && imguiWantsMouse, "a press that began on ImGui stays with ImGui when dragged over Noesis UI", $"Noesis {rig.Noesis.WantsMouseInput}, ImGui {imguiWantsMouse}");
		Frame(overNoesisPanel, "", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.MouseLeft, keyDown: false));
		Idle(overNoesisPanel);
		Expect(rig.Noesis.WantsMouseInput, "Noesis takes the mouse again once that press is released");

		Click(overNoesisBox);
		Expect(rig.Noesis.WantsTextInput && !imguiWantsText, "clicking the Noesis TextBox gives Noesis text focus");
		Frame(overNoesisBox, "ab");
		Idle(overNoesisBox);
		Expect(noesisBox.Text == "ab" && imguiText.Length == 0, "typing goes to the Noesis TextBox only", $"Noesis \"{noesisBox.Text}\", ImGui \"{imguiText}\"");

		Click(imguiFieldCenter);
		Expect(!rig.Noesis.WantsTextInput, "clicking through Noesis on to ImGui clears Noesis's keyboard focus");
		Expect(imguiWantsText, "clicking the ImGui text field gives ImGui text focus");
		Frame(imguiFieldCenter, "cd");
		Idle(imguiFieldCenter);
		Expect(imguiText == "cd" && noesisBox.Text == "ab", "typing goes to the ImGui text field only", $"Noesis \"{noesisBox.Text}\", ImGui \"{imguiText}\"");

		Click(overNoesisBox);
		Expect(!imguiWantsText && rig.Noesis.WantsTextInput, "clicking back on Noesis takes text focus away from ImGui", $"ImGui {imguiWantsText}, Noesis {rig.Noesis.WantsTextInput}");

		Click(overNothing);
		Expect(!rig.Noesis.WantsTextInput && !imguiWantsText, "clicking empty space clears both text focuses", $"Noesis {rig.Noesis.WantsTextInput}, ImGui {imguiWantsText}");

		input.ClipboardText = "from the system";
		Expect(ImGui.GetClipboardTextS() == "from the system", "ImGui reads TinyFFR's clipboard", ImGui.GetClipboardTextS());
		ImGui.SetClipboardText("from imgui");
		Expect(input.ClipboardText == "from imgui", "ImGui writes to TinyFFR's clipboard", input.ClipboardText);

		if (OperatingSystem.IsMacOS()) {
			Console.WriteLine("  [SKIP] keyboard copy/paste uses Cmd rather than Ctrl on macOS");
		}
		else {
			void Chord(XYPair<int> at, KeyboardOrMouseKey key) {
				Frame(at, "", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.LeftControl, keyDown: true));
				Frame(at, "", new KeyboardOrMouseKeyEvent(key, keyDown: true));
				Frame(at, "", new KeyboardOrMouseKeyEvent(key, keyDown: false));
				Frame(at, "", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.LeftControl, keyDown: false));
				Idle(at);
			}

			Click(imguiFieldCenter);
			Chord(imguiFieldCenter, KeyboardOrMouseKey.A);
			Chord(imguiFieldCenter, KeyboardOrMouseKey.C);
			Expect(input.ClipboardText == "cd", "Ctrl+C in ImGui copies to the shared clipboard", input.ClipboardText);
			Click(overNoesisBox);
			noesisBox.SelectAll();
			Chord(overNoesisBox, KeyboardOrMouseKey.V);
			Expect(noesisBox.Text == "cd" && imguiText == "cd", "Ctrl+V in Noesis pastes what ImGui copied, and only in to Noesis", $"Noesis \"{noesisBox.Text}\", ImGui \"{imguiText}\"");

			Frame(overNoesisBox, "xy");
			Idle(overNoesisBox);
			noesisBox.SelectAll();
			Chord(overNoesisBox, KeyboardOrMouseKey.C);
			Expect(input.ClipboardText == "cdxy", "Ctrl+C in Noesis copies to the shared clipboard", input.ClipboardText);
			Click(imguiFieldCenter);
			Chord(imguiFieldCenter, KeyboardOrMouseKey.A);
			Chord(imguiFieldCenter, KeyboardOrMouseKey.V);
			Expect(imguiText == "cdxy" && noesisBox.Text == "cdxy", "Ctrl+V in ImGui pastes what Noesis copied", $"Noesis \"{noesisBox.Text}\", ImGui \"{imguiText}\"");
		}
		compositor.Dispose();
	}

	static void ExpectNoAllocation(string description, Action<int> frame, Action? beforeEachAttempt = null) {
		const int WarmUpFrames = 60;
		const int MeasuredFrames = 120;
		const int Attempts = 5;
		var frameIndex = 0;
		for (var i = 0; i < WarmUpFrames; ++i) frame(frameIndex++);
		var fewestBytes = Int64.MaxValue;
		for (var attempt = 0; attempt < Attempts && fewestBytes != 0; ++attempt) {
			beforeEachAttempt?.Invoke();
			var collectionsBefore = GC.CollectionCount(0);
			var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < MeasuredFrames; ++i) frame(frameIndex++);
			var bytes = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
			if (GC.CollectionCount(0) != collectionsBefore) continue;
			fewestBytes = Math.Min(fewestBytes, bytes);
		}
		var noGcFreeAttempt = fewestBytes == Int64.MaxValue;
		var detail = noGcFreeAttempt ? "a garbage collection interrupted every attempt" : $"{fewestBytes} B over {MeasuredFrames} frames, {fewestBytes / (double) MeasuredFrames:0.##} B per frame";
		Expect(fewestBytes == 0, $"{description}: 0 B per frame", detail);
	}

	static void CollectEverything() {
		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();
	}

	static void CheckSteadyStateAllocation(LocalTinyFfrFactory factory) {
		const float DeltaTime = 1f / 60f;
		foreach (var preferCpu in new[] { false, true }) {
			var path = preferCpu ? "CPU-copied" : "GPU-shared";
			using (var rig = new OverlayRig(factory, BandsXaml, preferCpu)) {
				ExpectNoAllocation($"{path}: static UI", _ => rig.RenderOnce());
			}
			using (var rig = new OverlayRig(factory, SlidingBlockXaml, preferCpu)) {
				var first = rig.Capture();
				for (var i = 0; i < 20; ++i) rig.RenderOnce();
				var second = rig.Capture();
				var framesDiffer = !System.Runtime.InteropServices.MemoryMarshal.AsBytes(first.AsSpan()).SequenceEqual(System.Runtime.InteropServices.MemoryMarshal.AsBytes(second.AsSpan()));
				Expect(framesDiffer, $"{path}: the animation produces new frames");
				ExpectNoAllocation($"{path}: animated UI re-rendered every frame", _ => rig.RenderOnce());
			}
		}

		using (var rig = new OverlayRig(factory, LeftPanelTextBoxXaml, preferCpu: false, manageCursor: true)) {
			var input = new ScriptedInput();
			ExpectNoAllocation("cursor sweeping over UI and empty space", i => {
				input.Step(new((i * 7) % Width, 120), "");
				rig.Noesis.Update(DeltaTime, input, rig.Renderer);
				rig.Renderer.Render();
			});
		}

		using (var rig = new OverlayRig(factory, LeftPanelTextBoxXaml, preferCpu: false, manageCursor: true)) {
			var input = new ScriptedInput();
			var overBox = new XYPair<int>(80, 120);
			ExpectNoAllocation("still cursor over UI straight after a full garbage collection", _ => {
				input.Step(overBox, "");
				rig.Noesis.Update(DeltaTime, input, rig.Renderer);
				rig.Renderer.Render();
			}, CollectEverything);
			Expect(rig.Noesis.WantsMouseInput, "the still cursor is still reported as over the UI");
		}

		using (var rig = new OverlayRig(factory, TextBoxXaml, preferCpu: false)) {
			var input = new ScriptedInput();
			var box = (global::Noesis.TextBox) rig.View.Content.FindName("Box");
			box.Focus();
			var center = new XYPair<int>(Width / 2, Height / 2);
			input.Step(center, "a", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.A, keyDown: true));
			rig.Noesis.Update(DeltaTime, input, rig.Renderer);
			ExpectNoAllocation("typing with a key held down (repeat events)", _ => {
				input.Step(center, "a", new KeyboardOrMouseKeyEvent(KeyboardOrMouseKey.A, keyDown: true, isRepeat: true));
				rig.Noesis.Update(DeltaTime, input, rig.Renderer);
				rig.Renderer.Render();
			});
			Expect(box.Text.Length > 0, "the typed text reached the TextBox", $"\"{box.Text}\"");
		}
	}

	static void CheckThemes(LocalTinyFfrFactory factory) {
		const string DarkTheme = "DarkBlue";
		const string LightTheme = "LightRed";
		var themeNames = NoesisTestSetup.ThemeNames;
		Expect(themeNames.Contains(DarkTheme) && themeNames.Contains(LightTheme), "the theme list includes the dark and light variants", String.Join(", ", themeNames));
		var errorsBefore = NoesisTestSetup.LoggedErrorCount;
		try {
			NoesisTestSetup.UseTheme(DarkTheme);
			foreach (var themeName in themeNames) NoesisTestSetup.ApplyTheme(themeName);
			Expect(NoesisTestSetup.LoggedErrorCount == errorsBefore, $"all {themeNames.Count} variants load (with their fonts) without errors", $"{NoesisTestSetup.LoggedErrorCount - errorsBefore} error(s) logged");

			NoesisTestSetup.ApplyTheme(DarkTheme);
			using var rig = new OverlayRig(factory, ThemedButtonXaml, preferCpu: false);
			var button = (global::Noesis.Button) rig.View.Content.FindName("Button");
			var dark = Sample(rig.Capture(), rig.Size, 0.5f, 0.5f);
			ExpectColor(GetBackground(button), dark, $"a Button renders with the {DarkTheme} background");
			NoesisTestSetup.ApplyTheme(LightTheme);
			var light = Sample(rig.Capture(), rig.Size, 0.5f, 0.5f);
			ExpectColor(GetBackground(button), light, $"switching to {LightTheme} at runtime restyles the existing Button");
			Expect(!Near(dark, light), "the two themes render the Button differently", $"{dark} vs {light}");
		}
		finally {
			NoesisTestSetup.ClearTheme();
		}

		static TexelRgba32 GetBackground(global::Noesis.Control control) {
			var color = ((global::Noesis.SolidColorBrush) control.Background).Color;
			return new(color.R, color.G, color.B, color.A);
		}
	}

	static void CheckWeaponCard(LocalTinyFfrFactory factory) {
		const float FrameSeconds = 1f / 60f;
		var mainSize = new XYPair<int>(640, 360);
		var errorsBefore = NoesisTestSetup.LoggedErrorCount;
		using var card = new WeaponCard(factory);
		using var weaponColorMap = factory.TextureBuilder.CreateColorMap(new ColorVect(0.35f, 0.36f, 0.4f), includeAlpha: false);
		using var weaponMaterial = factory.MaterialBuilder.CreateStandardMaterial(new StandardMaterialCreationConfig { ColorMap = weaponColorMap });
		var weaponBounds = new PositionedCuboid(1f, 0.25f, 0.12f, Location.Origin);
		using var weaponMesh = factory.MeshBuilder.CreateCuboid(new Cuboid(weaponBounds.Width, weaponBounds.Height, weaponBounds.Depth));
		using var weapon = factory.ObjectBuilder.CreateModelInstance(weaponMesh, weaponMaterial, initialPosition: weaponBounds.Position);
		using var light = factory.LightBuilder.CreateDirectionalLight(direction: new Direction(0.4f, -1f, 0.6f));
		using var scene = factory.SceneBuilder.CreateScene();
		scene.SetBackdrop(new ColorVect(0.2f, 0.45f, 0.75f));
		scene.Add(weapon);
		scene.Add(light);
		using var camera = factory.CameraBuilder.CreateCamera(new Location(0f, 0f, -1f), cameraRange: CameraPlaneConfiguration.CloseRange);
		camera.AspectRatio = (float) mainSize.X / mainSize.Y;
		using (var controller = camera.CreateController<InspectorCameraController>()) {
			controller.SetConstraints(weaponBounds);
			for (var i = 0; i < 600; ++i) controller.Progress(FrameSeconds);
		}
		using var buffer = factory.RendererBuilder.CreateRenderOutputBuffer(mainSize);
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, buffer);
		Expect(NoesisTestSetup.LoggedErrorCount == errorsBefore, "the card's XAML loads without NoesisGUI errors", $"{NoesisTestSetup.LoggedErrorCount - errorsBefore} error(s) logged");

		void Frame() {
			card.Tick(FrameSeconds);
			renderer.Render();
		}

		var without = Capture(buffer, Frame);
		card.Show(scene, camera, weaponBounds);
		Expect(card.IsVisible, "the card is visible once shown");
		for (var i = 0; i < 40; ++i) Frame();
		var with = Capture(buffer, Frame);
		var cardPixels = Capture(card.Buffer, () => card.Tick(FrameSeconds));
		Expect(NoesisTestSetup.LoggedErrorCount == errorsBefore, "rendering the card logs no NoesisGUI errors", $"{NoesisTestSetup.LoggedErrorCount - errorsBefore} error(s) logged");

		var corner = Sample(cardPixels, WeaponCard.BufferDimensions, 0f, 0f);
		Expect(corner.A <= Tolerance && corner.R <= Tolerance && corner.G <= Tolerance && corner.B <= Tolerance, "outside the card's rounded corners and glow is transparent", corner.ToString());
		var body = Sample(cardPixels, WeaponCard.BufferDimensions, 0.5f, 0.55f);
		Expect(body.A >= 0xE0, "the card's body is near-opaque", body.ToString());
		var header = Sample(cardPixels, WeaponCard.BufferDimensions, 0.5f, 0.07f);
		Expect(header.A >= 0xFA && header.R >= 200 && header.R - header.B >= 60, "the rarity header is opaque orange", header.ToString());

		var changed = 0;
		var changedXTotal = 0L;
		for (var y = 0; y < mainSize.Y; ++y) {
			for (var x = 0; x < mainSize.X; ++x) {
				if (Near(without[y * mainSize.X + x], with[y * mainSize.X + x], 24)) continue;
				++changed;
				changedXTotal += x;
			}
		}
		var changedFraction = changed / (float) (mainSize.X * mainSize.Y);
		Expect(changedFraction > 0.05f, "the card appears in the 3D render", $"{changedFraction:P1} of pixels changed");
		Expect(changed > 0 && changedXTotal / (float) changed > mainSize.X * 0.5f, "the card sits to the right of the model", changed > 0 ? $"changed pixels centred at x={changedXTotal / changed}" : "no pixels changed");
		Expect(Near(Sample(without, mainSize, 0.02f, 0.98f), Sample(with, mainSize, 0.02f, 0.98f), 8), "the scene away from the card is unaffected");
		var capturePath = Path.Combine(Path.GetTempPath(), "noesis_headless_weapon_card.bmp");
		renderer.CaptureScreenshot(capturePath);
		Console.WriteLine($"  Captured the in-world card to {capturePath}");

		card.Hide();
		Expect(!card.IsVisible, "the card is hidden again");
		var hidden = Capture(buffer, Frame);
		var stillChanged = 0;
		for (var i = 0; i < hidden.Length; ++i) {
			if (!Near(without[i], hidden[i], 24)) ++stillChanged;
		}
		Expect(stillChanged < hidden.Length / 100, "hiding the card removes it from the 3D render", $"{stillChanged} pixels still differ");
		scene.Remove(light);
		scene.Remove(weapon);
	}

	sealed unsafe class ScriptedInput : ILatestInputRetriever, ILatestKeyboardAndMouseInputRetriever, IInputClipboard {
		readonly List<KeyboardOrMouseKeyEvent> _keyEvents = new();
		readonly HashSet<KeyboardOrMouseKey> _heldKeys = new();
		string _text = "";
		int _version;

		public XYPair<int> MouseCursorPosition { get; private set; }
		public string ClipboardText { get; set; } = "";

		public void Step(XYPair<int> cursorPosition, string text, params ReadOnlySpan<KeyboardOrMouseKeyEvent> keyEvents) {
			MouseCursorPosition = cursorPosition;
			_text = text;
			_keyEvents.Clear();
			foreach (var keyEvent in keyEvents) {
				_keyEvents.Add(keyEvent);
				if (keyEvent.KeyDown) _heldKeys.Add(keyEvent.Key);
				else _heldKeys.Remove(keyEvent.Key);
			}
			++_version;
		}

		static int GetKeyEventCount(ILatestKeyboardAndMouseInputRetriever input) => ((ScriptedInput) input)._keyEvents.Count;
		static int GetVersion(ILatestKeyboardAndMouseInputRetriever input) => ((ScriptedInput) input)._version;
		static KeyboardOrMouseKeyEvent GetKeyEvent(ILatestKeyboardAndMouseInputRetriever input, int index) => ((ScriptedInput) input)._keyEvents[index];

		public bool UserQuitRequested => false;
		public ILatestKeyboardAndMouseInputRetriever KeyboardAndMouse => this;
		public IndirectEnumerable<ILatestInputRetriever, ILatestGameControllerInputRetriever> GameControllers => IndirectEnumerable<ILatestInputRetriever, ILatestGameControllerInputRetriever>.Empty;
		public ILatestGameControllerInputRetriever GameControllersCombined => throw new NotSupportedException();
		public IInputClipboard Clipboard => this;
		public int GetClipboardTextLength() => ClipboardText.Length;
		public int CopyClipboardText(Span<char> destinationBuffer) {
			var length = Math.Min(destinationBuffer.Length, ClipboardText.Length);
			ClipboardText.AsSpan(0, length).CopyTo(destinationBuffer);
			return length;
		}
		public string GetClipboardTextAsNewStringObject() => ClipboardText;
		public void SetClipboardText(ReadOnlySpan<char> newText) => ClipboardText = new string(newText);

		public IndirectEnumerable<ILatestKeyboardAndMouseInputRetriever, KeyboardOrMouseKeyEvent> NewKeyEvents => new(this, _version, &GetKeyEventCount, &GetVersion, &GetKeyEvent);
		public IndirectEnumerable<ILatestKeyboardAndMouseInputRetriever, KeyboardOrMouseKey> NewKeyDownEvents => IndirectEnumerable<ILatestKeyboardAndMouseInputRetriever, KeyboardOrMouseKey>.Empty;
		public IndirectEnumerable<ILatestKeyboardAndMouseInputRetriever, KeyboardOrMouseKey> NewKeyUpEvents => IndirectEnumerable<ILatestKeyboardAndMouseInputRetriever, KeyboardOrMouseKey>.Empty;
		public IndirectEnumerable<ILatestKeyboardAndMouseInputRetriever, KeyboardOrMouseKey> CurrentlyPressedKeys => IndirectEnumerable<ILatestKeyboardAndMouseInputRetriever, KeyboardOrMouseKey>.Empty;
		public IndirectEnumerable<ILatestKeyboardAndMouseInputRetriever, MouseClickEvent> NewMouseClicks => IndirectEnumerable<ILatestKeyboardAndMouseInputRetriever, MouseClickEvent>.Empty;
		public XYPair<int> MouseCursorDelta => XYPair<int>.Zero;
		public int MouseScrollWheelDelta => 0;
		public ReadOnlySpan<char> TranscribedText => _text;
		public bool KeyIsCurrentlyDown(KeyboardOrMouseKey key) => _heldKeys.Contains(key);
		public bool KeyWasPressedThisIteration(KeyboardOrMouseKey key) => HasEvent(key, keyDown: true);
		public bool KeyWasReleasedThisIteration(KeyboardOrMouseKey key) => HasEvent(key, keyDown: false);

		bool HasEvent(KeyboardOrMouseKey key, bool keyDown) {
			foreach (var keyEvent in _keyEvents) {
				if (keyEvent.Key == key && keyEvent.KeyDown == keyDown) return true;
			}
			return false;
		}
	}
}
