---
title: Importing Render Output
description: Information on how to display frames rendered by another graphics API or library inside TinyFFR directly on the GPU, without copying them via the CPU.
---

<div class="grid cards" markdown>

-   :chestnut:{ : style="margin-right:0.3em" } __In a nutshell...__

    * An `ImportableRenderSurface` is a small set of GPU images that another lib renders in to directly; TinyFFR can then use them as a `Texture` without copying them via the CPU. :material-arrow-right: [Importable Render Surfaces](#importable-render-surfaces)
    * The producer imports the surface's images once, then for each new frame acquires an image, renders in to it, and presents it. :material-arrow-right: [Importing Images](#importing-images), [Acquiring & Presenting Images](#acquiring-presenting-images)

</div>

## Importable Render Surfaces

Usually, showing something rendered by another library/framework/app inside TinyFFR means having that third-party producer render output to a CPU buffer before uploading it again in to a [writable texture](writable_textures.md). That round trip costs CPU time, memory bandwidth, and latency on every frame.

An *importable render surface* (`ImportableRenderSurface`) avoids this. When using one, TinyFFR creates a small set of GPU images that are *shared* with another graphics API and retained solely on the GPU, so the producer can render directly in to them for TinyFFR to use directly.

This is the inverse of an [Exportable Render Surface](exporting_render_output.md) (which shares frames rendered *by* TinyFFR with something else). It's how TinyFFR's [NoesisGUI integration](noesis_integration.md#gpu-interop) displays its interface, and you only need this page if you're writing a producer of your own.

???+ warning "Native Interop & Synchronization Required"
	Shared images are handed over as raw operating-system/graphics-API handles (file descriptors, Direct3D shared handles, `IOSurfaceRef`s, etc.). Importing them requires using that graphics API directly, usually via P/Invoke or a binding library, and getting the synchronization described below right. 
	
	If you don't need the performance, upload each frame in to a [writable texture](writable_textures.md) instead.

## Creating a Surface

```csharp
var surface = factory.RendererBuilder.TryCreateImportableRenderSurface((1920, 1080)); // (1)!
if (surface == null) {
	// Not supported on this platform/device: Fall back to a writable texture instead
}
```

1.	Asks for a 1920x1080 surface whose images can be shared with this operating system's default handle type.

<span class="def-icon">:material-code-block-parentheses:</span> `factory.RendererBuilder.TryCreateImportableRenderSurface(dimensions, name)`

:   Creates a surface of the given size in pixels (each dimension must be between `1` and `32,768`). 

	Returns `null` if the current platform or GPU can not share images with the requested handle type (e.g. because the rendering backend in use can't import images). Invalid arguments (e.g. out-of-range dimensions) still throw an exception as usual.

<span class="def-icon">:material-code-block-parentheses:</span> `factory.RendererBuilder.TryCreateImportableRenderSurface(config)`

:   As above, but takes an `ImportableRenderSurfaceCreationConfig`:

	<span class="def-icon">:material-card-bulleted-outline:</span> `Dimensions`

	:   The size of the surface's images in pixels. Defaults to 960x540.

	<span class="def-icon">:material-card-bulleted-outline:</span> `RequiredImageHandleType`

	:   The kind of handle the images must be shared as; i.e. the kind your producer can import (see below). Defaults to `ImportableRenderSurfaceCreationConfig.DefaultImageHandleTypeForCurrentOperatingSystem`.

	<span class="def-icon">:material-card-bulleted-outline:</span> `ImagesStoreRowsTopToBottom`

	:   Whether your producer stores the top row of each image first. Set this to match the API you render with so that the image displays the right way up: OpenGL stores the bottom row first (leave this `false`, the default), whereas Direct3D, Metal, and Vulkan store the top row first (set it to `true`).

	<span class="def-icon">:material-card-bulleted-outline:</span> `Name`

	:   An optional name for the surface.

Unlike an exportable surface, the size of an importable surface can't be changed. To resize, create a new surface (see [Resizing & Disposal](#resizing-disposal)).

### Handle Types

Each `ImportableRenderSurfaceImageHandleType` is specific to one platform, and determines both what kind of handle the images are shared as, and how access to them must be synchronized (the surface's `ImportableRenderSurfaceSyncKind`, see [Synchronization](#synchronization)):

| Handle Type                  | Platform | Shared As                                                          | Pixel Format | Sync Kind                              |
| :--------------------------- | :------- | :----------------------------------------------------------------- | :----------- | :------------------------------------- |
| `VulkanOpaqueFileDescriptor` | Linux    | Vulkan opaque POSIX file descriptors (image memory and semaphores) | RGBA8        | `VulkanOpaqueFileDescriptorSemaphores` |
| `D3D11TextureNtHandle`       | Windows  | NT handle to a Direct3D 11 texture with a DXGI keyed mutex         | BGRA8        | `DxgiKeyedMutex`                       |
| `IOSurfaceRef`               | macOS    | `IOSurfaceRef` (plus one `MTLSharedEvent` per image)               | RGBA8        | `MetalSharedEventTimeline`             |

The defaults are `D3D11TextureNtHandle` on Windows, `IOSurfaceRef` on macOS, and `VulkanOpaqueFileDescriptor` on Linux.

The surface's texture samples each image's values exactly as your producer wrote them, as linear data (i.e. with no sRGB conversion).

## Displaying the Surface

Each surface provides a texture that always shows the newest frame your producer has presented. This example assumes you're importing a UI-framework's renders (e.g. like Noesis):

```csharp
using var uiTexture = surface.Value.CreateDynamicTexture(); // (1)!
using var uiMaterial = factory.MaterialBuilder.CreateLightingIgnoringMaterial(uiTexture); // (2)!
using var uiScreen = factory.ObjectBuilder.CreateQuadInstance(quadMesh, uiMaterial, position: screenPosition, size: (1.6f, 0.9f)); // (3)!
scene.Add(uiScreen);
```

1.	Creates a texture that always shows the newest frame presented to `surface`.

2.	Uses the texture in a [lighting-ignoring material](lighting_ignoring_materials.md), so the "screen" glows regardless of the scene's lighting.

3.	Shows the material on a [quad](quads.md) in the scene.

<span class="def-icon">:material-code-block-parentheses:</span> `CreateDynamicTexture()`

:   Returns a `Texture` showing the newest image presented to the surface. It doesn't need to be recreated or refreshed ever. Until the first image is presented, it is fully transparent black.

Just like the dynamic textures created by [render output buffers](capturing_render_output.md#using-a-buffer-as-a-texture) it can be used anywhere a normal texture can (including [materials](creating_materials.md), [canvas images](canvas_scenes.md), even in [ImGui images](imgui_integration.md#rendering-to-an-imgui-image)).

* The surface owns its texture: Disposing the surface disposes the texture too (see [Resource Dependencies](resource_dependencies.md)), so the surface can't be disposed while something is still using the texture.
* The texture can't be written to (e.g. with `OverwriteTexels()`); present a new image to the surface instead.

The surface has the following other members:

<span class="def-icon">:material-card-bulleted-outline:</span> `Dimensions`

:   The size of the surface's images (and its texture) in pixels.

<span class="def-icon">:material-card-bulleted-outline:</span> `Capabilities`

:   The surface's `ImageHandleType` and `SyncKind`.

<span class="def-icon">:material-card-bulleted-outline:</span> `ImageCount`

:   How many images the producer cycles through. Valid image indices are `0` to `ImageCount - 1`.

<span class="def-icon">:material-card-bulleted-outline:</span> `ImagesStoreRowsTopToBottom`

:   The value passed in the creation config.

### Matching the GPU

On machines with more than one GPU (e.g. laptops with both an integrated and a dedicated GPU), your producer must be using the same GPU as TinyFFR, or importing the images will fail (or misbehave). Compare TinyFFR's GPU against your own before importing anything:

<span class="def-icon">:material-code-block-parentheses:</span> `CopyDeviceUuid(destination)`

:   Writes the 16-byte UUID of the GPU TinyFFR renders with in to `destination`. Compare this with your Vulkan device's `VkPhysicalDeviceIDProperties.deviceUUID` (or OpenGL's `GL_DEVICE_UUID_EXT`). All zeroes are written where the platform provides no UUID (e.g. macOS).

<span class="def-icon">:material-code-block-parentheses:</span> `CopyDriverUuid(destination)`

:   Writes the 16-byte UUID of the GPU driver TinyFFR renders with in to `destination`. Compare this with your Vulkan device's `VkPhysicalDeviceIDProperties.driverUUID` (or OpenGL's `GL_DRIVER_UUID_EXT`). Sharing `VulkanOpaqueFileDescriptor` images requires both the device and driver UUIDs to match. All zeroes are written where the platform provides no UUID.

<span class="def-icon">:material-code-block-parentheses:</span> `TryCopyDeviceLuid(destination)`

:   Writes the 8-byte LUID of the graphics adapter TinyFFR renders with in to `destination`, and returns `true`; or returns `false` if the platform provides no LUID (currently only Windows does). Compare this with your DXGI adapter's `DXGI_ADAPTER_DESC1.AdapterLuid`.

`IOSurfaceRef`s are shared system-wide on macOS, so there's nothing to match there.

## Importing Images

Your producer should import every one of the surface's images once, before rendering anything:

<span class="def-icon">:material-code-block-parentheses:</span> `ExtractImage(index)`

:   Exports the handles for the image at `index` as an `ImportableRenderSurfaceImage`:

	<span class="def-icon">:material-card-bulleted-outline:</span> `ImageHandle`

	:   The handle to the image's memory/texture/surface.

	<span class="def-icon">:material-card-bulleted-outline:</span> `ImageSizeBytes`

	:   The size of the image's underlying memory allocation in bytes (needed when importing Vulkan memory).

	<span class="def-icon">:material-card-bulleted-outline:</span> `IsDedicatedAllocation`

	:   Whether the image's memory is a dedicated allocation. If `true`, you must import it as one (e.g. with `VkMemoryDedicatedAllocateInfo` in Vulkan, or by setting `GL_DEDICATED_MEMORY_OBJECT_EXT` on the memory object in OpenGL).

	<span class="def-icon">:material-card-bulleted-outline:</span> `ReadySemaphoreHandle` / `ReleasedSemaphoreHandle`

	:   The handles to the image's synchronization objects, for the sync kinds that use them (see [Synchronization](#synchronization)). Otherwise these are `default`.

	The handles are `ResourceHandle`s; use their `AsInteger` or `AsPointer` property to get the raw value to pass to your graphics API.

### Handle Ownership

Every call to `ExtractImage()` creates *new* handles, and your producer owns them. What you must do with them once you've imported an image depends on how your importer treats them:

* **Importers that take ownership** of the handles they successfully import must be left to close them. Closing them yourself as well would close them twice. For example, Vulkan (`vkImportMemoryFdKHR`, `vkImportSemaphoreFdKHR`) and OpenGL (`glImportMemoryFdEXT`, `glImportSemaphoreFdEXT`) take ownership of file descriptors they import successfully. If an import *fails*, ownership is not transferred, and you must close the handle yourself.
* **Importers that only open or reference the handle** leave you owning it, so you must close it once the import has finished. For example, Direct3D 11's `OpenSharedResource1()` opens a texture from an NT handle but does not close the handle, and macOS objects such as `IOSurfaceRef` and `MTLSharedEvent` are reference-counted, so an importer retains its own reference.

Check your importer's documentation for which applies. Handles that are neither handed over nor closed are leaked.

To close a handle:

<span class="def-icon">:material-code-block-parentheses:</span> `surface.CloseExportedHandle(exportedHandle)`

:   Closes/releases an exported handle in the way appropriate to the surface's handle type (closing the file descriptor or NT handle, or releasing the retained Core Foundation object). Note that `default` handles are ignored, so it's safe to pass every handle of an `ImportableRenderSurfaceImage` regardless of sync kind.

## Acquiring & Presenting Images

Once your producer has imported the surface's images, each time it has a new frame to show it acquires an image, renders in to it, and presents it:

<span class="def-icon">:material-code-block-parentheses:</span> `TryAcquireNextImage(out index, out mustWaitForRelease)`

:   If an image is available, takes ownership of it, writes its index to `index`, and returns `true`. Returns `false` if every image is currently acquired or still waiting to be copied by TinyFFR; in that case, skip this frame and try again on the next one.

	`mustWaitForRelease` is used by the `VulkanOpaqueFileDescriptorSemaphores` sync kind (see below), and can be ignored for every other sync kind.

	TinyFFR won't use an acquired image until it is presented, so every image you acquire must eventually be presented (even if rendering it failed).

<span class="def-icon">:material-code-block-parentheses:</span> `TryAcquireNextImage(out index, out timelineWaitValue, out timelineSignalValue)`

:   As above, but instead outputs the timeline values needed for the `MetalSharedEventTimeline` sync kind (see below). For every other sync kind, both values are `0` and can be ignored.

<span class="def-icon">:material-code-block-parentheses:</span> `PresentImage(index, producerSignalledReady)`

:   Gives back an acquired image.

	Pass `producerSignalledReady: true` once your producer has submitted its rendering and performed its side of the synchronization (e.g. signalled the ready semaphore). TinyFFR then copies the image in to the surface's texture on the GPU (once your rendering has finished), so the texture shows the new frame in everything TinyFFR renders afterwards. If several images are presented before TinyFFR gets to copy any of them, only the newest is copied.

	Pass `false` if your producer didn't perform its side of the synchronization (e.g. because rendering failed), so that TinyFFR doesn't wait for a signal that will never arrive. The image is then simply made available to acquire again, and the texture keeps showing the previous frame.

	Presenting an image that isn't currently acquired throws an `InvalidOperationException`.

Because the texture keeps showing the last frame presented, your producer only needs to render (and present) when its output has actually changed.

### Synchronization

TinyFFR and your producer both run their GPU work independently, so access to each image must be synchronized. How depends on the surface's `Capabilities.SyncKind`:

<span class="def-icon">:material-card-bulleted-outline:</span> `VulkanOpaqueFileDescriptorSemaphores`

:   Each image has a pair of binary Vulkan semaphores, exported as opaque file descriptors (`ReadySemaphoreHandle` and `ReleasedSemaphoreHandle`). 

	If `TryAcquireNextImage()` output `mustWaitForRelease: true`, your producer's GPU work must wait on the *released* semaphore before writing to the image (`false` means there's nothing to wait for, and the semaphore must *not* be waited on). When it has finished writing, it must signal the *ready* semaphore. You can then present the image straight away.

	The image must be in the `VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL` layout (`GL_LAYOUT_TRANSFER_SRC_EXT` in OpenGL) whenever either semaphore is signalled. Vulkan producers must also transfer the image from/to the `VK_QUEUE_FAMILY_EXTERNAL` queue family around their use of it.

<span class="def-icon">:material-card-bulleted-outline:</span> `DxgiKeyedMutex`

:   The shared texture has a DXGI keyed mutex. Your producer must acquire it with key `ImportableRenderSurfaceCapabilities.ProducerKeyedMutexAcquireKey` (`0`) before writing to an acquired image, and release it with key `ImportableRenderSurfaceCapabilities.ProducerKeyedMutexReleaseKey` (`1`) when finished, before presenting the image.

<span class="def-icon">:material-card-bulleted-outline:</span> `MetalSharedEventTimeline`

:   Each image has an `MTLSharedEvent`, used as a timeline semaphore and exported as both `ReadySemaphoreHandle` and `ReleasedSemaphoreHandle` (each handle holds its own reference to the event, so close both). Acquire images with the overload that outputs timeline values.
	
	Before writing to the image, your producer's GPU work must wait for the event to reach `timelineWaitValue`. When it has finished writing, it must raise the event to `timelineSignalValue`.

## Example

The following example shows the shape of a complete producer. `MyGraphicsApi` and `MyImportedImage` stand in for your own graphics API: Import, synchronization, and rendering calls depend entirely on what you're integrating with.

```csharp
sealed class MyFrameProducer : IDisposable {
	readonly ImportableRenderSurface _surface;
	readonly MyImportedImage?[] _importedImages;

	public MyFrameProducer(ImportableRenderSurface surface) {
		Span<byte> deviceUuid = stackalloc byte[ImportableRenderSurfaceCapabilities.DeviceUuidLengthBytes];
		surface.CopyDeviceUuid(deviceUuid);
		if (!deviceUuid.SequenceEqual(MyGraphicsApi.DeviceUuid)) { // (1)!
			throw new InvalidOperationException("TinyFFR is rendering on a different GPU.");
		}

		_surface = surface;
		_importedImages = new MyImportedImage?[surface.ImageCount];
		for (var i = 0; i < surface.ImageCount; ++i) {
			var exportedImage = surface.ExtractImage(i);
			try {
				_importedImages[i] = MyGraphicsApi.ImportImage(
					exportedImage.ImageHandle.AsInteger,
					exportedImage.ImageSizeBytes,
					exportedImage.IsDedicatedAllocation,
					surface.Dimensions
				);
			}
			finally {
				surface.CloseExportedHandle(exportedImage.ImageHandle); // (2)!
				surface.CloseExportedHandle(exportedImage.ReadySemaphoreHandle);
				surface.CloseExportedHandle(exportedImage.ReleasedSemaphoreHandle);
			}
		}
	}

	public bool TryRenderFrame() { // (3)!
		if (!_surface.TryAcquireNextImage(out var index, out var mustWaitForRelease)) return false; // (4)!
		var image = _importedImages[index]!;

		try {
			if (mustWaitForRelease) MyGraphicsApi.WaitForRelease(image); // (5)!
			MyGraphicsApi.RenderInto(image);
			MyGraphicsApi.SignalReady(image);
		}
		catch {
			_surface.PresentImage(index, producerSignalledReady: false); // (6)!
			throw;
		}

		_surface.PresentImage(index, producerSignalledReady: true); // (7)!
		return true;
	}

	public void Dispose() {
		MyGraphicsApi.WaitForIdle(); // (8)!
		for (var i = 0; i < _importedImages.Length; ++i) {
			_importedImages[i]?.Dispose();
			_importedImages[i] = null;
		}
	}
}
```

1.	Makes sure the producer is on the same GPU as TinyFFR (see [Matching the GPU](#matching-the-gpu)). A real producer would more likely fall back to uploading CPU-side frames in to a [writable texture](writable_textures.md) here instead of throwing.

2.	Closes every handle exported for this image. This assumes `MyGraphicsApi.ImportImage()` doesn't take ownership of the handles: If it does (e.g. Vulkan or OpenGL importing file descriptors), only close the handles when the import fails (see [Handle Ownership](#handle-ownership)). Unused semaphore handles are `default`, which `CloseExportedHandle()` ignores.

3.	Call this whenever the producer has a new frame to show (e.g. once per frame, before rendering TinyFFR's scene). Like all TinyFFR API calls, it must be made on the primary thread.

4.	All images may be in use (e.g. if TinyFFR hasn't finished copying the previously presented images yet). In that case, the surface's texture carries on showing the previous frame; try again next frame.

5.	This is where the synchronization described in [Synchronization](#synchronization) goes: e.g. waiting on the released semaphore and then signalling the ready semaphore, or acquiring and releasing the keyed mutex, around your graphics API's rendering.

6.	Rendering failed, so the producer never signalled the image ready. Presenting it with `producerSignalledReady: false` gives it back without TinyFFR waiting for a signal that will never come.

7.	TinyFFR will now copy this image in to the surface's texture once the producer's rendering has finished.

8.	Make sure your graphics API has completely finished using the images before releasing them.

## Resizing & Disposal

The size of an importable surface is fixed. To resize, create a new surface at the new size (and a new producer for it). Keep displaying the old surface's texture until the new surface's first frame has been presented, then switch over to the new texture and dispose the old surface.

When shutting down, release your producer's imported images first, then dispose everything using the surface's texture (e.g. materials), and finally the surface:

```csharp
producer.Dispose();
uiScreen.Dispose();
uiMaterial.Dispose();
surface.Value.Dispose();
```
