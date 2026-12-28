using System.IO;
using System.Runtime.Versioning;
using System.Text.Json;

namespace TinyFFR.Tests.Integrations.Web;

[SupportedOSPlatform("browser")]
static class RemoteTestAssets {
	const string LocalFolder = "/test_assets";

	public static string? Fetch(string relativePath) {
		var localPath = Path.Combine(LocalFolder, relativePath);
		if (File.Exists(localPath)) return localPath;

		var data = TestSite.FetchAsset(relativePath);
		if (data == null) return null;

		Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
		File.WriteAllBytes(localPath, data);

		if (Path.GetExtension(relativePath).Equals(".gltf", StringComparison.OrdinalIgnoreCase)) FetchCompanionFiles(relativePath, data);
		return localPath;
	}

	static void FetchCompanionFiles(string gltfRelativePath, byte[] gltfData) {
		using var gltf = JsonDocument.Parse(gltfData);
		var gltfFolder = Path.GetDirectoryName(gltfRelativePath) ?? "";

		foreach (var arrayName in new[] { "buffers", "images" }) {
			if (!gltf.RootElement.TryGetProperty(arrayName, out var elements)) continue;
			foreach (var element in elements.EnumerateArray()) {
				if (!element.TryGetProperty("uri", out var uri)) continue;
				if (uri.GetString() is not { } uriString || uriString.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;
				_ = Fetch(Path.Combine(gltfFolder, Uri.UnescapeDataString(uriString)));
			}
		}
	}
}
