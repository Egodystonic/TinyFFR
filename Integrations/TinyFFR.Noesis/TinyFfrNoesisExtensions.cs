// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using Egodystonic.TinyFFR.Factory;
using Egodystonic.TinyFFR.NoesisGui;
using Egodystonic.TinyFFR.Rendering;
using Egodystonic.TinyFFR.Resources;

namespace Egodystonic.TinyFFR.World {
	public static class TinyFfrNoesisExtensions {
		public static NoesisScene CreateNoesisScene(this ISceneBuilder @this, ITinyFfrFactory factory, Noesis.View view) {
			return CreateNoesisScene(@this, factory, view, new NoesisSceneCreationConfig());
		}

		public static NoesisScene CreateNoesisScene(this ISceneBuilder @this, ITinyFfrFactory factory, Noesis.View view, in NoesisSceneCreationConfig config) {
			ArgumentNullException.ThrowIfNull(@this);
			ArgumentNullException.ThrowIfNull(factory);
			ArgumentNullException.ThrowIfNull(view);
			return new NoesisScene(factory, view, in config);
		}
	}
}

namespace Egodystonic.TinyFFR.Rendering {
	public static class TinyFfrNoesisExtensions {
		public static Renderer CreateRenderer<TRenderTarget>(this IRendererBuilder @this, NoesisScene scene, TRenderTarget renderTarget, ReadOnlySpan<char> name = default) where TRenderTarget : IRenderTarget, IResource<TRenderTarget> {
			ArgumentNullException.ThrowIfNull(@this);
			ArgumentNullException.ThrowIfNull(scene);
			return @this.CreateRenderer(scene.Canvas, renderTarget, new RendererCreationConfig { Name = name });
		}
	}
}
