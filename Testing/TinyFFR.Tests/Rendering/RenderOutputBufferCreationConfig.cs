// Created on 2025-09-02 by Ben Bowen
// (c) Egodystonic / TinyFFR 2025

using static Egodystonic.TinyFFR.ConfigStructTestUtils;

namespace Egodystonic.TinyFFR.Rendering;

[TestFixture]
class RenderOutputBufferCreationConfigTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	[Test]
	public void ShouldCorrectlyConvertToAndFromHeapStorageFormat() {
		var testConfigA = new RenderOutputBufferCreationConfig {
			TextureDimensions = (123, 456),
			OptimizeForTopToBottomReadback = true,
			IncludeDepthBuffer = false,
			Name = "Aa Aa"
		};
		var testConfigB = new RenderOutputBufferCreationConfig {
			TextureDimensions = (100, 200),
			Name = "BBBbbb"
		};

		static void ComparisonFunc(RenderOutputBufferCreationConfig expected, RenderOutputBufferCreationConfig actual) {
			Assert.AreEqual(expected.TextureDimensions, actual.TextureDimensions);
			Assert.AreEqual(expected.OptimizeForTopToBottomReadback, actual.OptimizeForTopToBottomReadback);
			Assert.AreEqual(expected.IncludeDepthBuffer, actual.IncludeDepthBuffer);
			Assert.AreEqual(expected.Name.ToString(), actual.Name.ToString());
		}

		AssertRoundTripHeapStorage(testConfigA, ComparisonFunc);
		AssertRoundTripHeapStorage(testConfigB, ComparisonFunc);

		AssertHeapSerializationWithObjects<RenderOutputBufferCreationConfig>()
			.Obj(new XYPair<int>(123, 456))
			.Bool(true)
			.Bool(false)
			.String("Aa Aa")
			.For(testConfigA);

		AssertHeapSerializationWithObjects<RenderOutputBufferCreationConfig>()
			.Obj(new XYPair<int>(100, 200))
			.Bool(false)
			.Bool(true)
			.String("BBBbbb")
			.For(testConfigB);

		AssertPropertiesAccountedFor<RenderOutputBufferCreationConfig>()
			.Including(nameof(RenderOutputBufferCreationConfig.TextureDimensions))
			.Including(nameof(RenderOutputBufferCreationConfig.OptimizeForTopToBottomReadback))
			.Including(nameof(RenderOutputBufferCreationConfig.IncludeDepthBuffer))
			.Including(nameof(RenderOutputBufferCreationConfig.Name))
			.End();
	}
}