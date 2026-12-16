// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.IO;
using System.Reflection;
using Egodystonic.TinyFFR.Testing;

namespace TinyFFR.Tests.Integrations.NoesisGui;

sealed class EmbeddedXamlProvider : global::Noesis.XamlProvider {
	const string ResourcePrefix = "Xaml.";
	readonly Assembly _assembly;

	public EmbeddedXamlProvider(Assembly assembly) => _assembly = assembly;

	public override Stream LoadXaml(Uri uri) {
		var fileName = Path.GetFileName(uri.IsAbsoluteUri ? uri.LocalPath : uri.OriginalString);
		return _assembly.GetManifestResourceStream(ResourcePrefix + fileName) ?? throw new FileNotFoundException($"No embedded XAML named '{fileName}'.");
	}
}

sealed class FolderFontProvider : global::Noesis.FontProvider {
	readonly string _directory;

	public FolderFontProvider(string directory) => _directory = directory;

	public override void ScanFolder(Uri folder) {
		foreach (var file in Directory.EnumerateFiles(_directory, "*.ttf")) RegisterFont(folder, Path.GetFileName(file));
	}

	public override Stream OpenFont(Uri folder, string filename) => File.OpenRead(Path.Combine(_directory, filename));
}

static class NoesisTestSetup {
	public const string LicenseNameVariable = "NOESIS_LICENSE_NAME";
	public const string LicenseKeyVariable = "NOESIS_LICENSE_KEY";
	public const string FontFamily = "./#DejaVu Sans";
	static global::Noesis.LogCallback? _logCallback;

	public static bool IsLicensed { get; private set; }

	public static void Initialize() {
		_logCallback = (level, _, message) => {
			if (level >= global::Noesis.LogLevel.Warning) Console.WriteLine($"[Noesis {level}] {message}");
		};
		global::Noesis.Log.SetLogCallback(_logCallback);
		var licenseName = System.Environment.GetEnvironmentVariable(LicenseNameVariable);
		var licenseKey = System.Environment.GetEnvironmentVariable(LicenseKeyVariable);
		if (!String.IsNullOrWhiteSpace(licenseName) && !String.IsNullOrWhiteSpace(licenseKey)) {
			global::Noesis.GUI.SetLicense(licenseName, licenseKey);
			IsLicensed = true;
		}
		global::Noesis.GUI.DisableInspector();
		global::Noesis.GUI.Init();
		global::Noesis.GUI.SetXamlProvider(new EmbeddedXamlProvider(typeof(NoesisTestSetup).Assembly));
		global::Noesis.GUI.SetFontProvider(new FolderFontProvider(CommonTestAssets.FindAssetFolder()));
		global::Noesis.GUI.SetFontFallbacks(new[] { FontFamily });
		global::Noesis.GUI.SetFontDefaultProperties(13f, global::Noesis.FontWeight.Normal, global::Noesis.FontStretch.Normal, global::Noesis.FontStyle.Normal);
	}

	public static void Shutdown() => global::Noesis.GUI.Shutdown();

	public static global::Noesis.View CreateView(string xaml) {
		var root = (global::Noesis.FrameworkElement) global::Noesis.GUI.ParseXaml(xaml);
		var view = global::Noesis.GUI.CreateView(root);
		view.SetFlags(global::Noesis.RenderFlags.PPAA);
		return view;
	}

	public static global::Noesis.View CreateViewFromResource(string fileName, object? dataContext) {
		var root = (global::Noesis.FrameworkElement) global::Noesis.GUI.LoadXaml(fileName);
		if (dataContext != null) root.DataContext = dataContext;
		var view = global::Noesis.GUI.CreateView(root);
		view.SetFlags(global::Noesis.RenderFlags.PPAA);
		return view;
	}
}
