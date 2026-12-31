import { dotnet } from '../../_framework/dotnet.js';

const RequiredCanvasId = 'canvas';

function replaceImmediatesWithZeroConstants(wgsl) {
	return wgsl.replace(/var<immediate>\s+(\w+)\s*:\s*(\w+)\s*;/g, 'const $1 : $2 = $2();');
}

function replaceOverridesWithConstants(wgsl) {
	return wgsl.replace(/(?:@id\(\d+\)\s*)?\boverride\b/g, 'const');
}

function makeShadersPortableAcrossBrowsers(device) {
	const areImmediatesSupported = navigator.gpu.wgslLanguageFeatures.has('immediate_address_space');
	const createShaderModule = device.createShaderModule.bind(device);
	device.createShaderModule = descriptor => {
		let code = replaceOverridesWithConstants(descriptor.code);
		if (!areImmediatesSupported) code = replaceImmediatesWithZeroConstants(code);
		return createShaderModule({ ...descriptor, code });
	};
}

function reuseIdenticalBindings(device) {
	const createSampler = device.createSampler.bind(device);
	const createTexture = device.createTexture.bind(device);
	const createBindGroup = device.createBindGroup.bind(device);
	const samplers = new Map();
	const bindGroups = new Map();
	const objectIds = new WeakMap();
	let lastObjectId = 0;

	const getObjectId = object => {
		let id = objectIds.get(object);
		if (id === undefined) objectIds.set(object, id = ++lastObjectId);
		return id;
	};
	const getOrCreate = (cache, descriptor, create) => {
		const key = JSON.stringify(descriptor ?? {});
		let result = cache.get(key);
		if (!result) cache.set(key, result = create(descriptor));
		return result;
	};
	const getResourceKey = resource => resource.buffer
		? `${getObjectId(resource.buffer)},${resource.offset ?? 0},${resource.size ?? ''}`
		: `${getObjectId(resource)}`;

	const collectedBindGroups = new FinalizationRegistry(key => {
		if (!bindGroups.get(key)?.deref()) bindGroups.delete(key);
	});

	device.createSampler = descriptor => getOrCreate(samplers, descriptor, createSampler);
	device.createTexture = textureDescriptor => {
		const texture = createTexture(textureDescriptor);
		const createView = texture.createView.bind(texture);
		const views = new Map();
		texture.createView = viewDescriptor => getOrCreate(views, viewDescriptor, createView);
		return texture;
	};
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

async function requestWebGpuDevice() {
	if (!window.isSecureContext) throw new Error('WebGPU needs a secure context.');
	if (!navigator.gpu) throw new Error('WebGPU is not available in this browser.');
	const adapter = await navigator.gpu.requestAdapter({ powerPreference: 'high-performance' })
		?? await navigator.gpu.requestAdapter();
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
	const requiredLimits = {};
	for (const key in adapter.limits) requiredLimits[key] = adapter.limits[key];
	return adapter.requestDevice({ requiredFeatures: [...adapter.features], requiredLimits });
}

export async function startTinyFfr(options = {}) {
	const onStatus = options.onStatus ?? (() => { });
	const canvas = options.canvas ?? document.getElementById(RequiredCanvasId);
	if (!canvas) throw new Error(`TinyFFR needs a <canvas id="${RequiredCanvasId}"> element on the page.`);
	if (canvas.id !== RequiredCanvasId) throw new Error(`TinyFFR currently requires its canvas element to have id="${RequiredCanvasId}".`);

	onStatus('Requesting WebGPU device...');
	const device = await requestWebGpuDevice();
	makeShadersPortableAcrossBrowsers(device);
	reuseIdenticalBindings(device);
	device.lost.then(info => onStatus(`WebGPU device lost: ${info.message}`));
	device.addEventListener('uncapturederror', e => console.error('TinyFFR: WebGPU error:', e.error.message));

	onStatus('Starting .NET runtime...');
	let builder = dotnet.withModuleConfig({ canvas, preinitializedWebGPUDevice: device });
	if (options.configureRuntime) builder = options.configureRuntime(builder) ?? builder;
	const runtime = await builder.create();

	const webExports = await runtime.getAssemblyExports('TinyFFR.Web');
	const tick = webExports.Egodystonic.TinyFFR.Web.BrowserLoopDriver.Tick;
	const frame = timestamp => {
		try {
			tick(timestamp);
		}
		catch (e) {
			console.error('TinyFFR: unhandled exception in browser loop tick:', e);
		}
		requestAnimationFrame(frame);
	};
	requestAnimationFrame(frame);

	onStatus('Running');
	const main = runtime.runMain();
	main.catch(e => {
		console.error('TinyFFR: unhandled exception in Main:', e);
		onStatus(`Failed: ${e?.message ?? e}`);
	});
	return { runtime, main };
}
