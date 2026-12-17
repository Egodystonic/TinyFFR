// Created on 2026-12-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using static Egodystonic.TinyFFR.ConfigStructTestUtils;

namespace Egodystonic.TinyFFR.Rendering;

[TestFixture]
class ImportableRenderSurfaceCreationConfigTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }

	[Test]
	public void ShouldCorrectlyConvertToAndFromHeapStorageFormat() {
		var testConfigA = new ImportableRenderSurfaceCreationConfig {
			Dimensions = (123, 456),
			RequiredImageHandleType = ImportableRenderSurfaceImageHandleType.D3D11TextureNtHandle,
			ImagesStoreRowsTopToBottom = true,
			Name = "Aa Aa"
		};
		var testConfigB = new ImportableRenderSurfaceCreationConfig {
			Dimensions = (100, 200),
			RequiredImageHandleType = ImportableRenderSurfaceImageHandleType.IOSurfaceRef,
			ImagesStoreRowsTopToBottom = false,
			Name = "BBBbbb"
		};

		static void ComparisonFunc(ImportableRenderSurfaceCreationConfig expected, ImportableRenderSurfaceCreationConfig actual) {
			Assert.AreEqual(expected.Dimensions, actual.Dimensions);
			Assert.AreEqual(expected.RequiredImageHandleType, actual.RequiredImageHandleType);
			Assert.AreEqual(expected.ImagesStoreRowsTopToBottom, actual.ImagesStoreRowsTopToBottom);
			Assert.AreEqual(expected.Name.ToString(), actual.Name.ToString());
		}

		AssertRoundTripHeapStorage(testConfigA, ComparisonFunc);
		AssertRoundTripHeapStorage(testConfigB, ComparisonFunc);

		AssertHeapSerializationWithObjects<ImportableRenderSurfaceCreationConfig>()
			.Obj(new XYPair<int>(123, 456))
			.Int((int) ImportableRenderSurfaceImageHandleType.D3D11TextureNtHandle)
			.Bool(true)
			.String("Aa Aa")
			.For(testConfigA);

		AssertHeapSerializationWithObjects<ImportableRenderSurfaceCreationConfig>()
			.Obj(new XYPair<int>(100, 200))
			.Int((int) ImportableRenderSurfaceImageHandleType.IOSurfaceRef)
			.Bool(false)
			.String("BBBbbb")
			.For(testConfigB);

		AssertPropertiesAccountedFor<ImportableRenderSurfaceCreationConfig>()
			.Including(nameof(ImportableRenderSurfaceCreationConfig.Dimensions))
			.Including(nameof(ImportableRenderSurfaceCreationConfig.RequiredImageHandleType))
			.Including(nameof(ImportableRenderSurfaceCreationConfig.ImagesStoreRowsTopToBottom))
			.Including(nameof(ImportableRenderSurfaceCreationConfig.Name))
			.End();
	}

	[Test]
	public void ShouldUseExpectedDefaults() {
		Assert.AreEqual(ImportableRenderSurfaceCreationConfig.DefaultDimensions, new ImportableRenderSurfaceCreationConfig().Dimensions);
		Assert.AreEqual(ImportableRenderSurfaceCreationConfig.DefaultImageHandleTypeForCurrentOperatingSystem, new ImportableRenderSurfaceCreationConfig().RequiredImageHandleType);
		Assert.AreEqual(false, new ImportableRenderSurfaceCreationConfig().ImagesStoreRowsTopToBottom);
	}

	[Test]
	public void EnumValuesShouldMatchTheirExportableEquivalents() {
		Assert.AreEqual((int) ExportableRenderSurfaceImageHandleType.None, (int) ImportableRenderSurfaceImageHandleType.None);
		Assert.AreEqual((int) ExportableRenderSurfaceImageHandleType.VulkanOpaqueFileDescriptor, (int) ImportableRenderSurfaceImageHandleType.VulkanOpaqueFileDescriptor);
		Assert.AreEqual((int) ExportableRenderSurfaceImageHandleType.D3D11TextureNtHandle, (int) ImportableRenderSurfaceImageHandleType.D3D11TextureNtHandle);
		Assert.AreEqual((int) ExportableRenderSurfaceImageHandleType.IOSurfaceRef, (int) ImportableRenderSurfaceImageHandleType.IOSurfaceRef);
		Assert.AreEqual((int) ExportableRenderSurfaceSyncKind.None, (int) ImportableRenderSurfaceSyncKind.None);
		Assert.AreEqual((int) ExportableRenderSurfaceSyncKind.VulkanOpaqueFileDescriptorSemaphores, (int) ImportableRenderSurfaceSyncKind.VulkanOpaqueFileDescriptorSemaphores);
		Assert.AreEqual((int) ExportableRenderSurfaceSyncKind.DxgiKeyedMutex, (int) ImportableRenderSurfaceSyncKind.DxgiKeyedMutex);
		Assert.AreEqual((int) ExportableRenderSurfaceSyncKind.MetalSharedEventTimeline, (int) ImportableRenderSurfaceSyncKind.MetalSharedEventTimeline);
	}
}
