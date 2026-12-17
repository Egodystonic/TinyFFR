---
title: Other Frameworks / Libs
description: An overview of how to integrate TinyFFR with UI frameworks, engines, and other hosts that TinyFFR doesn't provide an integration for.
---

<div class="grid cards" markdown>

-   :chestnut:{ : style="margin-right:0.3em" } __In a nutshell...__

    * TinyFFR provides a generic API to allow it to be integrated with any third-party library/framework/application. :material-arrow-right: [Overview](#overview)
    * Frames can be handed to the framework either by copying them via the CPU and/or by sharing them on the GPU. :material-arrow-right: [Getting Frames out of TinyFFR](#getting-frames-out-of-tinyffr)
    * It's also possible to do the inverse (e.g. import frames from another library/application). :material-arrow-right: [Importing Frames in to TinyFFR](#importing-frames-in-to-tinyffr)

</div>

## Overview

TinyFFR provides ready-made integrations for [ImGui](imgui_integration.md), [NoesisGUI](noesis_integration.md), [Avalonia](avalonia_integration.md), [WPF](wpf_integration.md), and [WinForms](winforms_integration.md).

Any other framework or library can still display TinyFFR's output and/or provide rendered input to TinyFFR by following the same approach those integrations take. 

???+ tip "Go see how we did it..."
	Don't forget! TinyFFR is source-available, so you can see the code behind any of the official integrations as a starting point: [:simple-github: Integrations Source Tree](https://github.com/Egodystonic/TinyFFR/tree/main/Integrations).

## Getting Frames out of TinyFFR

### CPU Copy

Render in to a [`RenderOutputBuffer`](capturing_render_output.md#render-output-buffers), [read each frame back](capturing_render_output.md#reading-frames) on the CPU, and copy its pixels in to your framework's bitmap/image type for display.

This is the simplest approach, works on every platform and GPU, and requires no native interop; but every frame is copied from the GPU to the CPU and (usually) uploaded back to the GPU again by your framework, which costs CPU time and memory bandwidth, particularly at high resolutions. It's recommended to start here even if you intend to support GPU sharing later becuase you'll probably want a CPU-copy-based fallback anyway.

:material-arrow-right: [Capturing Render Output](capturing_render_output.md)

### GPU Sharing

If your framework (or the graphics API it renders with) can import native GPU images, frames can instead be shared with it directly on the GPU, without ever being copied. Typical examples are frameworks that render with Vulkan (and support external memory), Direct3D 11 or 9Ex (and support shared textures), Metal (and support `IOSurface`s), or OpenGL/ANGLE (and support the relevant memory-sharing extensions).

To do this, render in to an `ExportableRenderSurface` instead of a buffer, import its images in to your framework, and then take, display, and return the latest rendered image each frame. This requires calling your framework's/graphics API's native interop directly and synchronizing access to the images correctly, so it's considerably more involved than the CPU approach.

Because GPU sharing depends on the platform, the GPU, and the framework's rendering mode, it isn't always available. A robust integration uses it where it can and falls back to the CPU approach otherwise (e.g. when `TryCreateExportableRenderSurface()` returns `null`, when the framework can't import the surface's handle type, or when TinyFFR and the framework are using different GPUs). TinyFFR uses this dual/hybrid approach for WPF and Avalonia.

:material-arrow-right: [Exporting Render Output](exporting_render_output.md)

## Importing Frames in to TinyFFR

### CPU Copy

If your external library/application can export rendered data via CPU copy, you can create a [writable texture](writable_textures.md) and overwrite its texels each frame with the newest output.

This is the simplest approach, but is also the slowest, requiring a CPU copy each frame. It's recommended to start here even if you intend to support GPU sharing later becuase you'll probably want a CPU-copy-based fallback anyway.

### GPU Sharing

GPU sharing is the highest-performance option: When another library or graphics API renders something you want to display *inside* TinyFFR (e.g. a UI library drawing an interface over your scene, a video decoder, or another renderer), it can render directly in to the images of an `ImportableRenderSurface`. TinyFFR then shows the newest frame in a `Texture` that can be used in materials, on canvas images, etc., without the frame ever being copied via the CPU.

The other library (i.e. the producer lib) imports the surface's images once, then for each new frame acquires an image, renders in to it, and presents it. As with exporting, this requires native interop and correct synchronization, so a robust integration falls back to uploading each frame in to a [writable texture](writable_textures.md) when GPU sharing isn't available (e.g. when `TryCreateImportableRenderSurface()` returns `null`, or when the producer can't use the same GPU as TinyFFR). TinyFFR uses this dual/hybrid approach for its [NoesisGUI integration](noesis_integration.md).

:material-arrow-right: [Importing Render Output](importing_render_output.md)
