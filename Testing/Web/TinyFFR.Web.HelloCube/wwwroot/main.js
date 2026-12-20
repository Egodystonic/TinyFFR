import { dotnet } from './_framework/dotnet.js';

const status = document.getElementById('status');
const canvas = document.getElementById('canvas');

function setStatus(text) {
	status.textContent = text;
	window.tffrStatus = text;
}

async function requestWebGpuDevice() {
	if (!window.isSecureContext) throw new Error('WebGPU needs a secure context: open the page via http://localhost or https.');
	if (!navigator.gpu) throw new Error('WebGPU is not available in this browser.');
	const adapter = await navigator.gpu.requestAdapter({ powerPreference: 'high-performance' })
		?? await navigator.gpu.requestAdapter();
	if (!adapter) {
		const compatibilityAdapter = await navigator.gpu.requestAdapter({ featureLevel: 'compatibility' });
		if (compatibilityAdapter) {
			throw new Error(
				'Only a WebGPU compatibility-mode adapter is available (no core WebGPU adapter).\n' +
				'On Linux this usually means Chrome has Vulkan disabled, e.g. because it runs with --ozone-platform=wayland.\n' +
				'Chrome: relaunch with --ozone-platform=x11 --enable-features=Vulkan and check chrome://gpu "Dawn Info" for a Vulkan adapter.'
			);
		}
		throw new Error(
			'No WebGPU adapter was found.\n' +
			'The browser exposes WebGPU but refused to hand out a GPU (usually a blocklisted GPU/driver or disabled hardware acceleration).\n' +
			'Chrome: check the "WebGPU" line in chrome://gpu; on Linux, enabling chrome://flags/#enable-unsafe-webgpu bypasses the blocklist.'
		);
	}
	console.info('WebGPU adapter:', adapter.info?.vendor, adapter.info?.architecture, adapter.info?.description);
	const requiredLimits = {};
	for (const key in adapter.limits) requiredLimits[key] = adapter.limits[key];
	return adapter.requestDevice({ requiredFeatures: [...adapter.features], requiredLimits });
}

try {
	setStatus('Requesting WebGPU device...');
	const device = await requestWebGpuDevice();
	device.lost.then(info => setStatus(`WebGPU device lost: ${info.message}`));
	device.addEventListener('uncapturederror', e => console.error('WebGPU error:', e.error.message));

	setStatus('Starting .NET runtime...');
	const { getAssemblyExports, getConfig, runMain } = await dotnet
		.withModuleConfig({ canvas, preinitializedWebGPUDevice: device })
		.create();

	await runMain();
	const exports = await getAssemblyExports(getConfig().mainAssemblyName);
	const helloCube = exports.Egodystonic.TinyFFR.Web.HelloCube.HelloCube;

	let frameCount = 0;
	const frame = () => {
		helloCube.Frame();
		frameCount++;
		if (frameCount === 1 || frameCount % 60 === 0) setStatus(`Running: ${frameCount} frames`);
		requestAnimationFrame(frame);
	};
	requestAnimationFrame(frame);
}
catch (e) {
	console.error(e);
	setStatus(`Failed: ${e?.message ?? e}`);
}
