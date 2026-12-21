import { dotnet } from '../../_framework/dotnet.js';

const RequiredCanvasId = 'canvas';

async function requestWebGpuDevice() {
	if (!window.isSecureContext) throw new Error('WebGPU needs a secure context: open the page via http://localhost or https.');
	if (!navigator.gpu) throw new Error('WebGPU is not available in this browser.');
	const adapter = await navigator.gpu.requestAdapter({ powerPreference: 'high-performance' })
		?? await navigator.gpu.requestAdapter();
	if (!adapter) {
		const compatibilityAdapter = await navigator.gpu.requestAdapter({ featureLevel: 'compatibility' });
		if (compatibilityAdapter) {
			throw new Error(
				'Only a WebGPU compatibility-mode adapter is available (no core WebGPU adapter). ' +
				'On Linux this usually means Chrome has Vulkan disabled, e.g. because it runs with --ozone-platform=wayland. ' +
				'Chrome: relaunch with --ozone-platform=x11 --enable-features=Vulkan and check chrome://gpu "Dawn Info" for a Vulkan adapter.'
			);
		}
		throw new Error(
			'No WebGPU adapter was found. The browser exposes WebGPU but refused to hand out a GPU ' +
			'(usually a blocklisted GPU/driver or disabled hardware acceleration). ' +
			'Chrome: check the "WebGPU" line in chrome://gpu; on Linux, enabling chrome://flags/#enable-unsafe-webgpu bypasses the blocklist.'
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
