// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.NoesisGui;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Resources;

namespace Egodystonic.TinyFFR.World {
	/// <summary>
	/// Extension types specifically for integrating TinyFFR and NoesisGUI.
	/// </summary>
	public static class TinyFfrNoesisExtensions {
		/// <summary>
		/// Creates a scene that hosts the given NoesisGUI view.
		/// </summary>
		/// <remarks>
		/// <para>
		/// NoesisGUI must already be initialized (<c>Noesis.GUI.Init()</c>). The scene initializes the view's renderer and activates the view itself,
		/// so don't initialize the view's renderer yourself, or host the same view in more than one scene.
		/// </para>
		/// <para>
		/// Dispose the returned scene when it is no longer needed, after disposing any renderer that targets it. The view itself is not disposed with it.
		/// </para>
		/// </remarks>
		/// <param name="this">The scene builder to create the underlying scene with.</param>
		/// <param name="factory">The factory whose builders and allocator the scene uses for its own resources.</param>
		/// <param name="view">The view to host, as created via <c>Noesis.GUI.CreateView()</c>.</param>
		public static NoesisScene CreateNoesisScene(this ISceneBuilder @this, ITinyFfrFactory factory, Noesis.View view) {
			return CreateNoesisScene(@this, factory, view, new NoesisSceneCreationConfig());
		}

		/// <inheritdoc cref="CreateNoesisScene(ISceneBuilder, ITinyFfrFactory, Noesis.View)"/>
		/// <param name="this">The scene builder to create the underlying scene with.</param>
		/// <param name="factory">The factory whose builders and allocator the scene uses for its own resources.</param>
		/// <param name="view">The view to host, as created via <c>Noesis.GUI.CreateView()</c>.</param>
		/// <param name="config">Controls how the scene's frames reach TinyFFR, which services it manages, and how keyboard input is repeated.</param>
		public static NoesisScene CreateNoesisScene(this ISceneBuilder @this, ITinyFfrFactory factory, Noesis.View view, in NoesisSceneCreationConfig config) {
			ArgumentNullException.ThrowIfNull(@this);
			ArgumentNullException.ThrowIfNull(factory);
			ArgumentNullException.ThrowIfNull(view);
			return new NoesisScene(factory, view, in config);
		}
	}
}

namespace Egodystonic.TinyFFR.Rendering {
	/// <summary>
	/// Extension types specifically for integrating TinyFFR and NoesisGUI.
	/// </summary>
	public static class TinyFfrNoesisExtensions {
		/// <summary>
		/// Creates a renderer for a NoesisGUI interface.
		/// </summary>
		/// <remarks>
		/// This saves supplying the scene and camera yourself: the interface's own scene and camera are used, configured for flat interface content.
		/// Pass the returned renderer to every <see cref="NoesisScene"/><c>.Update()</c> call; the interface is sized to its target, or to its render sub-area if one is set.
		/// </remarks>
		/// <typeparam name="TRenderTarget">The kind of target being rendered to, such as a window or a render output buffer.</typeparam>
		/// <param name="this">The renderer builder to create the renderer with.</param>
		/// <param name="scene">The NoesisGUI scene to render.</param>
		/// <param name="renderTarget">Where the interface should be drawn.</param>
		/// <param name="name">The name to give the renderer. May be left empty.</param>
		public static Renderer CreateRenderer<TRenderTarget>(this IRendererBuilder @this, NoesisScene scene, TRenderTarget renderTarget, ReadOnlySpan<char> name = default) where TRenderTarget : IRenderTarget, IResource<TRenderTarget> {
			ArgumentNullException.ThrowIfNull(@this);
			ArgumentNullException.ThrowIfNull(scene);
			return @this.CreateRenderer(scene.Canvas, renderTarget, new RendererCreationConfig { Name = name });
		}
	}
}
