const status = document.getElementById('status');
const log = document.getElementById('log');
const windowTitle = document.getElementById('window-title');
const testList = document.getElementById('tests');
const requestedTestName = new URLSearchParams(window.location.search).get('test');
const runtimeExitedMessage = '.NET runtime already exited';
const pendingLogLines = document.createDocumentFragment();
const siteState = window.tffrTestSite = { state: 'loading', text: '', errors: [], log: [], tests: [] };

export function getRequestedTestName() {
	return requestedTestName;
}

export function addTest(name, ignoreReason) {
	siteState.tests.push({ name, ignoreReason });
	const item = document.createElement('li');
	const link = document.createElement('a');
	link.textContent = name;
	link.href = `?test=${encodeURIComponent(name)}`;
	if (name === requestedTestName) item.className = 'current';
	item.append(link);
	if (ignoreReason) {
		item.classList.add('ignored');
		const reason = document.createElement('p');
		reason.textContent = ignoreReason;
		item.append(reason);
	}
	testList.append(item);
	if (name === requestedTestName) item.scrollIntoView({ block: 'center' });
}

export function setStatus(state, text) {
	siteState.state = state;
	siteState.text = text;
	document.body.dataset.state = state;
	status.textContent = text;
}

export function appendLog(text, isError = false) {
	siteState.log.push(text);
	const line = document.createElement('div');
	line.textContent = text;
	if (isError) line.className = 'error';
	if (!pendingLogLines.hasChildNodes()) requestAnimationFrame(showPendingLogLines);
	pendingLogLines.append(line);
}

function showPendingLogLines() {
	const isScrolledToEnd = log.scrollTop + log.clientHeight >= log.scrollHeight - 4;
	log.append(pendingLogLines);
	if (isScrolledToEnd) log.scrollTop = log.scrollHeight;
}

export function fetchAsset(relativePath) {
	const request = new XMLHttpRequest();
	request.open('GET', `test_assets/${relativePath.split('/').map(encodeURIComponent).join('/')}`, false);
	request.overrideMimeType('text/plain; charset=x-user-defined');
	request.send();
	if (request.status !== 200) return null;

	const text = request.responseText;
	const data = new Uint8Array(text.length);
	for (let i = 0; i < text.length; ++i) data[i] = text.charCodeAt(i);
	return data;
}

function reportError(text) {
	if (text.includes(runtimeExitedMessage)) {
		if (siteState.state === 'failed') return;
		setStatus('failed', 'Failed: the .NET runtime crashed (see the log).');
	}
	siteState.errors.push(text);
	appendLog(text, true);
}

function showBrowserErrorsInLog() {
	const originalConsoleError = console.error;
	console.error = (...args) => {
		originalConsoleError(...args);
		reportError(args.map(a => a?.stack ?? String(a)).join(' '));
	};
	window.addEventListener('error', e => reportError(`Unhandled error: ${e.message}`));
	window.addEventListener('unhandledrejection', e => reportError(`Unhandled rejection: ${e.reason?.stack ?? e.reason}`));
}

function showWindowTitleOnPage() {
	const title = document.querySelector('title');
	new MutationObserver(() => windowTitle.textContent = document.title).observe(title, { childList: true });
}

async function startTest() {
	document.body.classList.add('test-page');
	document.title = windowTitle.textContent = requestedTestName;
	showWindowTitleOnPage();
	const { startTinyFfr } = await import('./_content/Egodystonic.TinyFFR.Web/tinyffr.js');
	const { main } = await startTinyFfr({
		onStatus: text => {
			if (siteState.state === 'loading') setStatus(text.startsWith('Failed') ? 'failed' : 'loading', text);
			else if (text.startsWith('Failed') || text.startsWith('WebGPU device lost')) setStatus('failed', text);
		}
	});
	await main;
}

async function startIndex() {
	const { dotnet } = await import('./_framework/dotnet.js');
	const runtime = await dotnet.create();
	await runtime.runMain();
	setStatus('index', 'Choose a test.');
}

showBrowserErrorsInLog();
(requestedTestName ? startTest() : startIndex()).catch(e => {
	console.error(e);
	setStatus('failed', `Failed: ${e?.message ?? e}`);
});
