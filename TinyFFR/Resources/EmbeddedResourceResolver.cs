// Created on 2025-03-23 by Ben Bowen
// (c) Egodystonic / TinyFFR 2025

using System.IO.Compression;
using System.Reflection;
using System.Threading;
using Egodystonic.TinyFFR.Assets.Materials.Local;
using Egodystonic.TinyFFR.Resources.Memory;

namespace Egodystonic.TinyFFR.Resources;

static unsafe class EmbeddedResourceResolver {
	const string RootResourceNamespace = "Egodystonic.TinyFFR.";

	public readonly record struct ResourceDataRef(UIntPtr DataPtr, int DataLenBytes) {
		public Span<byte> AsSpan => new((void*) DataPtr, DataLenBytes);
	}

	static readonly Lock _loadedResourcesLock = new();
	static readonly ArrayPoolBackedMap<(string ResourceName, UIntPtr ManifestResourceNameSelector, UIntPtr AssemblySelector), ResourceDataRef> _loadedResources = new();

	public static ResourceDataRef GetResource(string resourceName) => GetResource(resourceName, null, null);
	public static ResourceDataRef GetResource(string resourceName, delegate* managed<string, string> manifestResourceNameSelector, delegate* managed<Assembly, Assembly> assemblySelector) {
		lock (_loadedResourcesLock) return GetResourceWhileLocked(resourceName, manifestResourceNameSelector, assemblySelector);
	}

	static ResourceDataRef GetResourceWhileLocked(string resourceName, delegate* managed<string, string> manifestResourceNameSelector, delegate* managed<Assembly, Assembly> assemblySelector) {
		var cacheKey = (resourceName, (UIntPtr) manifestResourceNameSelector, (UIntPtr) assemblySelector);
		if (_loadedResources.TryGetValue(cacheKey, out var cachedResource)) return cachedResource;

		var manifestResourceName = RootResourceNamespace + resourceName;
		if (manifestResourceNameSelector != null) manifestResourceName = manifestResourceNameSelector(manifestResourceName);
		var assembly = typeof(EmbeddedResourceResolver).Assembly;
		if (assemblySelector != null) assembly = assemblySelector(assembly);

		using var stream = assembly.GetManifestResourceStream(manifestResourceName)
						?? throw new InvalidOperationException($"Resource '{manifestResourceName}' not found in assembly '{assembly.GetName().Name}' (this is a bug in TinyFFR).");

		if (manifestResourceName.EndsWith(".zip", StringComparison.Ordinal)) {
			using var za = new ZipArchive(stream);
			// For now we only ever expect 1 entry per zip file
			if (za.Entries.Count != 1) {
				throw new InvalidOperationException($"Embedded assembly resource '{manifestResourceName}' is compressed but contains multiple interior resources (this is a bug in TinyFFR).");
			}
			var entry = za.Entries.Single();
			using var dataStream = entry.Open();
			var dataLen = checked((int) entry.Length);
			var dataPtr = checked(NativeMemory.Alloc((nuint) dataLen));
			dataStream.ReadExactly(new Span<byte>(dataPtr, dataLen));
			_loadedResources.Add(cacheKey, new((UIntPtr) dataPtr, dataLen));
		}
		else {
			var dataLen = checked((int) stream.Length);
			var dataPtr = checked(NativeMemory.Alloc((nuint) dataLen));
			stream.ReadExactly(new Span<byte>(dataPtr, dataLen));
			_loadedResources.Add(cacheKey, new((UIntPtr) dataPtr, dataLen));
		}
		
		return _loadedResources[cacheKey];
	}
}