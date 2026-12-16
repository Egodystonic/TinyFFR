#include "pch.h"
#include "scene/native_impl_importable_surface.h"

#if defined(TFFR_MACOS)
#include "native_impl_init.h"
#include "filament/Engine.h"
#include "filament/Texture.h"
#include <CoreFoundation/CoreFoundation.h>
#include <CoreVideo/CoreVideo.h>
#include <IOSurface/IOSurface.h>
#include <cmath>
#include <cstring>
#include <vector>

extern "C" void macos_importable_get_device_and_queue(void* platform, void** outDevice, void** outQueue);
extern "C" void macos_release_object(void* object);
extern "C" void macos_retain_object(void* object);
extern "C" void* macos_importable_create_iosurface_texture(void* device, IOSurfaceRef surface, uint32_t width, uint32_t height);
extern "C" void* macos_importable_create_display_texture(void* device, uint32_t width, uint32_t height);
extern "C" void* macos_importable_create_shared_event(void* device);
extern "C" void macos_importable_clear_texture(void* queue, void* texture);
extern "C" void* macos_importable_encode_latch(void* queue, void* displayTexture, void* copySourceTexture, void* const* events, uint64_t const* waitValues, uint64_t const* signalValues, uint32_t eventCount, uint32_t width, uint32_t height, interop_bool flip);
extern "C" void macos_importable_wait_command_buffer(void* commandBuffer);
extern "C" void macos_importable_debug_produce(void* device, void* queue, void* texture, void* event, uint64_t waitValue, uint64_t signalValue, uint8_t const* pixels, uint32_t width, uint32_t height);

namespace {
	constexpr uint32_t BytesPerPixel = 4U;

	bool metal_backend_is_active() {
		return filament_engine != nullptr && filament_engine->getBackend() == filament::Engine::Backend::METAL;
	}

	void set_dictionary_int(CFMutableDictionaryRef dictionary, CFStringRef key, int64_t value) {
		auto number = CFNumberCreate(kCFAllocatorDefault, kCFNumberSInt64Type, &value);
		CFDictionarySetValue(dictionary, key, number);
		CFRelease(number);
	}

	IOSurfaceRef create_iosurface(uint32_t width, uint32_t height) {
		auto properties = CFDictionaryCreateMutable(kCFAllocatorDefault, 0, &kCFTypeDictionaryKeyCallBacks, &kCFTypeDictionaryValueCallBacks);
		set_dictionary_int(properties, kIOSurfaceWidth, width);
		set_dictionary_int(properties, kIOSurfaceHeight, height);
		set_dictionary_int(properties, kIOSurfaceBytesPerElement, BytesPerPixel);
		set_dictionary_int(properties, kIOSurfaceBytesPerRow, static_cast<int64_t>(IOSurfaceAlignProperty(kIOSurfaceBytesPerRow, width * BytesPerPixel)));
		set_dictionary_int(properties, kIOSurfacePixelFormat, kCVPixelFormatType_32RGBA);
		auto result = IOSurfaceCreate(properties);
		CFRelease(properties);
		ThrowIfNull(result, "Could not create IOSurface for importable surface image.");
		return result;
	}

	uint8_t to_unorm8(float v) {
		auto const clamped = v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v);
		return static_cast<uint8_t>(std::lround(clamped * 255.0f));
	}
}

struct importable_backend_surface {
	uint32_t width = 0;
	uint32_t height = 0;
	uint32_t imageCount = 0;
	bool imagesStoreRowsTopToBottom = false;
	void* device = nullptr;
	void* queue = nullptr;
	IOSurfaceRef surfaces[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT] = {};
	void* textures[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT] = {};
	void* events[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT] = {};
	void* displayTexture = nullptr;
	filament::Texture* filamentTexture = nullptr;
	void* lastLatchCommandBuffer = nullptr;
};

bool importable_surface_backend::get_support(int32_t handleType, int32_t* outSyncKind) {
	if (handleType != IMPORTABLE_SURFACE_HANDLE_TYPE_IOSURFACE_REF || !metal_backend_is_active()) return false;
	*outSyncKind = IMPORTABLE_SURFACE_SYNC_KIND_METAL_SHARED_EVENT_TIMELINE;
	return true;
}

void importable_surface_backend::get_device_ids(uint8_t* outDeviceUuid, uint8_t* outDriverUuid, uint8_t* outDeviceLuid, interop_bool* outLuidValid) { }

importable_backend_surface* importable_surface_backend::create(uint32_t width, uint32_t height, int32_t handleType, uint32_t imageCount, bool imagesStoreRowsTopToBottom, TextureHandle* outTexture) {
	ThrowIf(!metal_backend_is_active(), "Importable surfaces with this handle type require the Metal backend.");
	auto surface = new importable_backend_surface();
	surface->width = width;
	surface->height = height;
	surface->imageCount = imageCount;
	surface->imagesStoreRowsTopToBottom = imagesStoreRowsTopToBottom;
	try {
		filament_engine->flushAndWait();
		macos_importable_get_device_and_queue(filament_engine->getPlatform(), &surface->device, &surface->queue);
		ThrowIf(surface->device == nullptr || surface->queue == nullptr, "Could not access the Metal device used for rendering.");
		for (uint32_t i = 0; i < imageCount; ++i) {
			surface->surfaces[i] = create_iosurface(width, height);
			surface->textures[i] = macos_importable_create_iosurface_texture(surface->device, surface->surfaces[i], width, height);
			ThrowIfNull(surface->textures[i], "Could not create Metal texture for importable surface image.");
			surface->events[i] = macos_importable_create_shared_event(surface->device);
			ThrowIfNull(surface->events[i], "Could not create Metal shared event for importable surface image.");
		}
		surface->displayTexture = macos_importable_create_display_texture(surface->device, width, height);
		ThrowIfNull(surface->displayTexture, "Could not create Metal display texture for importable surface.");
		macos_importable_clear_texture(surface->queue, surface->displayTexture);
		macos_retain_object(surface->displayTexture);
		surface->filamentTexture = filament::Texture::Builder()
			.width(width)
			.height(height)
			.depth(1)
			.levels(1)
			.sampler(filament::Texture::Sampler::SAMPLER_2D)
			.format(filament::Texture::InternalFormat::RGBA8)
			.usage(filament::Texture::Usage::SAMPLEABLE)
			.import(reinterpret_cast<intptr_t>(surface->displayTexture))
			.build(*filament_engine);
		ThrowIfNull(surface->filamentTexture, "Could not create importable surface texture.");
		filament_engine->flushAndWait();
	}
	catch (...) {
		release_texture(surface);
		destroy(surface);
		throw;
	}
	*outTexture = surface->filamentTexture;
	return surface;
}

void importable_surface_backend::export_image_handles(importable_backend_surface* surface, uint32_t index, int64_t* outImageHandle, uint64_t* outImageSizeBytes, interop_bool* outIsDedicatedAllocation, int64_t* outReadyHandle, int64_t* outReleasedHandle) {
	CFRetain(surface->surfaces[index]);
	macos_retain_object(surface->events[index]);
	macos_retain_object(surface->events[index]);
	*outImageHandle = reinterpret_cast<int64_t>(surface->surfaces[index]);
	*outImageSizeBytes = IOSurfaceGetAllocSize(surface->surfaces[index]);
	*outIsDedicatedAllocation = interop_bool_false;
	*outReadyHandle = reinterpret_cast<int64_t>(surface->events[index]);
	*outReleasedHandle = reinterpret_cast<int64_t>(surface->events[index]);
}

void importable_surface_backend::close_handle(int32_t handleType, int64_t handle) {
	if (handleType != IMPORTABLE_SURFACE_HANDLE_TYPE_IOSURFACE_REF) return;
	CFRelease(reinterpret_cast<CFTypeRef>(handle));
}

void importable_surface_backend::submit_latch(importable_backend_surface* surface, importable_latch_slot const* slots, uint32_t slotCount) {
	void* events[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
	uint64_t waitValues[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
	uint64_t signalValues[IMPORTABLE_SURFACE_MAX_IMAGE_COUNT];
	void* copySource = nullptr;
	for (uint32_t i = 0; i < slotCount; ++i) {
		events[i] = surface->events[slots[i].index];
		waitValues[i] = slots[i].timelineWaitValue;
		signalValues[i] = slots[i].timelineSignalValue;
		if (slots[i].isCopySource) copySource = surface->textures[slots[i].index];
	}
	auto commandBuffer = macos_importable_encode_latch(surface->queue, surface->displayTexture, copySource, events, waitValues, signalValues, slotCount, surface->width, surface->height, surface->imagesStoreRowsTopToBottom ? interop_bool_true : interop_bool_false);
	if (surface->lastLatchCommandBuffer != nullptr) macos_release_object(surface->lastLatchCommandBuffer);
	surface->lastLatchCommandBuffer = commandBuffer;
}

void importable_surface_backend::release_texture(importable_backend_surface* surface) {
	if (surface->filamentTexture != nullptr) filament_engine->destroy(surface->filamentTexture);
	surface->filamentTexture = nullptr;
}

void importable_surface_backend::destroy(importable_backend_surface* surface) {
	if (surface->lastLatchCommandBuffer != nullptr) {
		macos_importable_wait_command_buffer(surface->lastLatchCommandBuffer);
		macos_release_object(surface->lastLatchCommandBuffer);
	}
	for (uint32_t i = 0; i < IMPORTABLE_SURFACE_MAX_IMAGE_COUNT; ++i) {
		if (surface->textures[i] != nullptr) macos_release_object(surface->textures[i]);
		if (surface->events[i] != nullptr) macos_release_object(surface->events[i]);
		if (surface->surfaces[i] != nullptr) CFRelease(surface->surfaces[i]);
	}
	if (surface->displayTexture != nullptr) macos_release_object(surface->displayTexture);
	delete surface;
}

void importable_surface_backend::debug_produce(importable_backend_surface* surface, uint32_t index, bool mustWaitForRelease, uint64_t timelineWaitValue, uint64_t timelineSignalValue, float const* firstHalfColor, float const* secondHalfColor) {
	std::vector<uint8_t> pixels(static_cast<size_t>(surface->width) * surface->height * BytesPerPixel);
	for (uint32_t row = 0; row < surface->height; ++row) {
		auto const color = row < surface->height / 2U ? firstHalfColor : secondHalfColor;
		uint8_t const texel[4] { to_unorm8(color[0]), to_unorm8(color[1]), to_unorm8(color[2]), to_unorm8(color[3]) };
		for (uint32_t x = 0; x < surface->width; ++x) std::memcpy(pixels.data() + (static_cast<size_t>(row) * surface->width + x) * BytesPerPixel, texel, BytesPerPixel);
	}
	macos_importable_debug_produce(surface->device, surface->queue, surface->textures[index], surface->events[index], timelineWaitValue, timelineSignalValue, pixels.data(), surface->width, surface->height);
}

#endif
