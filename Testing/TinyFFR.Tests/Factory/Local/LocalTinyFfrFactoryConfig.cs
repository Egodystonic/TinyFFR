// Created on 2026-12-30 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Resources.Memory;

namespace Egodystonic.TinyFFR.Factory.Local;

[TestFixture]
class LocalTinyFfrFactoryConfigTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	[Test]
	public void ShouldRetainLessMemoryAsRubricGetsStricter() {
		foreach (var browserMode in new[] { false, true }) {
			var unrestricted = MemoryUsageRubric.Unrestricted.Quantify(browserMode);
			var less = MemoryUsageRubric.UseLessMemory.Quantify(browserMode);
			var significantlyLess = MemoryUsageRubric.UseSignificantlyLessMemory.Quantify(browserMode);

			Assert.AreEqual(TinyFfrArrayPool.UnlimitedLargeBufferRetention, unrestricted.MaxRetainedLargeBufferBytes);
			Assert.Greater(less.MaxRetainedLargeBufferBytes, 0L);
			Assert.AreEqual(0L, significantlyLess.MaxRetainedLargeBufferBytes);

			Assert.Greater(unrestricted.MaxRetainedUploadMemoryBytes, less.MaxRetainedUploadMemoryBytes);
			Assert.Greater(less.MaxRetainedUploadMemoryBytes, significantlyLess.MaxRetainedUploadMemoryBytes);
			Assert.Greater(unrestricted.UploadMemoryBufferFlushThresholdBytes, less.UploadMemoryBufferFlushThresholdBytes);
			Assert.Greater(less.UploadMemoryBufferFlushThresholdBytes, significantlyLess.UploadMemoryBufferFlushThresholdBytes);
			Assert.Greater(unrestricted.UploadMemoryBufferStallThresholdBytes, less.UploadMemoryBufferStallThresholdBytes);
			Assert.Greater(less.UploadMemoryBufferStallThresholdBytes, significantlyLess.UploadMemoryBufferStallThresholdBytes);

			foreach (var quantified in new[] { unrestricted, less, significantlyLess }) {
				Assert.GreaterOrEqual(quantified.UploadMemoryBufferStallThresholdBytes, quantified.UploadMemoryBufferFlushThresholdBytes);
			}
		}
	}

	[Test]
	public void RecommendedRubricShouldDependOnBrowserMode() {
		Assert.AreEqual(MemoryUsageRubric.Unrestricted.Quantify(false), MemoryUsageRubric.Recommended.Quantify(false));
		Assert.AreEqual(MemoryUsageRubric.UseSignificantlyLessMemory.Quantify(true), MemoryUsageRubric.Recommended.Quantify(true));
	}

	[Test]
	public void UploadMemorySettingsShouldDefaultToThoseOfRubric() {
		var defaultConfig = new LocalTinyFfrFactoryConfig { BrowserMode = false };
		Assert.AreEqual(LocalTinyFfrFactoryConfig.DefaultMaxRetainedUploadMemoryBytes, defaultConfig.MaxRetainedUploadMemoryBytes);
		Assert.AreEqual(LocalTinyFfrFactoryConfig.DefaultUploadMemoryBufferFlushThresholdBytes, defaultConfig.UploadMemoryBufferFlushThresholdBytes);
		Assert.AreEqual(LocalTinyFfrFactoryConfig.DefaultUploadMemoryBufferStallThresholdBytes, defaultConfig.UploadMemoryBufferStallThresholdBytes);

		foreach (var rubric in Enum.GetValues<MemoryUsageRubric>()) {
			foreach (var browserMode in new[] { false, true }) {
				var expected = rubric.Quantify(browserMode);
				var config = new LocalTinyFfrFactoryConfig { MemoryUsageRubric = rubric, BrowserMode = browserMode };
				Assert.AreEqual(expected.MaxRetainedUploadMemoryBytes, config.MaxRetainedUploadMemoryBytes);
				Assert.AreEqual(expected.UploadMemoryBufferFlushThresholdBytes, config.UploadMemoryBufferFlushThresholdBytes);
				Assert.AreEqual(expected.UploadMemoryBufferStallThresholdBytes, config.UploadMemoryBufferStallThresholdBytes);
			}
		}
	}

	[Test]
	public void ExplicitUploadMemorySettingsShouldOverrideRubric() {
		var config = new LocalTinyFfrFactoryConfig {
			MaxRetainedUploadMemoryBytes = 0L,
			UploadMemoryBufferFlushThresholdBytes = 100L,
			UploadMemoryBufferStallThresholdBytes = 200L,
			MemoryUsageRubric = MemoryUsageRubric.UseSignificantlyLessMemory
		};
		Assert.AreEqual(0L, config.MaxRetainedUploadMemoryBytes);
		Assert.AreEqual(100L, config.UploadMemoryBufferFlushThresholdBytes);
		Assert.AreEqual(200L, config.UploadMemoryBufferStallThresholdBytes);
	}

	[Test]
	public void SettingOnlyOneUploadThresholdShouldNotConflictWithDefaultOfOther() {
		foreach (var rubric in Enum.GetValues<MemoryUsageRubric>()) {
			var highFlush = new LocalTinyFfrFactoryConfig { MemoryUsageRubric = rubric, UploadMemoryBufferFlushThresholdBytes = 1L << 40 };
			Assert.AreEqual(1L << 40, highFlush.UploadMemoryBufferFlushThresholdBytes);
			Assert.AreEqual(1L << 40, highFlush.UploadMemoryBufferStallThresholdBytes);

			var lowStall = new LocalTinyFfrFactoryConfig { MemoryUsageRubric = rubric, UploadMemoryBufferStallThresholdBytes = 1L };
			Assert.AreEqual(1L, lowStall.UploadMemoryBufferFlushThresholdBytes);
			Assert.AreEqual(1L, lowStall.UploadMemoryBufferStallThresholdBytes);
		}
	}

	[Test]
	public void FactoryShouldApplyLargeBufferRetentionOfRubricUntilDisposed() {
		foreach (var rubric in Enum.GetValues<MemoryUsageRubric>()) {
			var config = new LocalTinyFfrFactoryConfig { HeadlessMode = true, MemoryUsageRubric = rubric };
			using (new LocalTinyFfrFactory(factoryConfig: config)) {
				Assert.AreEqual(rubric.Quantify(config.BrowserMode).MaxRetainedLargeBufferBytes, TinyFfrArrayPool.MaxRetainedLargeBufferBytes);
			}
			Assert.AreEqual(TinyFfrArrayPool.UnlimitedLargeBufferRetention, TinyFfrArrayPool.MaxRetainedLargeBufferBytes);
		}
	}
}
