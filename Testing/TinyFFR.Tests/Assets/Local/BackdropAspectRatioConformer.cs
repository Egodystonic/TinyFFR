// Created on 2026-10-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.IO;
using System.Numerics;
using System.Text;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources.Memory;

namespace Egodystonic.TinyFFR.Assets.Local;

[TestFixture]
class BackdropAspectRatioConformerTest {
	static byte[] CreateRgbe(int width, int height, Func<int, int, (byte R, byte G, byte B, byte E)> texelSelector) {
		var result = new byte[width * height * 4];
		for (var y = 0; y < height; ++y) {
			for (var x = 0; x < width; ++x) {
				var (r, g, b, e) = texelSelector(x, y);
				var i = (y * width + x) * 4;
				result[i] = r;
				result[i + 1] = g;
				result[i + 2] = b;
				result[i + 3] = e;
			}
		}
		return result;
	}

	static byte[] CreateHdrFile(int width, int height, byte[] rgbe, bool useRle, string? resolutionLine = null) {
		var stream = new MemoryStream();
		var header = "#?RADIANCE\n# Created with Blender\nEXPOSURE=          1.0000000000000\nFORMAT=32-bit_rle_rgbe\n\n" + (resolutionLine ?? $"-Y {height} +X {width}") + "\n";
		stream.Write(Encoding.ASCII.GetBytes(header));

		for (var y = 0; y < height; ++y) {
			if (!useRle) {
				stream.Write(rgbe, y * width * 4, width * 4);
				continue;
			}
			stream.WriteByte(0x02);
			stream.WriteByte(0x02);
			stream.WriteByte((byte) (width >> 8));
			stream.WriteByte((byte) (width & 0xFF));
			for (var channel = 0; channel < 4; ++channel) {
				var x = 0;
				while (x < width) {
					var value = rgbe[(y * width + x) * 4 + channel];
					var runLength = 1;
					while (x + runLength < width && runLength < 127 && rgbe[(y * width + x + runLength) * 4 + channel] == value) ++runLength;
					if (runLength >= 3) {
						stream.WriteByte((byte) (128 + runLength));
						stream.WriteByte(value);
						x += runLength;
						continue;
					}
					var literalLength = Math.Min(Math.Min(runLength, 128), width - x);
					stream.WriteByte((byte) literalLength);
					for (var i = 0; i < literalLength; ++i) stream.WriteByte(rgbe[(y * width + x + i) * 4 + channel]);
					x += literalLength;
				}
			}
		}
		return stream.ToArray();
	}

	static float[] DecodeRgbe(byte[] rgbe) {
		var result = new float[rgbe.Length / 4 * 3];
		BackdropAspectRatioConformer.DecodeRow(rgbe, result);
		return result;
	}

	static (int Width, int Height, float[] Texels) ConformHdr(byte[] file, BackdropAspectRatioCorrection correction) {
		using var heapPool = new HeapPool();
		using var rgbe = BackdropAspectRatioConformer.DecodeRgbe(heapPool, file, out var width, out var height);
		using var result = BackdropAspectRatioConformer.Conform(heapPool, new BackdropAspectRatioConformer.RgbeRowSource(rgbe.Span, width, height), correction, out var outputWidth, out var outputHeight);
		Assert.AreEqual(outputWidth * outputHeight * 3, result.Span.Length);
		return (outputWidth, outputHeight, result.Span.ToArray());
	}

	static (int Width, int Height, float[] Texels) ConformLinear(float[] texels, int width, int height, int floatsPerTexel, BackdropAspectRatioCorrection correction) {
		using var heapPool = new HeapPool();
		using var result = BackdropAspectRatioConformer.Conform(heapPool, new BackdropAspectRatioConformer.LinearRowSource(texels, width, height, floatsPerTexel), correction, out var outputWidth, out var outputHeight);
		return (outputWidth, outputHeight, result.Span.ToArray());
	}

	static Vector3 Texel(float[] texels, int texelIndex) => new(texels[texelIndex * 3], texels[texelIndex * 3 + 1], texels[texelIndex * 3 + 2]);

	static (byte R, byte G, byte B, byte E) GradientTexel(int x, int y) => ((byte) (128 + x * 7 % 128), (byte) (128 + y * 13 % 128), (byte) (x * y % 256), (byte) (120 + (x + y) % 16));

	[Test]
	public void ShouldParseBlenderStyleHeader() {
		var file = CreateHdrFile(16, 9, CreateRgbe(16, 9, GradientTexel), useRle: false);
		Assert.IsTrue(BackdropAspectRatioConformer.TryReadHeader(file, out var width, out var height, out var dataOffset, out var isStandardOrientation));
		Assert.AreEqual(16, width);
		Assert.AreEqual(9, height);
		Assert.IsTrue(isStandardOrientation);
		Assert.AreEqual(file.Length - 16 * 9 * 4, dataOffset);
	}

	[Test]
	public void ShouldReportNonStandardOrientations() {
		var rgbe = CreateRgbe(16, 9, GradientTexel);
		Assert.IsTrue(BackdropAspectRatioConformer.TryReadHeader(CreateHdrFile(16, 9, rgbe, false, "+Y 9 +X 16"), out _, out _, out _, out var flipped));
		Assert.IsFalse(flipped);
		Assert.IsTrue(BackdropAspectRatioConformer.TryReadHeader(CreateHdrFile(16, 9, rgbe, false, "+X 16 -Y 9"), out var width, out var height, out _, out var xFirst));
		Assert.IsFalse(xFirst);
		Assert.AreEqual(16, width);
		Assert.AreEqual(9, height);

		var (conformedWidth, conformedHeight, _) = ConformHdr(CreateHdrFile(16, 9, rgbe, false, "+Y 9 +X 16"), BackdropAspectRatioCorrection.Stretch);
		Assert.AreEqual(18, conformedWidth);
		Assert.AreEqual(9, conformedHeight);
	}

	[Test]
	public void ShouldRejectFilesWithoutResolutionLine() {
		Assert.IsFalse(BackdropAspectRatioConformer.TryReadHeader(Encoding.ASCII.GetBytes("#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n"), out _, out _, out _, out _));
		Assert.IsFalse(BackdropAspectRatioConformer.TryReadHeader(Encoding.ASCII.GetBytes("not an hdr file"), out _, out _, out _, out _));
	}

	[Test]
	public void ShouldDecodeRleAndFlatScanlinesIdentically() {
		const int Width = 37;
		const int Height = 5;
		var rgbe = CreateRgbe(Width, Height, (x, y) => x < 20 ? ((byte) 200, (byte) 150, (byte) 100, (byte) 130) : GradientTexel(x, y));

		foreach (var useRle in new[] { false, true }) {
			var file = CreateHdrFile(Width, Height, rgbe, useRle);
			Assert.IsTrue(BackdropAspectRatioConformer.TryReadHeader(file, out _, out _, out var dataOffset, out _));
			var decoded = new byte[rgbe.Length];
			BackdropAspectRatioConformer.DecodeScanlines(file.AsSpan(dataOffset), Width, Height, decoded);
			CollectionAssert.AreEqual(rgbe, decoded, $"RLE: {useRle}");
		}
	}

	[Test]
	public void ShouldThrowOnTruncatedPixelData() {
		var file = CreateHdrFile(16, 9, CreateRgbe(16, 9, GradientTexel), useRle: true);
		Assert.IsTrue(BackdropAspectRatioConformer.TryReadHeader(file, out _, out _, out var dataOffset, out _));
		var decoded = new byte[16 * 9 * 4];
		Assert.Throws<InvalidDataException>(() => BackdropAspectRatioConformer.DecodeScanlines(file.AsSpan(dataOffset, (file.Length - dataOffset) / 2), 16, 9, decoded));
	}

	[Test]
	public void ShouldCorrectlyDetermineSupportedBackdropShapes() {
		Assert.IsTrue(BackdropAspectRatioConformer.IsSupportedBackdropShape(8192, 4096));
		Assert.IsTrue(BackdropAspectRatioConformer.IsSupportedBackdropShape(1000, 500));
		Assert.IsTrue(BackdropAspectRatioConformer.IsSupportedBackdropShape(4096, 3072));
		Assert.IsTrue(BackdropAspectRatioConformer.IsSupportedBackdropShape(3072, 4096));
		Assert.IsFalse(BackdropAspectRatioConformer.IsSupportedBackdropShape(4000, 3000));
		Assert.IsFalse(BackdropAspectRatioConformer.IsSupportedBackdropShape(7680, 4320));
		Assert.IsFalse(BackdropAspectRatioConformer.IsSupportedBackdropShape(1024, 1024));
	}

	[Test]
	public void ShouldCorrectlyDetermineConformedDimensions() {
		void AssertDimensions(int width, int height, BackdropAspectRatioCorrection correction, int expectedWidth, int expectedHeight) {
			BackdropAspectRatioConformer.GetConformedDimensions(width, height, correction, out var outputWidth, out var outputHeight);
			Assert.AreEqual(expectedWidth, outputWidth, $"{width}x{height} {correction}");
			Assert.AreEqual(expectedHeight, outputHeight, $"{width}x{height} {correction}");
		}

		AssertDimensions(7680, 4320, BackdropAspectRatioCorrection.Stretch, 8640, 4320);
		AssertDimensions(7680, 4320, BackdropAspectRatioCorrection.PadWithAverageColor, 8640, 4320);
		AssertDimensions(7680, 4320, BackdropAspectRatioCorrection.MirrorTile, 8640, 4320);
		AssertDimensions(3001, 1000, BackdropAspectRatioCorrection.Stretch, 3002, 1501);
		AssertDimensions(3001, 1000, BackdropAspectRatioCorrection.PadWithEdgeColor, 3002, 1501);
		AssertDimensions(1000, 1000, BackdropAspectRatioCorrection.MirrorTile, 2000, 1000);
		AssertDimensions(100, 30000, BackdropAspectRatioCorrection.Stretch, BackdropAspectRatioConformer.MaxOutputWidth, BackdropAspectRatioConformer.MaxOutputWidth / 2);

		Assert.Throws<InvalidOperationException>(() => BackdropAspectRatioConformer.GetConformedDimensions(100, 30000, BackdropAspectRatioCorrection.PadWithEdgeColor, out _, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => BackdropAspectRatioConformer.GetConformedDimensions(16, 9, BackdropAspectRatioCorrection.Throw, out _, out _));
	}

	static readonly Vector3 Red = new(3f, 0f, 0f);
	static readonly Vector3 Green = new(0f, 2f, 0f);
	static readonly Vector3 Blue = new(0f, 0f, 4f);
	static readonly Vector3 Grey = new(0.5f, 0.5f, 0.5f);

	static float[] CreateLinear(int width, int height, int floatsPerTexel, Func<int, int, Vector3> texelSelector) {
		var result = new float[width * height * floatsPerTexel];
		for (var y = 0; y < height; ++y) {
			for (var x = 0; x < width; ++x) {
				var color = texelSelector(x, y);
				var i = (y * width + x) * floatsPerTexel;
				result[i] = color.X;
				result[i + 1] = color.Y;
				result[i + 2] = color.Z;
				if (floatsPerTexel > 3) result[i + 3] = 0.25f;
			}
		}
		return result;
	}

	static void AssertColor(Vector3 expected, Vector3 actual, string message) {
		var tolerance = MathF.Max(expected.X, MathF.Max(expected.Y, expected.Z)) * 1E-5f;
		Assert.AreEqual(expected.X, actual.X, tolerance, message);
		Assert.AreEqual(expected.Y, actual.Y, tolerance, message);
		Assert.AreEqual(expected.Z, actual.Z, tolerance, message);
	}

	[Test]
	public void ShouldReadLinearSourcesOfAnyStride([Values(3, 4)] int floatsPerTexel) {
		const int Width = 5;
		const int Height = 3;
		var source = CreateLinear(Width, Height, floatsPerTexel, (x, y) => new(x, y, x * y));
		using var result = BackdropAspectRatioConformer.ReadAllRows(new BackdropAspectRatioConformer.LinearRowSource(source, Width, Height, floatsPerTexel));
		var texels = result.Span.ToArray();
		Assert.AreEqual(Width * Height * 3, texels.Length);
		for (var y = 0; y < Height; ++y) {
			for (var x = 0; x < Width; ++x) Assert.AreEqual(new Vector3(x, y, x * y), Texel(texels, y * Width + x), $"{x},{y}");
		}
	}

	[Test]
	public void ShouldRejectUndersizedSources() {
		Assert.Throws<ArgumentException>(() => _ = new BackdropAspectRatioConformer.LinearRowSource(new float[15], 2, 2, 4));
		Assert.Throws<ArgumentOutOfRangeException>(() => _ = new BackdropAspectRatioConformer.LinearRowSource(new float[8], 2, 2, 2));
		Assert.Throws<ArgumentException>(() => _ = new BackdropAspectRatioConformer.RgbeRowSource(new byte[15], 2, 2));
	}

	[Test]
	public void ShouldPreserveConstantColorWhenStretching([Values(BackdropAspectRatioCorrection.Stretch, BackdropAspectRatioCorrection.MirrorTile)] BackdropAspectRatioCorrection correction) {
		var file = CreateHdrFile(16, 9, CreateRgbe(16, 9, (_, _) => (200, 150, 100, 130)), useRle: true);
		var expected = Texel(DecodeRgbe(CreateRgbe(1, 1, (_, _) => (200, 150, 100, 130))), 0);
		var (width, height, texels) = ConformHdr(file, correction);
		Assert.AreEqual(width, height * 2);
		for (var i = 0; i < width * height; ++i) Assert.AreEqual(expected, Texel(texels, i), $"texel {i}");
	}

	[Test]
	public void ShouldPadAroundUnmodifiedSource([Values(BackdropAspectRatioCorrection.PadWithAverageColor, BackdropAspectRatioCorrection.PadWithEdgeColor)] BackdropAspectRatioCorrection correction) {
		const int Width = 16;
		const int Height = 9;
		var source = DecodeRgbe(CreateRgbe(Width, Height, GradientTexel));
		var (width, height, texels) = ConformHdr(CreateHdrFile(Width, Height, CreateRgbe(Width, Height, GradientTexel), useRle: true), correction);
		Assert.AreEqual(18, width);
		Assert.AreEqual(9, height);

		for (var y = 0; y < height; ++y) {
			for (var x = 1; x < 17; ++x) Assert.AreEqual(Texel(source, y * Width + x - 1), Texel(texels, y * width + x), $"{x},{y}");
		}
	}

	[Test]
	public void ShouldPadWithAverageColor([Values(3, 4)] int floatsPerTexel) {
		const int Width = 16;
		const int Height = 9;
		var source = CreateLinear(Width, Height, floatsPerTexel, (x, _) => x < Width / 4 ? Red : Blue);
		var expected = Red * 0.25f + Blue * 0.75f;

		var (width, height, texels) = ConformLinear(source, Width, Height, floatsPerTexel, BackdropAspectRatioCorrection.PadWithAverageColor);
		Assert.AreEqual(18, width);
		for (var y = 0; y < height; ++y) {
			AssertColor(expected, Texel(texels, y * width), $"left band, row {y}");
			AssertColor(expected, Texel(texels, y * width + 17), $"right band, row {y}");
		}
	}

	[Test]
	public void ShouldPadSidesWithEdgeColorGradient() {
		const int Width = 10;
		const int Height = 15;
		var source = CreateLinear(Width, Height, 4, (x, _) => x == 0 ? Red : x == Width - 1 ? Blue : Grey);

		var (width, height, texels) = ConformLinear(source, Width, Height, 4, BackdropAspectRatioCorrection.PadWithEdgeColor);
		Assert.AreEqual(30, width);
		Assert.AreEqual(15, height);
		const int ImageStart = 10;
		const int RightBandStart = 20;
		const int BandLength = 20;

		var bandOrder = Enumerable.Range(RightBandStart, width - RightBandStart).Concat(Enumerable.Range(0, ImageStart)).ToArray();
		Assert.AreEqual(BandLength, bandOrder.Length);
		for (var y = 0; y < height; ++y) {
			var previousRed = -1f;
			for (var d = 0; d < BandLength; ++d) {
				var color = Texel(texels, y * width + bandOrder[d]);
				Assert.AreEqual(Texel(texels, bandOrder[d]), color, $"row {y} band texel {d} differs from row 0");
				Assert.GreaterOrEqual(color.X, previousRed, $"row {y} band texel {d}");
				previousRed = color.X;
			}
			AssertColor(Vector3.Lerp(Blue, Red, 0.5f / BandLength), Texel(texels, y * width + RightBandStart), $"next to right edge, row {y}");
			AssertColor(Vector3.Lerp(Blue, Red, (BandLength - 0.5f) / BandLength), Texel(texels, y * width + ImageStart - 1), $"next to left edge, row {y}");
			AssertColor(Red, Texel(texels, y * width + ImageStart), $"source left edge, row {y}");
			AssertColor(Blue, Texel(texels, y * width + RightBandStart - 1), $"source right edge, row {y}");
		}
	}

	[Test]
	public void ShouldPadTopAndBottomWithEdgeColor() {
		const int Width = 40;
		const int Height = 10;
		var source = CreateLinear(Width, Height, 3, (_, y) => y == 0 ? Red : y == Height - 1 ? Green : Grey);

		var (width, height, texels) = ConformLinear(source, Width, Height, 3, BackdropAspectRatioCorrection.PadWithEdgeColor);
		Assert.AreEqual(40, width);
		Assert.AreEqual(20, height);
		for (var x = 0; x < width; ++x) {
			for (var y = 0; y < 5; ++y) AssertColor(Red, Texel(texels, y * width + x), $"top band {x},{y}");
			for (var y = 15; y < 20; ++y) AssertColor(Green, Texel(texels, y * width + x), $"bottom band {x},{y}");
		}
	}

	[Test]
	public void ShouldMirrorTileSeamlessly([Values(3, 4)] int floatsPerTexel) {
		const int Width = 6;
		const int Height = 4;
		var source = CreateLinear(Width, Height, floatsPerTexel, (x, y) => new(x + 1f, y + 1f, x * y));
		var (width, height, texels) = ConformLinear(source, Width, Height, floatsPerTexel, BackdropAspectRatioCorrection.MirrorTile);
		Assert.AreEqual(8, width);
		Assert.AreEqual(4, height);

		for (var y = 0; y < height; ++y) {
			for (var x = 0; x < width; ++x) AssertColor(Texel(texels, y * width + width - 1 - x), Texel(texels, y * width + x), $"{x},{y}");
		}
	}

	[Test]
	public void ShouldNotShiftContentWhenStretching([Values(3, 4)] int floatsPerTexel) {
		const int Width = 16;
		const int Height = 9;
		var source = CreateLinear(Width, Height, floatsPerTexel, (x, _) => x < Width / 2 ? Red : Blue);
		var (width, height, texels) = ConformLinear(source, Width, Height, floatsPerTexel, BackdropAspectRatioCorrection.Stretch);
		Assert.AreEqual(18, width);
		Assert.AreEqual(9, height);

		for (var y = 0; y < height; ++y) {
			Assert.AreEqual(Red, Texel(texels, y * width + 2), $"row {y}");
			Assert.AreEqual(Blue, Texel(texels, y * width + 15), $"row {y}");
		}
	}

	[Test]
	public void ShouldStretchRgbeAndLinearSourcesIdentically() {
		const int Width = 21;
		const int Height = 9;
		var rgbe = CreateRgbe(Width, Height, GradientTexel);
		var (_, _, fromHdr) = ConformHdr(CreateHdrFile(Width, Height, rgbe, useRle: true), BackdropAspectRatioCorrection.Stretch);
		var (_, _, fromLinear) = ConformLinear(DecodeRgbe(rgbe), Width, Height, 3, BackdropAspectRatioCorrection.Stretch);
		CollectionAssert.AreEqual(fromLinear, fromHdr);
	}
}
