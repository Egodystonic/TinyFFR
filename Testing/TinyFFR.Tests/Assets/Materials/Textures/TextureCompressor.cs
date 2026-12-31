// Created on 2026-08-28 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using Egodystonic.TinyFFR.Threading;

namespace Egodystonic.TinyFFR.Assets.Materials;

[TestFixture]
unsafe class TextureCompressorTest {
	const int TestDimension = 64;
	static readonly TextureCompressionFormat[] AllFormats = Enum.GetValues<TextureCompressionFormat>().Where(f => f != TextureCompressionFormat.None).ToArray();

	[SetUp]
	public void SetUpTest() => ThreadSafetyTracker.SetPrimaryThread(Thread.CurrentThread);

	[TearDown]
	public void TearDownTest() => ThreadSafetyTracker.ClearPrimaryThread();

	readonly ref struct CompressedTextureData {
		public ReadOnlySpan<byte> Blocks { get; }
		public TextureCompressionFormat Format { get; }
		public XYPair<int> Dimensions { get; }
		public int MipLevelCount { get; }

		public CompressedTextureData(ReadOnlySpan<byte> blocks, TextureCompressionFormat format, XYPair<int> dimensions, int mipLevelCount) {
			if (format == TextureCompressionFormat.None) {
				throw new ArgumentOutOfRangeException(nameof(format), format, "Compressed texture data can not use an uncompressed format.");
			}
			if (mipLevelCount < 1) {
				throw new ArgumentOutOfRangeException(nameof(mipLevelCount), mipLevelCount, "Mip level count must be positive.");
			}

			Blocks = blocks;
			Format = format;
			Dimensions = dimensions;
			MipLevelCount = mipLevelCount;
		}

		public void GetLevelExtent(int level, out int offset, out int length) {
			if (level < 0 || level >= MipLevelCount) {
				throw new ArgumentOutOfRangeException(nameof(level), level, $"Level must be in range 0 - {MipLevelCount - 1}.");
			}

			offset = 0;
			for (var i = 0; i < level; ++i) {
				offset += TextureCompressor.GetMipLevelSizeBytes(TextureUtils.GetMipLevelDimensions(Dimensions, i), Format);
			}
			length = TextureCompressor.GetMipLevelSizeBytes(TextureUtils.GetMipLevelDimensions(Dimensions, level), Format);
		}

		public ReadOnlySpan<byte> GetLevel(int level) {
			GetLevelExtent(level, out var offset, out var length);
			return Blocks.Slice(offset, length);
		}
	}

	static TexelRgba32[] CreateTestImage() {
		var result = new TexelRgba32[TestDimension * TestDimension];
		for (var y = 0; y < TestDimension; ++y) {
			for (var x = 0; x < TestDimension; ++x) {
				var r = (byte) (x * 4);
				var g = (byte) (y * 4);
				var b = (byte) (((x / 8) + (y / 8)) % 2 == 0 ? 220 : 40);
				var a = (byte) (128 + ((x + y) % 128));
				result[y * TestDimension + x] = new TexelRgba32(r, g, b, a);
			}
		}
		return result;
	}

	static double RoundTrip(TextureCompressionFormat format, Quality quality, bool includeBlue, bool includeAlpha) {
		var original = CreateTestImage();
		var dimensions = new XYPair<int>(TestDimension, TestDimension);

		var compressed = new byte[TextureCompressor.GetCompressedSizeBytes(dimensions, format, includeMipChain: false)];
		TextureCompressor.Compress<TexelRgba32>(original, dimensions, format, quality, TextureDataType.LinearData, includeMipMapGeneration: false, compressed);

		var decoded = new TexelRgba32[original.Length];
		TextureCompressor.Decompress<TexelRgba32>(compressed, dimensions, format, decoded);

		return CalculateTexturePeakSnr(original, decoded, includeBlue, includeAlpha);
	}
	
	static TexelRgba32[] CreateRandomTestImage(XYPair<int> dimensions, int seed) {
		var random = new Random(seed);
		var result = new TexelRgba32[dimensions.Area];
		for (var y = 0; y < dimensions.Y; ++y) {
			for (var x = 0; x < dimensions.X; ++x) {
				var noise = random.Next(48);
				result[y * dimensions.X + x] = new TexelRgba32(
					(byte) ((x * 255 / dimensions.X + noise) & 0xFF),
					(byte) ((y * 255 / dimensions.Y + noise * 2) & 0xFF),
					(byte) (((x / 13 + y / 7) % 2 == 0 ? 200 : 30) + noise),
					(byte) (64 + ((x + y + noise) % 192))
				);
			}
		}
		return result;
	}

	static byte[] Compress(TexelRgba32[] texels, XYPair<int> dimensions, TextureCompressionFormat format, Quality quality, bool includeMips, IJobExecutionFacade? facade) {
		var result = new byte[TextureCompressor.GetCompressedSizeBytes(dimensions, format, includeMips)];
		TextureCompressor.Compress<TexelRgba32>(texels, dimensions, format, quality, TextureDataType.LinearData, includeMips, result, facade);
		return result;
	}

	[Test]
	public void ShouldProduceIdenticalOutputToSerialCompressionForEveryFormatAndQuality() {
		var cases = new (XYPair<int> Dimensions, bool IncludeMips, Quality Quality)[] {
			((1023, 517), true, Quality.VeryLow),
			((1023, 517), true, Quality.Standard),
			((512, 512), false, Quality.Standard),
			((256, 192), true, Quality.VeryHigh)
		};

		foreach (var workerCount in new[] { 1, 7 }) {
			using var pool = new CooperativeThreadPool(new ThreadingConfig { WorkerThreadCount = workerCount });
			foreach (var (dimensions, includeMips, quality) in cases) {
				var texels = CreateRandomTestImage(dimensions, dimensions.X ^ dimensions.Y);
				foreach (var format in AllFormats) {
					var serial = Compress(texels, dimensions, format, quality, includeMips, null);
					var parallel = Compress(texels, dimensions, format, quality, includeMips, pool);
					Assert.IsTrue(serial.AsSpan().SequenceEqual(parallel), $"Mismatch: {workerCount} workers, {dimensions}, mips={includeMips}, {quality}, {format}");
				}
			}
		}
	}

	[Test]
	public void ShouldProduceIdenticalOutputWithSynchronousOrWorkerlessFacades() {
		var dimensions = new XYPair<int>(640, 360);
		var texels = CreateRandomTestImage(dimensions, 1234);
		using var workerlessPool = new CooperativeThreadPool(new ThreadingConfig { WorkerThreadCount = 0 });

		foreach (var format in AllFormats) {
			var reference = Compress(texels, dimensions, format, Quality.Low, true, null);
			Assert.IsTrue(reference.AsSpan().SequenceEqual(Compress(texels, dimensions, format, Quality.Low, true, IJobExecutionFacade.Synchronous)), $"Synchronous mismatch: {format}");
			Assert.IsTrue(reference.AsSpan().SequenceEqual(Compress(texels, dimensions, format, Quality.Low, true, workerlessPool)), $"Workerless mismatch: {format}");
		}
	}

	sealed class NestedCompressionJob {
		public required TexelRgba32[] Texels { get; init; }
		public required XYPair<int> Dimensions { get; init; }
		public required CooperativeThreadPool Pool { get; init; }
		public required CountdownEvent Countdown { get; init; }
		public byte[]? Result { get; set; }
		public Exception? Error { get; set; }
	}

	static byte RunNestedCompression(NestedCompressionJob? job) {
		job!.Result = Compress(job.Texels, job.Dimensions, TextureCompressionFormat.Bc7Linear, Quality.VeryLow, true, job.Pool);
		return 0;
	}

	static void CompleteNestedCompression(NestedCompressionJob? job, Exception? error, byte _) {
		job!.Error = error;
		job.Countdown.Signal();
	}

	[Test, Timeout(180_000)]
	public void ShouldNotDeadlockWhenCompressingFromTheWorkerThreadsItDispatchesTo() {
		const int WorkerCount = 4;
		const int JobCount = WorkerCount * 4;
		var dimensions = new XYPair<int>(512, 512);
		var texels = CreateRandomTestImage(dimensions, 99);
		var expected = Compress(texels, dimensions, TextureCompressionFormat.Bc7Linear, Quality.VeryLow, true, null);

		using var pool = new CooperativeThreadPool(new ThreadingConfig { WorkerThreadCount = WorkerCount });
		using var countdown = new CountdownEvent(JobCount);
		var jobs = new NestedCompressionJob[JobCount];
		for (var i = 0; i < JobCount; ++i) {
			jobs[i] = new NestedCompressionJob { Texels = texels, Dimensions = dimensions, Pool = pool, Countdown = countdown };
			((IJobExecutionFacade) pool).AddWorkerThreadJob(ThreadJob.CreateWithManagedContextUnmanagedResult<NestedCompressionJob, byte>(jobs[i], &RunNestedCompression, &CompleteNestedCompression));
		}

		Assert.IsTrue(countdown.Wait(TimeSpan.FromSeconds(120)), "Nested compression jobs did not complete (possible deadlock).");
		foreach (var job in jobs) {
			Assert.IsNull(job.Error, job.Error?.ToString());
			Assert.IsTrue(expected.AsSpan().SequenceEqual(job.Result), "Nested parallel compression produced different output.");
		}
	}

	[Test]
	public void ShouldRoundTripBc7WithHighFidelity() {
		var psnr = RoundTrip(TextureCompressionFormat.Bc7Linear, Quality.Standard, includeBlue: true, includeAlpha: true);
		Assert.IsTrue(psnr > 35d, $"BC7 round trip PSNR was only {psnr:N2} dB.");
	}

	[Test]
	public void ShouldRoundTripBc7SrgbWithHighFidelity() {
		var psnr = RoundTrip(TextureCompressionFormat.Bc7Srgb, Quality.Standard, includeBlue: true, includeAlpha: true);
		Assert.IsTrue(psnr > 30d, $"BC7 sRGB round trip PSNR was only {psnr:N2} dB.");
	}

	[Test]
	public void ShouldRoundTripBc1WithAcceptableFidelity() {
		var psnr = RoundTrip(TextureCompressionFormat.Bc1Srgb, Quality.VeryLow, includeBlue: true, includeAlpha: false);
		Assert.IsTrue(psnr > 25d, $"BC1 round trip PSNR was only {psnr:N2} dB.");
	}

	[Test]
	public void ShouldRoundTripBc3PreservingAlpha() {
		var psnr = RoundTrip(TextureCompressionFormat.Bc3Srgb, Quality.VeryLow, includeBlue: true, includeAlpha: true);
		Assert.IsTrue(psnr > 25d, $"BC3 round trip PSNR was only {psnr:N2} dB.");
	}

	[Test]
	public void ShouldRoundTripBc5PreservingRedAndGreenChannels() {
		var psnr = RoundTrip(TextureCompressionFormat.Bc5, Quality.Standard, includeBlue: false, includeAlpha: false);
		Assert.IsTrue(psnr > 40d, $"BC5 round trip PSNR was only {psnr:N2} dB.");
	}

	[Test]
	public void ShouldProduceBetterFidelityAtHigherQualityLevels() {
		var lowPsnr = RoundTrip(TextureCompressionFormat.Bc7Linear, Quality.Low, includeBlue: true, includeAlpha: true);
		var highPsnr = RoundTrip(TextureCompressionFormat.Bc7Linear, Quality.VeryHigh, includeBlue: true, includeAlpha: true);
		Assert.IsTrue(highPsnr >= lowPsnr - 0.01d, $"Higher quality produced worse fidelity ({highPsnr:N2} dB vs {lowPsnr:N2} dB).");
	}

	[Test]
	public void ShouldCompressEveryMipLevelIntoContiguousBlockStorage() {
		var dimensions = new XYPair<int>(TestDimension, TestDimension);
		var original = CreateTestImage();
		const TextureCompressionFormat Format = TextureCompressionFormat.Bc7Linear;
		var levelCount = TextureUtils.GetMipLevelCount(dimensions);
		var compressed = new byte[TextureCompressor.GetCompressedSizeBytes(dimensions, Format, includeMipChain: true)];

		TextureCompressor.Compress<TexelRgba32>(original, dimensions, Format, Quality.Standard, TextureDataType.LinearData, includeMipMapGeneration: true, compressed);

		var data = new CompressedTextureData(compressed, Format, dimensions, levelCount);
		for (var level = 0; level < levelCount; ++level) {
			var levelDimensions = TextureUtils.GetMipLevelDimensions(dimensions, level);
			var decoded = new TexelRgba32[levelDimensions.Area];
			TextureCompressor.Decompress<TexelRgba32>(data.GetLevel(level), levelDimensions, Format, decoded);

			var allZero = true;
			foreach (var texel in decoded) {
				if (texel.R != 0 || texel.G != 0 || texel.B != 0) {
					allZero = false;
					break;
				}
			}
			Assert.IsFalse(allZero, $"Mip level {level} decoded to entirely black, suggesting it was never written.");
		}
	}

	[Test]
	public void ShouldCompressNonMultipleOfFourDimensions() {
		foreach (var dimensions in new[] { new XYPair<int>(5, 7), new XYPair<int>(1, 1), new XYPair<int>(3, 3), new XYPair<int>(9, 2) }) {
			var texels = new TexelRgba32[dimensions.Area];
			for (var i = 0; i < texels.Length; ++i) texels[i] = new TexelRgba32((byte) (i * 7), (byte) (i * 3), 100, 255);

			var compressed = new byte[TextureCompressor.GetCompressedSizeBytes(dimensions, TextureCompressionFormat.Bc7Linear, includeMipChain: false)];
			Assert.DoesNotThrow(() => TextureCompressor.Compress<TexelRgba32>(texels, dimensions, TextureCompressionFormat.Bc7Linear, Quality.Standard, TextureDataType.LinearData, false, compressed));

			var decoded = new TexelRgba32[dimensions.Area];
			Assert.DoesNotThrow(() => TextureCompressor.Decompress<TexelRgba32>(compressed, dimensions, TextureCompressionFormat.Bc7Linear, decoded));
		}
	}

	[Test]
	public void ShouldCompressRgb24SourcesByCoercion() {
		var dimensions = new XYPair<int>(TestDimension, TestDimension);
		var texels = new TexelRgb24[dimensions.Area];
		for (var i = 0; i < texels.Length; ++i) texels[i] = new TexelRgb24((byte) (i % 256), (byte) ((i * 3) % 256), 90);

		var compressed = new byte[TextureCompressor.GetCompressedSizeBytes(dimensions, TextureCompressionFormat.Bc7Linear, includeMipChain: false)];
		Assert.DoesNotThrow(() => TextureCompressor.Compress<TexelRgb24>(texels, dimensions, TextureCompressionFormat.Bc7Linear, Quality.Standard, TextureDataType.LinearData, false, compressed));

		var decoded = new TexelRgb24[dimensions.Area];
		TextureCompressor.Decompress<TexelRgb24>(compressed, dimensions, TextureCompressionFormat.Bc7Linear, decoded);

		var sumSquaredError = 0d;
		for (var i = 0; i < texels.Length; ++i) {
			sumSquaredError += Math.Pow(texels[i].R - decoded[i].R, 2);
			sumSquaredError += Math.Pow(texels[i].G - decoded[i].G, 2);
			sumSquaredError += Math.Pow(texels[i].B - decoded[i].B, 2);
		}
		var meanSquaredError = sumSquaredError / (texels.Length * 3);
		var psnr = meanSquaredError <= 0d ? Double.PositiveInfinity : 10d * Math.Log10(255d * 255d / meanSquaredError);
		Assert.IsTrue(psnr > 30d, $"RGB24 source round trip PSNR was only {psnr:N2} dB.");
	}

	[Test]
	public void ShouldRejectUncompressedFormatWhenCompressingOrDecompressing() {
		var dimensions = new XYPair<int>(4, 4);
		var texels = new TexelRgba32[dimensions.Area];
		var buffer = new byte[64];

		Assert.Throws<ArgumentOutOfRangeException>(() => TextureCompressor.Compress<TexelRgba32>(texels, dimensions, TextureCompressionFormat.None, Quality.Standard, TextureDataType.LinearData, false, buffer));
		Assert.Throws<ArgumentOutOfRangeException>(() => TextureCompressor.Decompress<TexelRgba32>(buffer, dimensions, TextureCompressionFormat.None, texels));
	}

	[Test]
	public void ShouldCorrectlyCalculateMipLevelCounts() {
		Assert.AreEqual(1, TextureUtils.GetMipLevelCount(new(1, 1)));
		Assert.AreEqual(2, TextureUtils.GetMipLevelCount(new(2, 2)));
		Assert.AreEqual(2, TextureUtils.GetMipLevelCount(new(2, 1)));
		Assert.AreEqual(3, TextureUtils.GetMipLevelCount(new(4, 4)));
		Assert.AreEqual(9, TextureUtils.GetMipLevelCount(new(256, 256)));
		Assert.AreEqual(11, TextureUtils.GetMipLevelCount(new(1024, 1)));
		Assert.AreEqual(11, TextureUtils.GetMipLevelCount(new(1024, 512)));
		Assert.AreEqual(3, TextureUtils.GetMipLevelCount(new(5, 7)));
		Assert.AreEqual(4, TextureUtils.GetMipLevelCount(new(9, 3)));

		Assert.Throws<ArgumentOutOfRangeException>(() => TextureUtils.GetMipLevelCount(new(0, 4)));
		Assert.Throws<ArgumentOutOfRangeException>(() => TextureUtils.GetMipLevelCount(new(4, -1)));
	}

	[Test]
	public void ShouldCorrectlyCalculateMipLevelDimensions() {
		Assert.AreEqual(new XYPair<int>(256, 128), TextureUtils.GetMipLevelDimensions(new(256, 128), 0));
		Assert.AreEqual(new XYPair<int>(128, 64), TextureUtils.GetMipLevelDimensions(new(256, 128), 1));
		Assert.AreEqual(new XYPair<int>(1, 1), TextureUtils.GetMipLevelDimensions(new(256, 128), 8));

		Assert.AreEqual(new XYPair<int>(1, 4), TextureUtils.GetMipLevelDimensions(new(2, 8), 1));
		Assert.AreEqual(new XYPair<int>(1, 2), TextureUtils.GetMipLevelDimensions(new(2, 8), 2));
		Assert.AreEqual(new XYPair<int>(1, 1), TextureUtils.GetMipLevelDimensions(new(2, 8), 3));

		Assert.AreEqual(new XYPair<int>(2, 3), TextureUtils.GetMipLevelDimensions(new(5, 7), 1));
		Assert.AreEqual(new XYPair<int>(1, 1), TextureUtils.GetMipLevelDimensions(new(5, 7), 2));

		Assert.Throws<ArgumentOutOfRangeException>(() => TextureUtils.GetMipLevelDimensions(new(4, 4), -1));
	}

	[Test]
	public void ShouldCorrectlyCalculateBlockCountsAndSizes() {
		Assert.AreEqual(1, TextureCompressor.GetBlockCount(new(1, 1)));
		Assert.AreEqual(1, TextureCompressor.GetBlockCount(new(4, 4)));
		Assert.AreEqual(4, TextureCompressor.GetBlockCount(new(8, 8)));
		Assert.AreEqual(4, TextureCompressor.GetBlockCount(new(5, 5)));
		Assert.AreEqual(6, TextureCompressor.GetBlockCount(new(9, 7)));
		Assert.AreEqual(64 * 64, TextureCompressor.GetBlockCount(new(256, 256)));

		Assert.Throws<ArgumentOutOfRangeException>(() => TextureCompressor.GetBlockCount(new(0, 4)));
		Assert.Throws<ArgumentOutOfRangeException>(() => TextureCompressor.GetBlockCount(new(4, -1)));

		Assert.AreEqual(8, TextureCompressor.GetFormatBlockSizeBytes(TextureCompressionFormat.Bc1Srgb));
		Assert.AreEqual(16, TextureCompressor.GetFormatBlockSizeBytes(TextureCompressionFormat.Bc3Srgb));
		Assert.AreEqual(16, TextureCompressor.GetFormatBlockSizeBytes(TextureCompressionFormat.Bc5));
		Assert.AreEqual(16, TextureCompressor.GetFormatBlockSizeBytes(TextureCompressionFormat.Bc7Srgb));
		Assert.AreEqual(16, TextureCompressor.GetFormatBlockSizeBytes(TextureCompressionFormat.Bc7Linear));

		Assert.AreEqual(64 * 64 * 16, TextureCompressor.GetMipLevelSizeBytes(new(256, 256), TextureCompressionFormat.Bc7Srgb));
		Assert.AreEqual(64 * 64 * 8, TextureCompressor.GetMipLevelSizeBytes(new(256, 256), TextureCompressionFormat.Bc1Srgb));
	}

	[Test]
	public void ShouldCorrectlyCalculateTotalCompressedSizesIncludingMipChain() {
		Assert.AreEqual(16, TextureCompressor.GetCompressedSizeBytes(new(4, 4), TextureCompressionFormat.Bc7Srgb, includeMipChain: false));

		var expected = 0;
		for (var level = 0; level < TextureUtils.GetMipLevelCount(new(256, 256)); ++level) {
			expected += TextureCompressor.GetMipLevelSizeBytes(TextureUtils.GetMipLevelDimensions(new(256, 256), level), TextureCompressionFormat.Bc7Srgb);
		}
		Assert.AreEqual(expected, TextureCompressor.GetCompressedSizeBytes(new(256, 256), TextureCompressionFormat.Bc7Srgb, includeMipChain: true));

		Assert.AreEqual(256 * 256 * 4, TextureCompressor.GetNonCompressedSizeBytes(new(256, 256), 4, includeMipChain: false));
		Assert.IsTrue(TextureCompressor.GetNonCompressedSizeBytes(new(256, 256), 4, includeMipChain: true) > 256 * 256 * 4);

		Assert.Throws<ArgumentOutOfRangeException>(() => TextureCompressor.GetCompressedSizeBytes(new(4, 4), TextureCompressionFormat.None, false));
	}

	[Test]
	public void ShouldCorrectlyDetermineLevelExtentsForCompressedData() {
		var dimensions = new XYPair<int>(64, 64);
		const TextureCompressionFormat Format = TextureCompressionFormat.Bc7Srgb;
		var levelCount = TextureUtils.GetMipLevelCount(dimensions);
		var totalSize = TextureCompressor.GetCompressedSizeBytes(dimensions, Format, includeMipChain: true);
		var buffer = new byte[totalSize];

		var data = new CompressedTextureData(buffer, Format, dimensions, levelCount);

		var runningOffset = 0;
		for (var level = 0; level < levelCount; ++level) {
			data.GetLevelExtent(level, out var offset, out var length);
			Assert.AreEqual(runningOffset, offset);
			Assert.AreEqual(TextureCompressor.GetMipLevelSizeBytes(TextureUtils.GetMipLevelDimensions(dimensions, level), Format), length);
			Assert.AreEqual(length, data.GetLevel(level).Length);
			runningOffset += length;
		}

		Assert.AreEqual(totalSize, runningOffset);
	}

	[Test]
	public void ShouldNotDarkenSrgbTexturesWhenGeneratingMipLevels() {
		const byte MidGrey = 128;
		var source = new TexelRgba32[4 * 4];
		Array.Fill(source, new TexelRgba32(MidGrey, MidGrey, MidGrey, 200));
		var destination = new TexelRgba32[2 * 2];

		TextureUtils.GenerateNextMipLevel(source, new(4, 4), destination, TextureDataType.ColorSrgb);

		foreach (var texel in destination) {
			Assert.AreEqual(MidGrey, texel.R, 1d);
			Assert.AreEqual(MidGrey, texel.G, 1d);
			Assert.AreEqual(MidGrey, texel.B, 1d);
			Assert.AreEqual(200, texel.A, 1d);
		}
	}

	[Test]
	public void ShouldAverageSrgbTexturesInLinearSpace() {
		var source = new TexelRgba32[2 * 2];
		source[0] = new TexelRgba32(0, 0, 0, 0);
		source[1] = new TexelRgba32(255, 255, 255, 255);
		source[2] = new TexelRgba32(0, 0, 0, 0);
		source[3] = new TexelRgba32(255, 255, 255, 255);
		var destination = new TexelRgba32[1];

		TextureUtils.GenerateNextMipLevel(source, new(2, 2), destination, TextureDataType.ColorSrgb);

		var expectedSrgb = ColorVect.LinearToSrgb(0.5f) * 255f;
		Assert.AreEqual(expectedSrgb, destination[0].R, 1.5d);
		Assert.IsTrue(destination[0].R > 180, $"Expected sRGB-correct average well above the naive 128, but was {destination[0].R}.");

		Assert.AreEqual(128, destination[0].A, 1d);
	}

	[Test]
	public void ShouldDispatchMipMapFilteringAccordingToDataType() {
		var source = new TexelRgba32[2 * 2];
		source[0] = new TexelRgba32(0, 0, 0, 0);
		source[1] = new TexelRgba32(255, 255, 255, 255);
		source[2] = new TexelRgba32(0, 0, 0, 0);
		source[3] = new TexelRgba32(255, 255, 255, 255);
		var destination = new TexelRgba32[1];

		foreach (var linearDataType in new[] { TextureDataType.LinearData, TextureDataType.LinearDataTwoChannelMax }) {
			TextureUtils.GenerateNextMipLevel(source, new(2, 2), destination, linearDataType);
			Assert.AreEqual(128, destination[0].R, 1d, $"{linearDataType} must average arithmetically, not through the sRGB transfer function.");
		}

		TextureUtils.GenerateNextMipLevel(source, new(2, 2), destination, TextureDataType.ColorSrgb);
		Assert.IsTrue(destination[0].R > 180, "StandardRgb must decode to linear before averaging, otherwise mip levels darken.");
	}

	[Test]
	public void ShouldRenormalizeVectorTexturesWhenGeneratingMipLevels() {
		static TexelRgba32 Encode(float x, float y, float z) {
			return new TexelRgba32(
				(byte) MathF.Round((x * 0.5f + 0.5f) * 255f),
				(byte) MathF.Round((y * 0.5f + 0.5f) * 255f),
				(byte) MathF.Round((z * 0.5f + 0.5f) * 255f),
				255
			);
		}

		var source = new TexelRgba32[2 * 2];
		source[0] = Encode(0.6f, 0f, 0.8f);
		source[1] = Encode(-0.6f, 0f, 0.8f);
		source[2] = Encode(0f, 0.6f, 0.8f);
		source[3] = Encode(0f, -0.6f, 0.8f);
		var destination = new TexelRgba32[1];

		TextureUtils.GenerateNextMipLevel(source, new(2, 2), destination, TextureDataType.LinearDataUnitVector);

		var x = destination[0].R / 255f * 2f - 1f;
		var y = destination[0].G / 255f * 2f - 1f;
		var z = destination[0].B / 255f * 2f - 1f;
		var length = MathF.Sqrt(x * x + y * y + z * z);

		Assert.AreEqual(1f, length, 0.01f);
		Assert.AreEqual(0f, x, 0.01f);
		Assert.AreEqual(0f, y, 0.01f);
		Assert.AreEqual(1f, z, 0.01f);
	}

	[Test]
	public void ShouldNotRenormalizeTwoChannelDataWhenGeneratingMipLevels() {
		var source = new TexelRgba32[2 * 2];
		source[0] = new TexelRgba32(100, 200, 0, 255);
		source[1] = new TexelRgba32(100, 200, 0, 255);
		source[2] = new TexelRgba32(100, 200, 0, 255);
		source[3] = new TexelRgba32(100, 200, 0, 255);
		var destination = new TexelRgba32[1];

		TextureUtils.GenerateNextMipLevel(source, new(2, 2), destination, TextureDataType.LinearDataTwoChannelMax);

		Assert.AreEqual(100, destination[0].R, 1d, "Two-channel data must be averaged as scalars; renormalising it corrupts clear coat maps.");
		Assert.AreEqual(200, destination[0].G, 1d);
	}

	[Test]
	public void ShouldClampToEdgeWhenGeneratingMipLevelsForOddDimensions() {
		var source = new TexelRgba32[3 * 3];
		for (var i = 0; i < source.Length; ++i) source[i] = new TexelRgba32((byte) (i * 10), 0, 0, 255);
		var destination = new TexelRgba32[1];

		Assert.DoesNotThrow(() => TextureUtils.GenerateNextMipLevel(source, new(3, 3), destination, TextureDataType.LinearData));
	}

	static TextureCompressionFormat RecommendIgnoringSupport(TexelType texelType, TextureDataType dataType, Quality quality) {
		return TextureCompressor.GetRecommendedFormat(
			new XYPair<int>(256, 256),
			texelType,
			dataType,
			quality,
			textureAllowsDynamicWrites: false,
			includesMipMapGeneration: true,
			includeUnsupportedFormats: true
		);
	}

	[Test]
	public void ShouldSelectAppropriateCompressionFormatsPerTextureSemantic() {
		Assert.AreEqual(TextureCompressionFormat.Bc1Srgb, RecommendIgnoringSupport(TexelType.Rgb24, TextureDataType.ColorSrgb, Quality.VeryLow));
		Assert.AreEqual(TextureCompressionFormat.Bc3Srgb, RecommendIgnoringSupport(TexelType.Rgba32, TextureDataType.ColorSrgb, Quality.VeryLow));

		foreach (var quality in new[] { Quality.Low, Quality.Standard, Quality.High, Quality.VeryHigh }) {
			Assert.AreEqual(TextureCompressionFormat.Bc7Srgb, RecommendIgnoringSupport(TexelType.Rgb24, TextureDataType.ColorSrgb, quality));
			Assert.AreEqual(TextureCompressionFormat.Bc7Srgb, RecommendIgnoringSupport(TexelType.Rgba32, TextureDataType.ColorSrgb, quality));
		}

		foreach (var quality in Enum.GetValues<Quality>()) {
			Assert.AreEqual(TextureCompressionFormat.Bc7Linear, RecommendIgnoringSupport(TexelType.Rgb24, TextureDataType.LinearData, quality));
			Assert.AreEqual(TextureCompressionFormat.Bc5, RecommendIgnoringSupport(TexelType.Rgb24, TextureDataType.LinearDataUnitVector, quality));
			Assert.AreEqual(TextureCompressionFormat.Bc5, RecommendIgnoringSupport(TexelType.Rgb24, TextureDataType.LinearDataTwoChannelMax, quality));
		}
	}

	[Test]
	public void ShouldNeverSelectBc1ForTexturesCarryingAlpha() {
		foreach (var quality in Enum.GetValues<Quality>()) {
			Assert.AreNotEqual(TextureCompressionFormat.Bc1Srgb, RecommendIgnoringSupport(TexelType.Rgba32, TextureDataType.ColorSrgb, quality));
		}
	}

	[Test]
	public void ShouldNeverSelectS3tcFormatsForLinearDataTextures() {
		foreach (var quality in Enum.GetValues<Quality>()) {
			foreach (var dataType in Enum.GetValues<TextureDataType>()) {
				if (dataType == TextureDataType.ColorSrgb) continue;
				foreach (var texelType in new[] { TexelType.Rgb24, TexelType.Rgba32 }) {
					var format = RecommendIgnoringSupport(texelType, dataType, quality);
					Assert.AreNotEqual(TextureCompressionFormat.Bc1Srgb, format);
					Assert.AreNotEqual(TextureCompressionFormat.Bc3Srgb, format);
				}
			}
		}
	}

	[Test]
	public void ShouldReportUncompressedFormatAsAlwaysSupported() {
		Assert.IsTrue(TextureCompressor.FormatIsSupported(TextureCompressionFormat.None));
		Assert.Throws<ArgumentOutOfRangeException>(() => TextureCompressor.FormatIsSupported((TextureCompressionFormat) 99));
	}

	[Test]
	public void ShouldNotCompressWhenDisabledOrDynamicallyWritable() {
		Assert.AreEqual(
			TextureCompressionFormat.None,
			TextureCompressor.GetRecommendedFormat(new(256, 256), TexelType.Rgba32, TextureDataType.ColorSrgb, null, false, true, includeUnsupportedFormats: true)
		);
		Assert.AreEqual(
			TextureCompressionFormat.None,
			TextureCompressor.GetRecommendedFormat(new(256, 256), TexelType.Rgba32, TextureDataType.ColorSrgb, Quality.Standard, true, true, includeUnsupportedFormats: true)
		);
	}

	[Test]
	public void ShouldNotCompressUnalignedDimensionsWhenEnvironmentRequiresAlignment() {
		static TextureCompressionFormat Recommend(XYPair<int> dimensions, bool environmentRequiresBlockAlignedDimensions) {
			return TextureCompressor.GetRecommendedFormat(
				dimensions,
				TexelType.Rgba32,
				TextureDataType.ColorSrgb,
				Quality.Standard,
				textureAllowsDynamicWrites: false,
				includesMipMapGeneration: true,
				includeUnsupportedFormats: true,
				environmentRequiresBlockAlignedDimensions
			);
		}

		foreach (var dimensions in new XYPair<int>[] { new(256, 256), new(1000, 500), new(1024, 12) }) {
			Assert.AreEqual(TextureCompressionFormat.Bc7Srgb, Recommend(dimensions, environmentRequiresBlockAlignedDimensions: true));
			Assert.AreEqual(TextureCompressionFormat.Bc7Srgb, Recommend(dimensions, environmentRequiresBlockAlignedDimensions: false));
		}
		foreach (var dimensions in new XYPair<int>[] { new(211, 211), new(256, 254), new(254, 256) }) {
			Assert.AreEqual(TextureCompressionFormat.None, Recommend(dimensions, environmentRequiresBlockAlignedDimensions: true));
			Assert.AreEqual(TextureCompressionFormat.Bc7Srgb, Recommend(dimensions, environmentRequiresBlockAlignedDimensions: false));
		}
	}

	[Test]
	public void ShouldMapQualityLevelsOntoMonotonicEffortLevels() {
		var previous = Int32.MinValue;
		foreach (var quality in new[] { Quality.VeryLow, Quality.Low, Quality.Standard, Quality.High, Quality.VeryHigh }) {
			var effort = TextureCompressor.ConvertCompressionQualityToEffortInteger(quality);
			Assert.IsTrue(
				effort >= TextureCompressor.MinEffortLevel && effort <= TextureCompressor.MaxEffortLevel,
				$"Effort for {quality} ({effort}) fell outside the range the native encoder accepts."
			);
			Assert.IsTrue(effort >= previous, $"Effort for {quality} ({effort}) regressed below the previous level ({previous}).");
			previous = effort;
		}
	}
}
