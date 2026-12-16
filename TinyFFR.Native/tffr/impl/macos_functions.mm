#import <QuartzCore/QuartzCore.h>
#import <Metal/Metal.h>

#include "utils_and_constants.h"

extern "C" void macos_mark_metal_layer_opaque(void* metalLayer) {
    CAMetalLayer* layer = (CAMetalLayer*) metalLayer;
    layer.opaque = YES;
}

extern "C" void macos_set_metal_layer_vsync(void* metalLayer, interop_bool enabled) {
    CAMetalLayer* layer = (CAMetalLayer*) metalLayer;
    layer.displaySyncEnabled = enabled ? YES : NO;
}

extern "C" void* macos_create_metal_shared_event() {
    id<MTLDevice> device = MTLCreateSystemDefaultDevice();
    if (device == nil) return nullptr;
    id<MTLSharedEvent> sharedEvent = [device newSharedEvent];
    [device release];
    return (void*) sharedEvent;
}

extern "C" uint64_t macos_get_metal_shared_event_value(void* sharedEvent) {
    return ((id<MTLSharedEvent>) sharedEvent).signaledValue;
}

extern "C" void macos_set_metal_shared_event_value(void* sharedEvent, uint64_t value) {
    ((id<MTLSharedEvent>) sharedEvent).signaledValue = value;
}

#include "backend/platforms/PlatformMetal.h"
#include "backend/platforms/PlatformMetal-ObjC.h"
#import <IOSurface/IOSurface.h>

extern "C" void macos_importable_get_device_and_queue(void* platform, void** outDevice, void** outQueue) {
    @autoreleasepool {
        filament::backend::MetalDevice device {};
        filament::backend::MetalCommandQueue queue {};
        auto metalPlatform = static_cast<filament::backend::PlatformMetal*>(platform);
        metalPlatform->createDevice(device);
        metalPlatform->createCommandQueue(device, queue);
        *outDevice = (void*) device.device;
        *outQueue = (void*) queue.commandQueue;
    }
}

extern "C" void macos_release_object(void* object) {
    [(id) object release];
}

extern "C" void macos_retain_object(void* object) {
    [(id) object retain];
}

extern "C" void* macos_importable_create_iosurface_texture(void* device, IOSurfaceRef surface, uint32_t width, uint32_t height) {
    @autoreleasepool {
        MTLTextureDescriptor* descriptor = [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:MTLPixelFormatRGBA8Unorm width:width height:height mipmapped:NO];
        descriptor.usage = MTLTextureUsageShaderRead | MTLTextureUsageRenderTarget;
        descriptor.storageMode = MTLStorageModeShared;
        return (void*) [(id<MTLDevice>) device newTextureWithDescriptor:descriptor iosurface:surface plane:0];
    }
}

extern "C" void* macos_importable_create_display_texture(void* device, uint32_t width, uint32_t height) {
    @autoreleasepool {
        MTLTextureDescriptor* descriptor = [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:MTLPixelFormatRGBA8Unorm width:width height:height mipmapped:NO];
        descriptor.usage = MTLTextureUsageShaderRead | MTLTextureUsageRenderTarget;
        descriptor.storageMode = MTLStorageModePrivate;
        return (void*) [(id<MTLDevice>) device newTextureWithDescriptor:descriptor];
    }
}

extern "C" void* macos_importable_create_shared_event(void* device) {
    return (void*) [(id<MTLDevice>) device newSharedEvent];
}

extern "C" void macos_importable_clear_texture(void* queue, void* texture) {
    @autoreleasepool {
        id<MTLCommandBuffer> commandBuffer = [(id<MTLCommandQueue>) queue commandBuffer];
        MTLRenderPassDescriptor* pass = [MTLRenderPassDescriptor renderPassDescriptor];
        pass.colorAttachments[0].texture = (id<MTLTexture>) texture;
        pass.colorAttachments[0].loadAction = MTLLoadActionClear;
        pass.colorAttachments[0].storeAction = MTLStoreActionStore;
        pass.colorAttachments[0].clearColor = MTLClearColorMake(0.0, 0.0, 0.0, 0.0);
        id<MTLRenderCommandEncoder> encoder = [commandBuffer renderCommandEncoderWithDescriptor:pass];
        [encoder endEncoding];
        [commandBuffer commit];
        [commandBuffer waitUntilCompleted];
    }
}

extern "C" void* macos_importable_encode_latch(void* queue, void* displayTexture, void* copySourceTexture, void* const* events, uint64_t const* waitValues, uint64_t const* signalValues, uint32_t eventCount, uint32_t width, uint32_t height, interop_bool flip) {
    @autoreleasepool {
        id<MTLCommandBuffer> commandBuffer = [(id<MTLCommandQueue>) queue commandBuffer];
        for (uint32_t i = 0; i < eventCount; ++i) {
            [commandBuffer encodeWaitForEvent:(id<MTLSharedEvent>) events[i] value:waitValues[i]];
        }
        if (copySourceTexture != nullptr) {
            id<MTLBlitCommandEncoder> blit = [commandBuffer blitCommandEncoder];
            id<MTLTexture> source = (id<MTLTexture>) copySourceTexture;
            id<MTLTexture> destination = (id<MTLTexture>) displayTexture;
            if (flip) {
                for (uint32_t row = 0; row < height; ++row) {
                    [blit copyFromTexture:source sourceSlice:0 sourceLevel:0 sourceOrigin:MTLOriginMake(0, row, 0) sourceSize:MTLSizeMake(width, 1, 1)
                        toTexture:destination destinationSlice:0 destinationLevel:0 destinationOrigin:MTLOriginMake(0, height - 1U - row, 0)];
                }
            }
            else {
                [blit copyFromTexture:source sourceSlice:0 sourceLevel:0 sourceOrigin:MTLOriginMake(0, 0, 0) sourceSize:MTLSizeMake(width, height, 1)
                    toTexture:destination destinationSlice:0 destinationLevel:0 destinationOrigin:MTLOriginMake(0, 0, 0)];
            }
            [blit endEncoding];
        }
        for (uint32_t i = 0; i < eventCount; ++i) {
            [commandBuffer encodeSignalEvent:(id<MTLSharedEvent>) events[i] value:signalValues[i]];
        }
        [commandBuffer commit];
        return (void*) [commandBuffer retain];
    }
}

extern "C" void macos_importable_wait_command_buffer(void* commandBuffer) {
    [(id<MTLCommandBuffer>) commandBuffer waitUntilCompleted];
}

extern "C" void macos_importable_debug_produce(void* device, void* queue, void* texture, void* event, uint64_t waitValue, uint64_t signalValue, uint8_t const* pixels, uint32_t width, uint32_t height) {
    @autoreleasepool {
        auto const byteCount = static_cast<NSUInteger>(width) * height * 4U;
        id<MTLBuffer> staging = [(id<MTLDevice>) device newBufferWithBytes:pixels length:byteCount options:MTLResourceStorageModeShared];
        id<MTLCommandBuffer> commandBuffer = [(id<MTLCommandQueue>) queue commandBuffer];
        [commandBuffer encodeWaitForEvent:(id<MTLSharedEvent>) event value:waitValue];
        id<MTLBlitCommandEncoder> blit = [commandBuffer blitCommandEncoder];
        [blit copyFromBuffer:staging sourceOffset:0 sourceBytesPerRow:width * 4U sourceBytesPerImage:byteCount sourceSize:MTLSizeMake(width, height, 1)
            toTexture:(id<MTLTexture>) texture destinationSlice:0 destinationLevel:0 destinationOrigin:MTLOriginMake(0, 0, 0)];
        [blit endEncoding];
        [commandBuffer encodeSignalEvent:(id<MTLSharedEvent>) event value:signalValue];
        [commandBuffer commit];
        [commandBuffer waitUntilCompleted];
        [staging release];
    }
}
