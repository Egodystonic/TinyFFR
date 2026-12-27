using System.Reflection;

namespace Egodystonic.TinyFFR.Resources;

[TestFixture]
unsafe class EmbeddedResourceResolverTest {
	const string RootNamespace = "Egodystonic.TinyFFR.";
	const string UncompressedResourceName = "logo_128.png";
	const string CompressedResourceName = "Assets.Text.builtin_font_dejavu_mono.zip";
	static string? _lastManifestResourceName;
	static Assembly? _lastAssembly;

	[SetUp]
	public void SetUpTest() {
		_lastManifestResourceName = null;
		_lastAssembly = null;
	}

	static string RecordName(string manifestResourceName) {
		_lastManifestResourceName = manifestResourceName;
		return manifestResourceName;
	}
	static string SelectCompressedResource(string _) => RootNamespace + CompressedResourceName;
	static Assembly RecordAssembly(Assembly assembly) {
		_lastAssembly = assembly;
		return assembly;
	}
	static Assembly SelectTestAssembly(Assembly _) => typeof(EmbeddedResourceResolverTest).Assembly;

	[Test]
	public void ShouldLoadAndCacheResourcesWithoutSelectors() {
		foreach (var name in new[] { UncompressedResourceName, CompressedResourceName }) {
			var resource = EmbeddedResourceResolver.GetResource(name);
			Assert.Greater(resource.DataLenBytes, 0);
			Assert.AreEqual(resource, EmbeddedResourceResolver.GetResource(name));
		}
	}

	[Test]
	public void ShouldPassDefaultNameAndAssemblyToSelectors() {
		var expected = EmbeddedResourceResolver.GetResource(UncompressedResourceName);
		var actual = EmbeddedResourceResolver.GetResource(UncompressedResourceName, &RecordName, &RecordAssembly);

		Assert.AreEqual(RootNamespace + UncompressedResourceName, _lastManifestResourceName);
		Assert.AreSame(typeof(EmbeddedResourceResolver).Assembly, _lastAssembly);
		Assert.IsTrue(expected.AsSpan.SequenceEqual(actual.AsSpan));
	}

	[Test]
	public void ShouldUseSelectedNameAndNotShareCachedResultWithOtherSelectors() {
		var compressed = EmbeddedResourceResolver.GetResource(CompressedResourceName);
		var uncompressed = EmbeddedResourceResolver.GetResource(UncompressedResourceName);
		var redirected = EmbeddedResourceResolver.GetResource(UncompressedResourceName, &SelectCompressedResource, null);

		Assert.IsTrue(compressed.AsSpan.SequenceEqual(redirected.AsSpan));
		Assert.IsFalse(uncompressed.AsSpan.SequenceEqual(redirected.AsSpan));
		Assert.AreEqual(uncompressed, EmbeddedResourceResolver.GetResource(UncompressedResourceName));
	}

	[Test]
	public void ShouldLookOnlyInSelectedAssembly() {
		_ = EmbeddedResourceResolver.GetResource(UncompressedResourceName);
		var exception = Assert.Throws<InvalidOperationException>(() => EmbeddedResourceResolver.GetResource(UncompressedResourceName, null, &SelectTestAssembly));
		StringAssert.Contains(typeof(EmbeddedResourceResolverTest).Assembly.GetName().Name, exception!.Message);
	}
}
