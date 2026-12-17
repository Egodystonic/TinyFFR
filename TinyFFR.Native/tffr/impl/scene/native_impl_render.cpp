#include "pch.h"

#include <unordered_map>
#include "scene/native_impl_render.h"
#include "scene/native_impl_exportable_surface.h"

#include "native_impl_init.h"
#include "environment/native_impl_window.h"
#include "utils_and_constants.h"
#include "filament/SwapChain.h"
#include "filament/View.h"
#include "filament/Viewport.h"
#include "filament/Fence.h"
#include "filament/RenderTarget.h"
#include "filament/TransformManager.h"

#include "sdl/SDL_syswm.h"

#if defined(TFFR_WIN)

#undef OPAQUE

#endif

using namespace utils;

static constexpr uint64_t GpuFrameLatencyWaitTimeoutNanoseconds = 1'000'000'000ULL;

static void handle_filament_buffer_ready_callback(void* _, size_t __, BufferIdentity identity) {
	native_impl_init::deallocation_delegate(identity);
}

struct completed_pick_data {
	uintptr_t modelInstance;
	float_t depth;
	float3 worldPosition;
};
struct pending_pick_data {
	math::mat4 inverseViewProjection;
	float_t viewportWidth;
	float_t viewportHeight;
	bool renderedVerticallyFlipped;
};
static std::unordered_map<uint64_t, completed_pick_data> completed_picks;
static std::unordered_map<uint64_t, pending_pick_data> pending_picks;

static void handle_filament_pick_query_callback(View::PickingQueryResult const& result, View::PickingQuery* query) {
	auto const pickId = static_cast<uint64_t>(reinterpret_cast<uintptr_t>(query->storage[0]));

	auto worldPosition = float3 { 0.0f, 0.0f, 0.0f };
	auto const pendingIter = pending_picks.find(pickId);
	if (pendingIter != pending_picks.end()) {
		auto const& pending = pendingIter->second;
		auto const clipSpacePosition = math::double4 {
			static_cast<double>(result.fragCoords.x) / static_cast<double>(pending.viewportWidth) * 2.0 - 1.0,
			(static_cast<double>(result.fragCoords.y) / static_cast<double>(pending.viewportHeight) * 2.0 - 1.0) * (pending.renderedVerticallyFlipped ? -1.0 : 1.0),
			static_cast<double>(result.fragCoords.z) * 2.0 - 1.0,
			1.0
		};
		auto const unprojected = pending.inverseViewProjection * clipSpacePosition;
		if (unprojected.w != 0.0) {
			worldPosition = float3 {
				static_cast<float_t>(unprojected.x / unprojected.w),
				static_cast<float_t>(unprojected.y / unprojected.w),
				static_cast<float_t>(unprojected.z / unprojected.w)
			};
		}
		pending_picks.erase(pendingIter);
	}

	completed_picks[pickId] = completed_pick_data {
		static_cast<uintptr_t>(Entity::smuggle(result.renderable)),
		result.depth,
		worldPosition
	};
}

void native_impl_render::allocate_swap_chain(WindowHandle window, SwapChainHandle* outSwapChain) {
	ThrowIfNull(window, "Window was null.");
	ThrowIfNull(outSwapChain, "Swap chain out pointer was null.");

	SDL_SysWMinfo wmInfo;
	SDL_VERSION(&wmInfo.version);
	SDL_GetWindowWMInfo(window, &wmInfo);
#if defined(TFFR_WIN)
	void* hwnd = wmInfo.info.win.window;
	*outSwapChain = filament_engine->createSwapChain(hwnd, 0UL);
#elif defined(TFFR_LINUX)
	switch (wmInfo.subsystem) {
		case SDL_SYSWM_WAYLAND: {
			int width = 0;
			int height = 0;
			SDL_GetWindowSizeInPixels(window, &width, &height);

			static struct {
				struct wl_display *display;
				struct wl_surface *surface;
				uint32_t width;
				uint32_t height;
			} wayland;
			wayland.display = wmInfo.info.wl.display;
			wayland.surface = wmInfo.info.wl.surface;
			wayland.width = static_cast<uint32_t>(width);
			wayland.height = static_cast<uint32_t>(height);
			*outSwapChain = filament_engine->createSwapChain((void *) &wayland, 0UL);
			break;
		}
		case SDL_SYSWM_X11: { 
			Throw("Unfortunately X11 is no longer supported by TinyFFR. Wayland will be supported going forward.");
		}
		default: {
			Throw("Unknown windowing compositor.");
		}
	}
#elif defined(TFFR_MACOS)
	*outSwapChain = filament_engine->createSwapChain(native_impl_window::get_window_metal_layer(window), 0UL);
#else
	Throw("TinyFFR was built with no platform identification directive.")
#endif

	ThrowIfNull(*outSwapChain, "Could not create swap chain.");
}
StartExportedFunc(allocate_swap_chain, WindowHandle window, SwapChainHandle* outSwapChain) {
	native_impl_render::allocate_swap_chain(window, outSwapChain);
	EndExportedFunc
}
void native_impl_render::allocate_reclamation_swap_chain(SwapChainHandle* outSwapChain) {
	ThrowIfNull(outSwapChain, "Swap chain out pointer was null.");

	*outSwapChain = filament_engine->createSwapChain(1U, 1U, 0UL);
	ThrowIfNull(*outSwapChain, "Could not create reclamation swap chain.");
}
StartExportedFunc(allocate_reclamation_swap_chain, SwapChainHandle* outSwapChain) {
	native_impl_render::allocate_reclamation_swap_chain(outSwapChain);
	EndExportedFunc
}

void native_impl_render::allocate_renderer(RendererHandle* outRenderer) {
	ThrowIfNull(outRenderer, "Renderer out pointer was null.");

	*outRenderer = filament_engine->createRenderer();
	(*outRenderer)->setClearOptions({ { 0.0, 0.0, 0.0, 0.0 }, 0U, true, true });
	ThrowIfNull(*outRenderer, "Could not create renderer.");
}
StartExportedFunc(allocate_renderer, RendererHandle* outRenderer) {
	native_impl_render::allocate_renderer(outRenderer);
	EndExportedFunc
}

void native_impl_render::allocate_view_descriptor(SceneHandle scene, CameraHandle camera, RenderTargetHandle optionalRenderTarget, ViewDescriptorHandle* outViewDescriptor) {
	ThrowIfNull(scene, "Scene was null.");
	ThrowIfNull(camera, "Camera was null.");
	ThrowIfNull(outViewDescriptor, "View descriptor out pointer was null.");

	*outViewDescriptor = filament_engine->createView();
	ThrowIfNull(*outViewDescriptor, "Could not create view descriptor.");
	(*outViewDescriptor)->setCamera(camera);
	(*outViewDescriptor)->setScene(scene);
	if (optionalRenderTarget != nullptr) {
		(*outViewDescriptor)->setRenderTarget(optionalRenderTarget);
	}
	(*outViewDescriptor)->setFrustumCullingEnabled(true);
	filament_engine->getTransformManager().create((*outViewDescriptor)->getFogEntity());
}
StartExportedFunc(allocate_view_descriptor, SceneHandle scene, CameraHandle camera, RenderTargetHandle optionalRenderTarget, ViewDescriptorHandle* outViewDescriptor) {
	native_impl_render::allocate_view_descriptor(scene, camera, optionalRenderTarget, outViewDescriptor);
	EndExportedFunc
}

void native_impl_render::dispose_view_descriptor(ViewDescriptorHandle viewDescriptor) {
	ThrowIfNull(viewDescriptor, "View was null.");
	auto& tcm = filament_engine->getTransformManager();
	auto fogEntity = viewDescriptor->getFogEntity();
	if (tcm.hasComponent(fogEntity)) tcm.destroy(fogEntity);
	ThrowIf(!filament_engine->destroy(viewDescriptor), "Could not destroy view descriptor.");
}
StartExportedFunc(dispose_view_descriptor, ViewDescriptorHandle viewDescriptor) {
	native_impl_render::dispose_view_descriptor(viewDescriptor);
	EndExportedFunc
}

void native_impl_render::dispose_renderer(RendererHandle renderer) {
	ThrowIfNull(renderer, "Renderer was null.");

	ThrowIf(!filament_engine->destroy(renderer), "Could not destroy renderer.");
}
StartExportedFunc(dispose_renderer, RendererHandle renderer) {
	native_impl_render::dispose_renderer(renderer);
	EndExportedFunc
}
void native_impl_render::dispose_swap_chain(SwapChainHandle swapChain) {
	ThrowIfNull(swapChain, "Swap chain was null.");

	if (exportable_surface_backend::dispose_swap_chain_if_owned(swapChain)) return;
	ThrowIf(!filament_engine->destroy(swapChain), "Could not destroy swap chain.");
}
StartExportedFunc(dispose_swap_chain, SwapChainHandle swapChain) {
	native_impl_render::dispose_swap_chain(swapChain);
	EndExportedFunc
}

void native_impl_render::set_view_descriptor_size(ViewDescriptorHandle viewDescriptor, int32_t x, int32_t y, uint32_t width, uint32_t height) {
	ThrowIfNull(viewDescriptor, "View was null.");
	viewDescriptor->setViewport({ x, y, width, height });
}
StartExportedFunc(set_view_descriptor_size, ViewDescriptorHandle viewDescriptor, int32_t x, int32_t y, uint32_t width, uint32_t height) {
	native_impl_render::set_view_descriptor_size(viewDescriptor, x, y, width, height);
	EndExportedFunc
}

void native_impl_render::set_view_compositing_mode(ViewDescriptorHandle viewDescriptor, interop_bool blendTranslucent, interop_bool clearDepth) {
	ThrowIfNull(viewDescriptor, "View was null.");
	viewDescriptor->setBlendMode(blendTranslucent ? filament::BlendMode::TRANSLUCENT : filament::BlendMode::OPAQUE);
	viewDescriptor->setChannelDepthClearEnabled(0, clearDepth);
}
StartExportedFunc(set_view_compositing_mode, ViewDescriptorHandle viewDescriptor, interop_bool blendTranslucent, interop_bool clearDepth) {
	native_impl_render::set_view_compositing_mode(viewDescriptor, blendTranslucent, clearDepth);
	EndExportedFunc
}

void native_impl_render::set_view_render_target(ViewDescriptorHandle viewDescriptor, RenderTargetHandle optionalRenderTarget) {
	ThrowIfNull(viewDescriptor, "View was null.");
	viewDescriptor->setRenderTarget(optionalRenderTarget);
}
StartExportedFunc(set_view_render_target, ViewDescriptorHandle viewDescriptor, RenderTargetHandle optionalRenderTarget) {
	native_impl_render::set_view_render_target(viewDescriptor, optionalRenderTarget);
	EndExportedFunc
}

// Maps a TinyFFR Quality level (-2 VeryLow .. +2 VeryHigh) onto a Filament QualityLevel, with the given level treated as MEDIUM==Standard.
static QualityLevel quality_level_from_tinyffr(int32_t level) {
	switch (level) {
		case -2: return QualityLevel::LOW;
		case -1: return QualityLevel::LOW;
		case 1:  return QualityLevel::HIGH;
		case 2:  return QualityLevel::ULTRA;
		default: return QualityLevel::MEDIUM;
	}
}

static TemporalAntiAliasingOptions taa_options_from_tinyffr(int32_t antiAliasingMode) {
	TemporalAntiAliasingOptions taa;

	taa.enabled = antiAliasingMode >= 2 && antiAliasingMode <= 5;
	if (!taa.enabled) return taa;

	taa.useYCoCg = true;

	switch (antiAliasingMode) {
		case 3: {
			taa.feedback = 0.25f;
			taa.lodBias = -0.5f;
			taa.boxType = TemporalAntiAliasingOptions::BoxType::AABB_VARIANCE;
			taa.varianceGamma = 0.85f;
			taa.jitterPattern = TemporalAntiAliasingOptions::JitterPattern::RGSS_X4;
			break;
		}
		case 4: {
			taa.feedback = 0.08f;
			taa.filterWidth = 1.2f;
			taa.preventFlickering = true;
			taa.jitterPattern = TemporalAntiAliasingOptions::JitterPattern::HALTON_23_X32;
			break;
		}
		case 5: {
			taa.feedback = 0.18f;
			taa.sharpness = 0.6f;
			taa.filterInput = false;
			taa.boxType = TemporalAntiAliasingOptions::BoxType::AABB_VARIANCE;
			taa.varianceGamma = 0.9f;
			taa.jitterPattern = TemporalAntiAliasingOptions::JitterPattern::HALTON_23_X8;
			break;
		}
		default: break;
	}

	return taa;
}

void native_impl_render::set_view_quality_configuration(
	ViewDescriptorHandle viewDescriptor,
	int32_t shadowFidelityLevel,
	int32_t screenSpaceEffectsLevel,
	int32_t antiAliasingMode,
	int32_t ambientOcclusionQuality,
	float_t ambientOcclusionStrength,
	interop_bool postProcessingEnabled,
	float_t internalResolutionScalar,
	int32_t hdrColorPrecision,
	interop_bool shadowsEnabled,
	int32_t bloomQuality,
	float_t bloomStrength,
	int32_t depthOfFieldQuality,
	float_t depthOfFieldStrength,
	interop_bool dithering,
	interop_bool guardBand,
	uint8_t vsmMsaaSamples
) {
	ThrowIfNull(viewDescriptor, "View was null.");

	// TODO PCSS doesn't seem very stable, it may be that we need to better configure the frustum/FOV before exposing shadow type selection.
	viewDescriptor->setShadowingEnabled(shadowsEnabled);
	viewDescriptor->setShadowType(ShadowType::VSM);
	{
		VsmShadowOptions vsm;
		vsm.msaaSamples = vsmMsaaSamples;
		viewDescriptor->setVsmShadowOptions(vsm);
	}

	switch (screenSpaceEffectsLevel) {
		case 2: {
			ScreenSpaceReflectionsOptions ssro { .maxDistance = 6.0, .stride = 2.0, .enabled = true };
			viewDescriptor->setScreenSpaceReflectionsOptions(ssro);
			break;
		}
		case 1: {
			ScreenSpaceReflectionsOptions ssro { .maxDistance = 3.0, .stride = 8.0, .enabled = true };
			viewDescriptor->setScreenSpaceReflectionsOptions(ssro);
			break;
		}
		default: {
			ScreenSpaceReflectionsOptions ssro { .enabled = false };
			viewDescriptor->setScreenSpaceReflectionsOptions(ssro);
			break;
		}
	}

	{
		viewDescriptor->setAntiAliasing(antiAliasingMode == 1 ? AntiAliasing::FXAA : AntiAliasing::NONE);
		viewDescriptor->setTemporalAntiAliasingOptions(taa_options_from_tinyffr(antiAliasingMode));
	}

	{
		AmbientOcclusionOptions ao;
		ao.enabled = ambientOcclusionStrength > 0.0f;
		ao.quality = quality_level_from_tinyffr(ambientOcclusionQuality);
		ao.intensity *= ambientOcclusionStrength;
		viewDescriptor->setAmbientOcclusionOptions(ao);
	}

	{
		BloomOptions bo;
		bo.enabled = bloomStrength > 0.0f;
		bo.quality = quality_level_from_tinyffr(bloomQuality);
		bo.strength *= bloomStrength; 
		viewDescriptor->setBloomOptions(bo);
	}
	
	{
		DepthOfFieldOptions dof;
		dof.enabled = depthOfFieldStrength > 0.0f;
		switch (depthOfFieldQuality) {
			case -2:
				dof.foregroundRingCount = 3;
				dof.backgroundRingCount = 3;
				dof.fastGatherRingCount = 2; 
				break;
			case -1: 
				dof.foregroundRingCount = 4;
				dof.backgroundRingCount = 4;
				dof.fastGatherRingCount = 3;
				break;
			case 1:  
				dof.foregroundRingCount = 17;
				dof.backgroundRingCount = 17;
				dof.fastGatherRingCount = 8;
				break;
			case 2:  
				dof.foregroundRingCount = 17;
				dof.backgroundRingCount = 17;
				dof.fastGatherRingCount = 8;
				dof.nativeResolution = true;
				break;
			default: 
				dof.foregroundRingCount = 5;
				dof.backgroundRingCount = 5;
				dof.fastGatherRingCount = 5;
				break;
		}
		dof.cocScale *= depthOfFieldStrength;
		viewDescriptor->setDepthOfFieldOptions(dof);
	}

	{
		RenderQuality rq;
		switch (hdrColorPrecision) {
			case -2: rq.hdrColorBuffer = QualityLevel::LOW; break;
			case -1: rq.hdrColorBuffer = QualityLevel::MEDIUM; break;
			case 2:  rq.hdrColorBuffer = QualityLevel::ULTRA; break;
			default: rq.hdrColorBuffer = QualityLevel::HIGH; break;
		}
		viewDescriptor->setRenderQuality(rq);
	}

	{
		DynamicResolutionOptions dr;
		if (internalResolutionScalar >= 1.0f) {
			dr.enabled = false;
		}
		else {
			if (internalResolutionScalar < 0.1f) internalResolutionScalar = 0.1f;
			dr.enabled = true;
			dr.minScale = { internalResolutionScalar, internalResolutionScalar };
			dr.maxScale = { internalResolutionScalar, internalResolutionScalar };
			dr.quality = QualityLevel::HIGH;
		}
		viewDescriptor->setDynamicResolutionOptions(dr);
	}

	viewDescriptor->setDithering(dithering ? Dithering::TEMPORAL : Dithering::NONE);

	{
		GuardBandOptions gb;
		gb.enabled = guardBand;
		viewDescriptor->setGuardBandOptions(gb);
	}

	viewDescriptor->setPostProcessingEnabled(postProcessingEnabled);
}
StartExportedFunc(
	set_view_quality_configuration,
	ViewDescriptorHandle viewDescriptor,
	int32_t shadowFidelityLevel,
	int32_t screenSpaceEffectsLevel,
	int32_t antiAliasingMode,
	int32_t ambientOcclusionQuality,
	float_t ambientOcclusionStrength,
	interop_bool postProcessingEnabled,
	float_t internalResolutionScalar,
	int32_t hdrColorPrecision,
	interop_bool shadowsEnabled,
	int32_t bloomQuality,
	float_t bloomStrength,
	int32_t depthOfFieldQuality,
	float_t depthOfFieldStrength,
	interop_bool dithering,
	interop_bool guardBand,
	uint8_t vsmMsaaSamples
) {
	native_impl_render::set_view_quality_configuration(
		viewDescriptor,
		shadowFidelityLevel,
		screenSpaceEffectsLevel,
		antiAliasingMode,
		ambientOcclusionQuality,
		ambientOcclusionStrength,
		postProcessingEnabled,
		internalResolutionScalar,
		hdrColorPrecision,
		shadowsEnabled,
		bloomQuality,
		bloomStrength,
		depthOfFieldQuality,
		depthOfFieldStrength,
		dithering,
		guardBand,
		vsmMsaaSamples
	);
	EndExportedFunc
}

void native_impl_render::set_view_frustum_culling_enabled(ViewDescriptorHandle viewDescriptor, interop_bool enabled) {
	ThrowIfNull(viewDescriptor, "View was null.");
	viewDescriptor->setFrustumCullingEnabled(enabled);
}
StartExportedFunc(set_view_frustum_culling_enabled, ViewDescriptorHandle viewDescriptor, interop_bool enabled) {
	native_impl_render::set_view_frustum_culling_enabled(viewDescriptor, enabled);
	EndExportedFunc
}

void native_impl_render::set_view_depth_of_field_enabled(ViewDescriptorHandle viewDescriptor, interop_bool enabled) {
	ThrowIfNull(viewDescriptor, "View was null.");
	auto dof = viewDescriptor->getDepthOfFieldOptions();
	dof.enabled = enabled && dof.cocScale > 0.0f;
	viewDescriptor->setDepthOfFieldOptions(dof);
}
StartExportedFunc(set_view_depth_of_field_enabled, ViewDescriptorHandle viewDescriptor, interop_bool enabled) {
	native_impl_render::set_view_depth_of_field_enabled(viewDescriptor, enabled);
	EndExportedFunc
}

void native_impl_render::set_view_fog(
	ViewDescriptorHandle viewDescriptor,
	interop_bool enabled,
	float_t colorR,
	float_t colorG,
	float_t colorB,
	float_t density,
	float_t startDistance,
	float_t height,
	float_t heightFalloff,
	float_t maximumOpacity,
	float_t inScatteringSize,
	float_t inScatteringStart,
	interop_bool colorFromIbl,
	mat4f* fogTransformMatPtr
) {
	ThrowIfNull(viewDescriptor, "View was null.");
	FogOptions fo;
	fo.enabled = enabled;
	fo.color = { colorR, colorG, colorB };
	fo.density = density;
	fo.distance = startDistance;
	fo.height = height;
	fo.heightFalloff = heightFalloff;
	fo.maximumOpacity = maximumOpacity;
	fo.fogColorFromIbl = colorFromIbl;
	fo.inScatteringStart = inScatteringStart;
	fo.inScatteringSize = inScatteringSize;
	viewDescriptor->setFogOptions(fo);
	auto& manager = filament_engine->getTransformManager();
	manager.setTransform(manager.getInstance(viewDescriptor->getFogEntity()), *fogTransformMatPtr);
}
StartExportedFunc(
	set_view_fog,
	ViewDescriptorHandle viewDescriptor,
	interop_bool enabled,
	float_t colorR,
	float_t colorG,
	float_t colorB,
	float_t density,
	float_t startDistance,
	float_t height,
	float_t heightFalloff,
	float_t maximumOpacity,
	float_t inScatteringSize,
	float_t inScatteringStart,
	interop_bool colorFromIbl,
	mat4f* fogTransformMatPtr
) {
	native_impl_render::set_view_fog(
		viewDescriptor,
		enabled,
		colorR,
		colorG,
		colorB,
		density,
		startDistance,
		height,
		heightFalloff,
		maximumOpacity,
		inScatteringSize,
		inScatteringStart,
		colorFromIbl,
		fogTransformMatPtr
	);
	EndExportedFunc
}


void native_impl_render::allocate_render_target(int32_t width, int32_t height, interop_bool includeDepthBuffer, TextureHandle* outBuffer, RenderTargetHandle* outRenderTarget) {
	ThrowIfNull(outBuffer, "Buffer out pointer was null.");
	ThrowIfNull(outRenderTarget, "Render target out pointer was null.");

	*outBuffer = Texture::Builder()
		.depth(1)
		.format(Texture::InternalFormat::RGBA8)
		.height(height)
		.sampler(Texture::Sampler::SAMPLER_2D)
		.usage(Texture::Usage::COLOR_ATTACHMENT | Texture::Usage::SAMPLEABLE | Texture::Usage::BLIT_SRC | Texture::Usage::BLIT_DST)
		.width(width)
		.build(*filament_engine);
	ThrowIfNull(*outBuffer, "Could not create buffer tetxure.");

	Texture* depthBuffer = nullptr;
	if (includeDepthBuffer) {
		depthBuffer = Texture::Builder()
			.depth(1)
			.format(Texture::InternalFormat::DEPTH32F)
			.height(height)
			.sampler(Texture::Sampler::SAMPLER_2D)
			.usage(Texture::Usage::DEPTH_ATTACHMENT)
			.width(width)
			.build(*filament_engine);
		if (depthBuffer == nullptr) {
			filament_engine->destroy(*outBuffer);
			Throw("Could not create depth buffer texture.");
		}
	}

	auto renderTargetBuilder = RenderTarget::Builder();
	renderTargetBuilder.texture(RenderTarget::AttachmentPoint::COLOR, *outBuffer);
	if (depthBuffer != nullptr) renderTargetBuilder.texture(RenderTarget::AttachmentPoint::DEPTH, depthBuffer);
	*outRenderTarget = renderTargetBuilder.build(*filament_engine);

	if (*outRenderTarget == nullptr) {
		if (depthBuffer != nullptr) filament_engine->destroy(depthBuffer);
		filament_engine->destroy(*outBuffer);
		Throw("Could not create render target.");
	}
}
StartExportedFunc(allocate_render_target, int32_t width, int32_t height, interop_bool includeDepthBuffer, TextureHandle* outBuffer, RenderTargetHandle* outRenderTarget) {
	native_impl_render::allocate_render_target(width, height, includeDepthBuffer, outBuffer, outRenderTarget);
	EndExportedFunc
}

void native_impl_render::dispose_render_target_buffer(TextureHandle buffer) {
	ThrowIfNull(buffer, "Buffer was null.");
	ThrowIf(!filament_engine->destroy(buffer), "Could not destroy buffer.");
}
StartExportedFunc(dispose_render_target_buffer, TextureHandle buffer) {
	native_impl_render::dispose_render_target_buffer(buffer);
	EndExportedFunc
}

void native_impl_render::dispose_render_target(RenderTargetHandle renderTarget) {
	ThrowIfNull(renderTarget, "Render target was null.");
	auto const depthBuffer = renderTarget->getTexture(RenderTarget::AttachmentPoint::DEPTH);
	ThrowIf(!filament_engine->destroy(renderTarget), "Could not destroy render target.");
	if (depthBuffer != nullptr) ThrowIf(!filament_engine->destroy(depthBuffer), "Could not destroy depth buffer.");
}
StartExportedFunc(dispose_render_target, RenderTargetHandle renderTarget) {
	native_impl_render::dispose_render_target(renderTarget);
	EndExportedFunc
}




void native_impl_render::render_scene(RendererHandle renderer, ViewDescriptorHandle viewDescriptor, SwapChainHandle swapChain, interop_bool invokeBeginFrame, interop_bool invokeEndFrame) {
	ThrowIfNull(renderer, "Renderer was null.");
	ThrowIfNull(viewDescriptor, "View was null.");
	ThrowIfNull(swapChain, "Swap chain pointer was null.");

	//if (!renderer->beginFrame(swapChain)) return; // We do our own synchronization external to filament so we ignore this
	if (invokeBeginFrame) renderer->beginFrame(exportable_surface_backend::begin_frame_swap_chain(swapChain));
	renderer->render(viewDescriptor);
	if (invokeEndFrame) {
		renderer->endFrame();
		exportable_surface_backend::end_frame(swapChain);
	}
}
StartExportedFunc(render_scene, RendererHandle renderer, ViewDescriptorHandle viewDescriptor, SwapChainHandle swapChain, interop_bool invokeBeginFrame, interop_bool invokeEndFrame) {
	native_impl_render::render_scene(renderer, viewDescriptor, swapChain, invokeBeginFrame, invokeEndFrame);
	EndExportedFunc
}

void native_impl_render::render_scene_standalone(RendererHandle renderer, ViewDescriptorHandle viewDescriptor, RenderTargetHandle renderTarget, interop_bool clearAndDiscard, uint8_t* optionalReadbackBuffer, uint32_t readbackBufferLenBytes, uint32_t readbackBufferWidth, uint32_t readbackBufferHeight, BufferIdentity bufferIdentity, interop_bool waitForReadbackCompletion, interop_bool flipVertically) {
	ThrowIfNull(renderer, "Renderer was null.");
	ThrowIfNull(viewDescriptor, "View was null.");
	ThrowIfNull(renderTarget, "Render target pointer was null.");

	// renderStandaloneView opens its own implicit beginFrame/endFrame, so ClearOptions must be set per call to preserve the buffer across composited sub-renders.
	renderer->setClearOptions({ { 0.0, 0.0, 0.0, 0.0 }, 0U, static_cast<bool>(clearAndDiscard), static_cast<bool>(clearAndDiscard) });

	// Renders upside-down (flipped projection, mirrored viewport, inverted winding) when the caller needs the opposite row order to the backend's native one.
	if (flipVertically) {
		auto& camera = viewDescriptor->getCamera();
		auto const originalViewport = viewDescriptor->getViewport();
		auto const originalWindingInverted = viewDescriptor->isFrontFaceWindingInverted();
		auto const renderTargetTexture = renderTarget->getTexture(RenderTarget::AttachmentPoint::COLOR);
		ThrowIfNull(renderTargetTexture, "Render target had no colour attachment.");
		auto const renderTargetHeight = static_cast<int32_t>(renderTargetTexture->getHeight());

		camera.setScaling({ 1.0, -1.0 });
		viewDescriptor->setFrontFaceWindingInverted(!originalWindingInverted);
		viewDescriptor->setViewport({
			originalViewport.left,
			renderTargetHeight - (originalViewport.bottom + static_cast<int32_t>(originalViewport.height)),
			originalViewport.width,
			originalViewport.height
		});

		renderer->renderStandaloneView(viewDescriptor);

		viewDescriptor->setViewport(originalViewport);
		viewDescriptor->setFrontFaceWindingInverted(originalWindingInverted);
		camera.setScaling({ 1.0, 1.0 });
	}
	else {
		renderer->renderStandaloneView(viewDescriptor);
	}
	if (optionalReadbackBuffer == nullptr) return;

	renderer->readPixels(
		renderTarget,
		0,
		0,
		readbackBufferWidth,
		readbackBufferHeight,
		backend::PixelBufferDescriptor {
			optionalReadbackBuffer,
			static_cast<size_t>(readbackBufferLenBytes),
			backend::PixelDataFormat::RGBA, // RGBA preferred to hit fast buffer blit path in filament
			backend::PixelDataType::UBYTE,
			&handle_filament_buffer_ready_callback,
			bufferIdentity
		}
	);

	if (waitForReadbackCompletion) filament_engine->flushAndWait();
}
StartExportedFunc(render_scene_standalone, RendererHandle renderer, ViewDescriptorHandle viewDescriptor, RenderTargetHandle renderTarget, interop_bool clearAndDiscard, uint8_t* optionalReadbackBuffer, uint32_t readbackBufferLenBytes, uint32_t readbackBufferWidth, uint32_t readbackBufferHeight, BufferIdentity bufferIdentity, interop_bool waitForReadbackCompletion, interop_bool flipVertically) {
	native_impl_render::render_scene_standalone(renderer, viewDescriptor, renderTarget, clearAndDiscard, optionalReadbackBuffer, readbackBufferLenBytes, readbackBufferWidth, readbackBufferHeight, bufferIdentity, waitForReadbackCompletion, flipVertically);
	EndExportedFunc
}

bool native_impl_render::render_targets_are_vertically_flipped() {
	return filament_engine->getBackend() != Engine::Backend::OPENGL;
}
StartExportedFunc(get_render_targets_are_vertically_flipped, interop_bool* outResult) {
	ThrowIfNull(outResult, "Out result pointer was null.");
	*outResult = native_impl_render::render_targets_are_vertically_flipped() ? interop_bool_true : interop_bool_false;
	EndExportedFunc
}

void native_impl_render::submit_view_pick(ViewDescriptorHandle viewDescriptor, uint32_t x, uint32_t y, uint64_t pickId, interop_bool includeTransparentObjects, interop_bool renderedVerticallyFlipped) {
	ThrowIfNull(viewDescriptor, "View was null.");

	viewDescriptor->setTransparentPickingEnabled(static_cast<bool>(includeTransparentObjects));

	auto const& viewport = viewDescriptor->getViewport();
	auto& camera = viewDescriptor->getCamera();
	pending_picks[pickId] = pending_pick_data {
		inverse(camera.getProjectionMatrix() * camera.getViewMatrix()),
		static_cast<float_t>(viewport.width),
		static_cast<float_t>(viewport.height),
		static_cast<bool>(renderedVerticallyFlipped)
	};

	auto& query = viewDescriptor->pick(x, y, nullptr, &handle_filament_pick_query_callback);
	query.storage[0] = reinterpret_cast<void*>(static_cast<uintptr_t>(pickId));
}
StartExportedFunc(submit_view_pick, ViewDescriptorHandle viewDescriptor, uint32_t x, uint32_t y, uint64_t pickId, interop_bool includeTransparentObjects, interop_bool renderedVerticallyFlipped) {
	native_impl_render::submit_view_pick(viewDescriptor, x, y, pickId, includeTransparentObjects, renderedVerticallyFlipped);
	EndExportedFunc
}

void native_impl_render::try_get_pick_result(uint64_t pickId, uintptr_t* outModelInstance, float_t* outDepth, float3* outWorldPosition, interop_bool* outFound) {
	ThrowIfNull(outModelInstance, "Model instance out pointer was null.");
	ThrowIfNull(outDepth, "Depth out pointer was null.");
	ThrowIfNull(outWorldPosition, "World position out pointer was null.");
	ThrowIfNull(outFound, "Found out pointer was null.");

	auto const iter = completed_picks.find(pickId);
	if (iter == completed_picks.end()) {
		*outModelInstance = 0U;
		*outDepth = 0.0f;
		*outWorldPosition = float3 { 0.0f, 0.0f, 0.0f };
		*outFound = interop_bool_false;
		return;
	}

	*outModelInstance = iter->second.modelInstance;
	*outDepth = iter->second.depth;
	*outWorldPosition = iter->second.worldPosition;
	*outFound = interop_bool_true;
	completed_picks.erase(iter);
}
StartExportedFunc(try_get_pick_result, uint64_t pickId, uintptr_t* outModelInstance, float_t* outDepth, float3* outWorldPosition, interop_bool* outFound) {
	native_impl_render::try_get_pick_result(pickId, outModelInstance, outDepth, outWorldPosition, outFound);
	EndExportedFunc
}

void native_impl_render::create_gpu_fence(FenceHandle* outFence) {
	*outFence = filament_engine->createFence();
	ThrowIfNull((*outFence), "Could not create engine fence.");
}
StartExportedFunc(create_gpu_fence, FenceHandle* outFence) {
	native_impl_render::create_gpu_fence(outFence);
	EndExportedFunc
}

void native_impl_render::wait_for_fence(FenceHandle fenceHandle) {
	ThrowIfNull(fenceHandle, "Fence handle was null.");
	ThrowIf(filament::Fence::waitAndDestroy(fenceHandle) != filament::backend::FenceStatus::CONDITION_SATISFIED, "Fence did not complete without error.");
}
StartExportedFunc(wait_for_fence, FenceHandle fenceHandle) {
	native_impl_render::wait_for_fence(fenceHandle);
	EndExportedFunc
}

void native_impl_render::stall_for_pending_callbacks() {
	filament_engine->flushAndWait();
}
StartExportedFunc(stall_for_pending_callbacks) {
	native_impl_render::stall_for_pending_callbacks();
	EndExportedFunc
}

void native_impl_render::collect_gpu_garbage(RendererHandle renderer, SwapChainHandle swapChain) {
	ThrowIfNull(renderer, "Renderer was null.");
	ThrowIfNull(swapChain, "Swap chain was null.");

	renderer->beginFrame(swapChain);
	renderer->endFrame();
}
StartExportedFunc(collect_gpu_garbage, RendererHandle renderer, SwapChainHandle swapChain) {
	native_impl_render::collect_gpu_garbage(renderer, swapChain);
	EndExportedFunc
}

void native_impl_render::wait_for_gpu_frame_latency(RendererHandle renderer, int32_t frameBufferCount) {
	ThrowIfNull(renderer, "Renderer was null.");
	ThrowIfNegative(frameBufferCount, "Frame buffer count was negative.");

	renderer->setFrameLatency(static_cast<size_t>(frameBufferCount) + 1U);
	renderer->waitForFrameLatency(GpuFrameLatencyWaitTimeoutNanoseconds);
}
StartExportedFunc(wait_for_gpu_frame_latency, RendererHandle renderer, int32_t frameBufferCount) {
	native_impl_render::wait_for_gpu_frame_latency(renderer, frameBufferCount);
	EndExportedFunc
}


