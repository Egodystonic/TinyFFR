// Created on 2026-12-16 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Egodystonic.TinyFFR.Testing;

namespace TinyFFR.Tests.Integrations.NoesisGui;

static class NoesisThemeResources {
	public const string ComponentUriPrefix = "/Noesis.GUI.Extensions;component/";
	public const string FontFolder = ComponentUriPrefix + "Theme/Fonts";
	const string FontResourcePrefix = "Theme.Fonts.";
	const string VariantResourcePrefix = "Theme.NoesisTheme.";
	const string XamlExtension = ".xaml";

	static Assembly Assembly => NoesisApp.Theme.Assembly;

	public static IReadOnlyList<string> GetVariantNames() {
		var result = new List<string>();
		foreach (var resourceName in Assembly.GetManifestResourceNames()) {
			if (!resourceName.StartsWith(VariantResourcePrefix, StringComparison.Ordinal) || !resourceName.EndsWith(XamlExtension, StringComparison.Ordinal)) continue;
			var variant = resourceName[VariantResourcePrefix.Length..^XamlExtension.Length];
			if (variant.Contains('.') || !(variant.StartsWith("Dark", StringComparison.Ordinal) || variant.StartsWith("Light", StringComparison.Ordinal))) continue;
			result.Add(variant);
		}
		result.Sort(StringComparer.Ordinal);
		return result;
	}

	public static string GetVariantUri(string variantName) => $"{ComponentUriPrefix}Theme/NoesisTheme.{variantName}.xaml";

	public static Stream? TryOpenXaml(Uri uri) {
		var path = uri.OriginalString;
		if (!path.StartsWith(ComponentUriPrefix, StringComparison.Ordinal)) return null;
		return Assembly.GetManifestResourceStream(path[ComponentUriPrefix.Length..].Replace('/', '.'))
			?? throw new FileNotFoundException($"NoesisTheme has no resource for '{path}'.");
	}

	public static bool IsFontFolder(Uri folder) => folder.OriginalString == FontFolder;

	public static IEnumerable<string> GetFontFileNames() {
		foreach (var resourceName in Assembly.GetManifestResourceNames()) {
			if (resourceName.StartsWith(FontResourcePrefix, StringComparison.Ordinal)) yield return resourceName[FontResourcePrefix.Length..];
		}
	}

	public static Stream OpenFont(string fileName) {
		return Assembly.GetManifestResourceStream(FontResourcePrefix + fileName) ?? throw new FileNotFoundException($"NoesisTheme has no font named '{fileName}'.");
	}
}

sealed class EmbeddedXamlProvider : global::Noesis.XamlProvider {
	const string ResourcePrefix = "Xaml.";
	readonly Assembly _assembly;

	public EmbeddedXamlProvider(Assembly assembly) => _assembly = assembly;

	public override Stream LoadXaml(Uri uri) {
		if (NoesisThemeResources.TryOpenXaml(uri) is { } themeStream) return themeStream;
		var fileName = Path.GetFileName(uri.IsAbsoluteUri ? uri.LocalPath : uri.OriginalString);
		return _assembly.GetManifestResourceStream(ResourcePrefix + fileName) ?? throw new FileNotFoundException($"No embedded XAML named '{fileName}'.");
	}
}

sealed class FolderFontProvider : global::Noesis.FontProvider {
	readonly string _directory;

	public FolderFontProvider(string directory) => _directory = directory;

	public override void ScanFolder(Uri folder) {
		if (NoesisThemeResources.IsFontFolder(folder)) {
			foreach (var fileName in NoesisThemeResources.GetFontFileNames()) RegisterFont(folder, fileName);
			return;
		}
		foreach (var file in Directory.EnumerateFiles(_directory, "*.ttf")) RegisterFont(folder, Path.GetFileName(file));
	}

	public override Stream OpenFont(Uri folder, string filename) {
		if (NoesisThemeResources.IsFontFolder(folder)) return NoesisThemeResources.OpenFont(filename);
		return File.OpenRead(Path.Combine(_directory, filename));
	}
}

static class NoesisTestSetup {
	public const string LicenseNameVariable = "NOESIS_LICENSE_NAME";
	public const string LicenseKeyVariable = "NOESIS_LICENSE_KEY";
	public const string FontFamily = "./#DejaVu Sans";
	public const string DefaultThemeName = "DarkBlue";
	static global::Noesis.LogCallback? _logCallback;

	public static bool IsLicensed { get; private set; }
	public static int LoggedErrorCount { get; private set; }
	public static IReadOnlyList<string> ThemeNames { get; } = NoesisThemeResources.GetVariantNames();

	public static void Initialize() {
		_logCallback = (level, _, message) => {
			if (level >= global::Noesis.LogLevel.Error) ++LoggedErrorCount;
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
		UseDefaultFonts();
	}

	static void UseDefaultFonts() {
		global::Noesis.GUI.SetFontFallbacks(new[] { FontFamily });
		global::Noesis.GUI.SetFontDefaultProperties(13f, global::Noesis.FontWeight.Normal, global::Noesis.FontStretch.Normal, global::Noesis.FontStyle.Normal);
	}

	public static void UseTheme(string themeName) {
		var fallbacks = new List<string>(NoesisApp.Theme.FontFallbacks) { FontFamily };
		global::Noesis.GUI.SetFontFallbacks(fallbacks.ToArray());
		global::Noesis.GUI.SetFontDefaultProperties(NoesisApp.Theme.DefaultFontSize, NoesisApp.Theme.DefaultFontWeight, NoesisApp.Theme.DefaultFontStretch, NoesisApp.Theme.DefaultFontStyle);
		ApplyTheme(themeName);
	}

	public static void ApplyTheme(string themeName) => global::Noesis.GUI.LoadApplicationResources(NoesisThemeResources.GetVariantUri(themeName));

	public static void ClearTheme() {
		global::Noesis.GUI.SetApplicationResources(null);
		UseDefaultFonts();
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
