// Starts TinyFFR in a web page. This file is served from _content/Egodystonic.TinyFFR.Web/, hence the path to dotnet.js.
//
// In order, startTinyFfr() (at the bottom):
//   1. asks the browser for a WebGPU device
//   2. adjusts that device to work around browser differences
//   3. starts the .NET runtime and hands it the device
//   4. calls in to C# once per displayed frame, and runs the app's Main()
import { dotnet } from '../../_framework/dotnet.js';

// The native code looks up the element to draw to by this id ("#canvas"), so it can not be changed from here.
const RequiredCanvasId = 'canvas';

// Rewrites e.g. "var<immediate> constants : Constants;" to "const constants : Constants = Constants();".
//
// Immediates are small values that can be passed to a shader without a buffer. Not every browser supports them, and one that
// does not will reject the whole shader. Fixing them at zero is only correct because Filament uses them solely for
// morph targets, which TinyFFR never sets up. If TinyFFR ever adds morph targets, this must change.
function replaceImmediatesWithZeroConstants(wgsl) {
	return wgsl.replace(/var<immediate>\s+(\w+)\s*:\s*(\w+)\s*;/g, 'const $1 : $2 = $2();');
}

// Rewrites e.g. "@id(1) override x : i32 = 5;" to "const x : i32 = 5;".
//
// Overrides are shader constants whose value can be chosen when a pipeline is created. Filament never uses that ability: it
// writes the final value in to the shader text itself. So a plain constant means the same, and it also works in places
// where Firefox does not accept an override.
function replaceOverridesWithConstants(wgsl) {
	return wgsl.replace(/(?:@id\(\d+\)\s*)?\boverride\b/g, 'const');
}

// Applies the rewrites above to every shader, by replacing the device's createShaderModule function with one that edits the
// shader text first.
function makeShadersPortableAcrossBrowsers(device) {
	const areImmediatesSupported = navigator.gpu.wgslLanguageFeatures.has('immediate_address_space');
	const createShaderModule = device.createShaderModule.bind(device);
	device.createShaderModule = descriptor => {
		let code = replaceOverridesWithConstants(descriptor.code);
		if (!areImmediatesSupported) code = replaceImmediatesWithZeroConstants(code);
		return createShaderModule({ ...descriptor, code });
	};
}

// Makes the device return an existing sampler, texture view or bind group when asked for one identical to it.
//
// A bind group is the set of buffers, textures and samplers a draw call uses. Filament creates dozens of new ones per frame,
// nearly all identical to those of the previous frame. Firefox only releases their memory when JavaScript's garbage
// collector runs, which can be too late: GPU memory grew every frame until the browser took the device away.
function reuseIdenticalBindings(device) {
	// The browser's own functions, which are still needed whenever there is nothing to reuse.
	const createSampler = device.createSampler.bind(device);
	const createTexture = device.createTexture.bind(device);
	const createBindGroup = device.createBindGroup.bind(device);
	const samplers = new Map();
	const bindGroups = new Map();
	// Gives each WebGPU object a number, so that objects can be part of a text key. A WeakMap does not keep the objects alive.
	const objectIds = new WeakMap();
	let lastObjectId = 0;

	const getObjectId = object => {
		let id = objectIds.get(object);
		if (id === undefined) objectIds.set(object, id = ++lastObjectId);
		return id;
	};
	// For samplers and texture views, whose descriptors are plain data and can be used as the key directly.
	const getOrCreate = (cache, descriptor, create) => {
		const key = JSON.stringify(descriptor ?? {});
		let result = cache.get(key);
		if (!result) cache.set(key, result = create(descriptor));
		return result;
	};
	// For bind group entries, which refer to other WebGPU objects. The resource is either part of a buffer, or a sampler/texture view.
	const getResourceKey = resource => resource.buffer
		? `${getObjectId(resource.buffer)},${resource.offset ?? 0},${resource.size ?? ''}`
		: `${getObjectId(resource)}`;

	// Removes the key of a bind group once the bind group itself has been garbage collected, or the map would grow forever.
	// The check is needed because a new bind group may have been stored under the same key in the meantime.
	const collectedBindGroups = new FinalizationRegistry(key => {
		if (!bindGroups.get(key)?.deref()) bindGroups.delete(key);
	});

	// There are only ever a few different samplers, so they are kept for as long as the page is open.
	device.createSampler = descriptor => getOrCreate(samplers, descriptor, createSampler);
	// Each texture gets its own collection of views, which goes away along with the texture.
	device.createTexture = textureDescriptor => {
		const texture = createTexture(textureDescriptor);
		const createView = texture.createView.bind(texture);
		const views = new Map();
		texture.createView = viewDescriptor => getOrCreate(views, viewDescriptor, createView);
		return texture;
	};
	// Bind groups are held through a WeakRef, so that this cache does not keep them (and the textures and buffers they use) in
	// memory once Filament has released them.
	device.createBindGroup = descriptor => {
		let key = `${getObjectId(descriptor.layout)}`;
		for (const entry of descriptor.entries) key += `|${entry.binding}:${getResourceKey(entry.resource)}`;
		let bindGroup = bindGroups.get(key)?.deref();
		if (!bindGroup) {
			bindGroup = createBindGroup(descriptor);
			bindGroups.set(key, new WeakRef(bindGroup));
			collectedBindGroups.register(bindGroup, key);
		}
		return bindGroup;
	};
}

// Asks the browser for a WebGPU device, or throws an error that explains why there is none.
async function requestWebGpuDevice() {
	// Browsers only offer WebGPU on HTTPS pages and localhost.
	if (!window.isSecureContext) throw new Error('WebGPU needs a secure context.');
	if (!navigator.gpu) throw new Error('WebGPU is not available in this browser.');
	// Prefer the fast GPU on machines that have two (e.g. laptops), but accept any.
	const adapter = await navigator.gpu.requestAdapter({ powerPreference: 'high-performance' })
		?? await navigator.gpu.requestAdapter();
	// A compatibility-mode adapter lacks features TinyFFR needs. It is only requested here to give a more helpful error.
	if (!adapter) {
		const compatibilityAdapter = await navigator.gpu.requestAdapter({ featureLevel: 'compatibility' });
		if (compatibilityAdapter) {
			throw new Error(
				'Only a WebGPU compatibility-mode adapter is available (no core WebGPU adapter).'
			);
		}
		throw new Error(
			'No WebGPU adapter was found. The browser exposes WebGPU but refused to hand out a GPU ' +
			'(usually a blocklisted GPU/driver or disabled hardware acceleration).'
		);
	}
	console.info('TinyFFR: WebGPU adapter', adapter.info?.vendor, adapter.info?.architecture, adapter.info?.description);
	// By default a device only gets WebGPU's minimum guaranteed limits and no optional features, even on a powerful GPU. Ask for
	// everything this one offers, so that Filament can use e.g. larger textures and compressed texture formats.
	const requiredLimits = {};
	for (const key in adapter.limits) requiredLimits[key] = adapter.limits[key];
	return adapter.requestDevice({ requiredFeatures: [...adapter.features], requiredLimits });
}

// Starts TinyFFR, the .NET runtime and the app's Main(). Call this only once per page.
//
// Options (all optional):
//   canvas:           the element to draw to; its id must be "canvas". Looked up by that id if left out.
//   onStatus:         function that receives progress and failure messages as text.
//   configureRuntime: function that receives .NET's runtime builder, to change settings before the runtime starts.
//
// Returns the .NET runtime, and a promise for Main() that settles when the app ends or fails.
export async function startTinyFfr(options = {}) {
	const onStatus = options.onStatus ?? (() => { });
	const canvas = options.canvas ?? document.getElementById(RequiredCanvasId);
	if (!canvas) throw new Error(`TinyFFR needs a <canvas id="${RequiredCanvasId}"> element on the page.`);
	if (canvas.id !== RequiredCanvasId) throw new Error(`TinyFFR currently requires its canvas element to have id="${RequiredCanvasId}".`);

	onStatus('Requesting WebGPU device...');
	// The device has to be ready before .NET starts: browsers only provide one asynchronously, but Filament expects to get it
	// straight away.
	const device = await requestWebGpuDevice();
	makeShadersPortableAcrossBrowsers(device);
	reuseIdenticalBindings(device);
	// The device can be lost at any time (e.g. a driver restart or running out of memory). Other errors are usually mistakes in
	// how WebGPU is used; without the listener they would be easy to miss.
	device.lost.then(info => onStatus(`WebGPU device lost: ${info.message}`));
	device.addEventListener('uncapturederror', e => console.error('TinyFFR: WebGPU error:', e.error.message));

	onStatus('Starting .NET runtime...');
	// SDL picks up the canvas, and Filament picks up the device, from this configuration.
	let builder = dotnet.withModuleConfig({ canvas, preinitializedWebGPUDevice: device });
	if (options.configureRuntime) builder = options.configureRuntime(builder) ?? builder;
	const runtime = await builder.create();

	// Calls the C# method BrowserLoopDriver.Tick() each time the browser is about to draw a frame, which is what advances every loop.
	const webExports = await runtime.getAssemblyExports('TinyFFR.Web');
	const tick = webExports.Egodystonic.TinyFFR.Web.BrowserLoopDriver.Tick;
	const frame = timestamp => {
		try {
			tick(timestamp);
		}
		// An exception from one frame is reported, but does not stop the frames after it.
		catch (e) {
			console.error('TinyFFR: unhandled exception in browser loop tick:', e);
		}
		requestAnimationFrame(frame);
	};
	requestAnimationFrame(frame);

	onStatus('Running');
	// Main() is deliberately not awaited: it usually runs for as long as the app does, and the caller needs the runtime now.
	// The promise is returned so that the caller can still wait for it.
	const main = runtime.runMain();
	main.catch(e => {
		console.error('TinyFFR: unhandled exception in Main:', e);
		onStatus(`Failed: ${e?.message ?? e}`);
	});
	return { runtime, main };
}
