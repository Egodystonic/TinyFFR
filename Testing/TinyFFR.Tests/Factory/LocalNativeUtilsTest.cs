// Created on 2026-10-12 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System;
using System.Numerics;
using System.Reflection;
using System.Text;
using Egodystonic.TinyFFR.Assets.Meshes;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Interop;
using Egodystonic.TinyFFR.World;
using Microsoft.Extensions.Logging;

namespace Egodystonic.TinyFFR.Factory;

[TestFixture]
class LocalNativeUtilsTest {
	[SetUp]
	public void SetUpTest() { }

	[TearDown]
	public void TearDownTest() { }
	
	static int GetOutstandingUploadCount() {
		var map = typeof(LocalNativeUtils).GetField("_activeTemporaryBuffers", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
		return (int) map.GetType().GetProperty("Count")!.GetValue(map)!;
	}

	[Test]
	public void OutstandingUploadBytesShouldStayBoundedWhenUploadingLargeBuffersWithoutRendering() {
		const int LargeUploadCount = 2_000;
		const int VertexCount = 16_384;
		const long FlushThresholdBytes = 32L * 1024 * 1024;
		const long StallThresholdBytes = 64L * 1024 * 1024;
		const long MaxExpectedOutstandingBytes = StallThresholdBytes + 2L * 1024 * 1024;
		using var factory = new LocalTinyFfrFactory(new LocalTinyFfrFactoryConfig {
			UploadMemoryBufferFlushThresholdBytes = FlushThresholdBytes,
			UploadMemoryBufferStallThresholdBytes = StallThresholdBytes
		});
		var pool = ((ILocalGpuHoldingBufferAllocator) factory).GpuHoldingBufferPool;

		var maxOutstandingBytes = 0L;
		for (var i = 0; i < LargeUploadCount; ++i) {
			factory.MeshBuilder.CreateDynamicVertexBuffer(VertexCount, 1).Dispose();
			maxOutstandingBytes = Int64.Max(maxOutstandingBytes, pool.CurrentlyLeasedTotalBytes);
		}

		Assert.LessOrEqual(maxOutstandingBytes, MaxExpectedOutstandingBytes, $"{LargeUploadCount} large uploads with no frame rendered reached {maxOutstandingBytes} outstanding bytes.");
	}

	[Test]
	public void UploadsShouldBeReleasedByAFrame() {
		const int NumIterations = 10_000;
		
		using var factory = new LocalTinyFfrFactory();
		using var font = factory.AssetLoader.LoadFont();
		using var buffer = factory.RendererBuilder.CreateRenderOutputBuffer((64, 64));
		using var scene = factory.SceneBuilder.CreateScene();
		using var camera = factory.CameraBuilder.CreateCamera();
		using var renderer = factory.RendererBuilder.CreateRenderer(scene, camera, buffer);
		var pool = ((ILocalGpuHoldingBufferAllocator) factory).GpuHoldingBufferPool;
		renderer.RenderAndWaitForGpu();

		for (var i = 0; i < NumIterations; ++i) font.CreateString("Unrendered text").Dispose();
		Assert.Greater(GetOutstandingUploadCount(), 0);
		Assert.Greater(pool.CurrentlyLeasedTotalBytes, 0L);

		renderer.RenderAndWaitForGpu();
		Assert.AreEqual(0, GetOutstandingUploadCount());
		Assert.AreEqual(0L, pool.CurrentlyLeasedTotalBytes);
	}

	[TestCase(MemoryUsageRubric.UseSignificantlyLessMemory, 1L)]
	[TestCase(MemoryUsageRubric.UseLessMemory, 7L)]
	public void QueuedCommandsShouldStayWithinRubricBudgetWhenCreatingResourcesWithoutRendering(MemoryUsageRubric rubric, long minExpectedPeakMegabytes) {
		const int NumIterations = 20_000;
		var guaranteedBytes = rubric.Quantify(inBrowserEnvironment: false).MinCommandBufferSizeMb * 1024L * 1024L;
		using var factory = new LocalTinyFfrFactory(new LocalTinyFfrFactoryConfig { MemoryUsageRubric = rubric });

		var peakQueuedBytes = 0L;
		for (var i = 0; i < NumIterations; ++i) {
			factory.MeshBuilder.CreateCuboid(Cuboid.UnitCube).Dispose();
			peakQueuedBytes = Int64.Max(peakQueuedBytes, LocalNativeUtils.EstimatedQueuedCommandSizeBytes);
		}

		Assert.GreaterOrEqual(peakQueuedBytes, minExpectedPeakMegabytes * 1024L * 1024L);
		Assert.Less(peakQueuedBytes, guaranteedBytes);
	}

	[Test]
	public void QueuedCommandsShouldStayWithinRubricBudgetWhenAnimatingWithoutRendering() {
		const int NumIterations = 2_000;
		var guaranteedBytes = MemoryUsageRubric.UseSignificantlyLessMemory.Quantify(inBrowserEnvironment: false).MinCommandBufferSizeMb * 1024L * 1024L;
		using var factory = new LocalTinyFfrFactory(new LocalTinyFfrFactoryConfig { MemoryUsageRubric = MemoryUsageRubric.UseSignificantlyLessMemory });
		var nodes = new SkeletalAnimationNode[IMeshBuilder.MaxSkeletalBoneCount];
		for (var i = 0; i < nodes.Length; ++i) nodes[i] = new(Matrix4x4.Identity, Matrix4x4.Identity, i == 0 ? null : 0, i);
		var vertices = new MeshVertexSkeletal[3];
		for (var i = 0; i < vertices.Length; ++i) vertices[i] = new(new Location(i, i % 2, 0f), new XYPair<float>(0f, 0f), Quaternion.Identity, default, default);
		using var mesh = factory.MeshBuilder.CreateFromVertices(vertices, new[] { new VertexTriangle(0, 1, 2) }, nodes);
		using var material = factory.MaterialBuilder.CreateTestMaterial();
		using var instance = factory.ObjectBuilder.CreateModelInstance(mesh, material);

		var bytesBeforeSingleUpdate = LocalNativeUtils.EstimatedQueuedCommandSizeBytes;
		mesh.Skeleton.ApplyBindPose((SceneObject) instance);
		Assert.GreaterOrEqual(LocalNativeUtils.EstimatedQueuedCommandSizeBytes - bytesBeforeSingleUpdate, nodes.Length * 64L);

		var peakQueuedBytes = 0L;
		for (var i = 0; i < NumIterations; ++i) {
			mesh.Skeleton.ApplyBindPose((SceneObject) instance);
			peakQueuedBytes = Int64.Max(peakQueuedBytes, LocalNativeUtils.EstimatedQueuedCommandSizeBytes);
		}

		Assert.Less(peakQueuedBytes, guaranteedBytes);
	}

	[Test]
	public void QueuedCommandsShouldNotBeFlushedOutsideOfFactoryLifetime() {
		const int NumIterations = 1_000_000;
		new LocalTinyFfrFactory(new LocalTinyFfrFactoryConfig { MemoryUsageRubric = MemoryUsageRubric.UseSignificantlyLessMemory }).Dispose();
		Assert.AreEqual(0L, LocalNativeUtils.EstimatedQueuedCommandSizeBytes);

		for (var i = 0; i < NumIterations; ++i) LocalNativeUtils.PrepareToQueueCommands();
		Assert.AreEqual(NumIterations * LocalNativeUtils.MaxEstimatedCommandSizeBytesPerOperation, LocalNativeUtils.EstimatedQueuedCommandSizeBytes);

		LocalNativeUtils.DisableQueuedCommandFlushing();
		Assert.AreEqual(0L, LocalNativeUtils.EstimatedQueuedCommandSizeBytes);
	}

	[Test, PerformanceTest]
	public void RenderingCanvasSceneToOutputBufferShouldNotAllocate() {
		const int WarmupFrameCount = 10;
		const int MeasuredFrameCount = 100;
		using var factory = new LocalTinyFfrFactory();
		using var buffer = factory.RendererBuilder.CreateRenderOutputBuffer((64, 64));
		using var canvas = factory.SceneBuilder.CreateCanvasScene();
		using var renderer = factory.RendererBuilder.CreateRenderer(canvas, buffer);

		for (var i = 0; i < WarmupFrameCount; ++i) renderer.Render();
		var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
		for (var i = 0; i < MeasuredFrameCount; ++i) renderer.Render();
		var allocatedDuring = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
		renderer.WaitForGpu();

		Assert.AreEqual(0L, allocatedDuring, $"Rendering {MeasuredFrameCount} canvas frames allocated {allocatedDuring} bytes.");
	}

	sealed class ThrowingLogger : ILogger {
		public int LogCallCount { get; private set; }
		public bool IsEnabled(LogLevel logLevel) => true;
		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
			LogCallCount++;
			throw new InvalidOperationException("Deliberate logger failure.");
		}
	}

	[Test]
	public unsafe void NativeLogMessagesShouldNotCrashTheProcessWhenTheLoggerThrows() {
		var logger = new ThrowingLogger();
		using var factory = new LocalTinyFfrFactory(new LocalTinyFfrFactoryConfig { Logger = logger });

		var utf8Bytes = Encoding.UTF8.GetBytes("Deliberate filament panic test message.\0");
		InteropResult result;
		fixed (byte* bufferPtr = utf8Bytes) {
			result = LocalNativeUtils.InjectFakeFilamentPanic(bufferPtr);
		}

		Assert.IsFalse(result);
		Assert.Greater(logger.LogCallCount, 0);
	}
}
