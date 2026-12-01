// Created on 2026-10-13 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.IO;
using Egodystonic.TinyFFR.Assets.Materials;
using Egodystonic.TinyFFR.Resources.Memory;

namespace Egodystonic.TinyFFR.Assets.Local;

static class BackdropAspectRatioConformer {
	public interface IRowSource {
		int Width { get; }
		int Height { get; }
		void ReadRow(int y, Span<float> destRgb);
	}

	public readonly ref struct RgbeRowSource : IRowSource {
		readonly ReadOnlySpan<byte> _rgbe;
		public int Width { get; }
		public int Height { get; }

		public RgbeRowSource(ReadOnlySpan<byte> rgbe, int width, int height) {
			if (rgbe.Length < (long) width * height * BytesPerRgbeTexel) throw new ArgumentException("RGBE buffer is too small.", nameof(rgbe));
			_rgbe = rgbe;
			Width = width;
			Height = height;
		}

		public void ReadRow(int y, Span<float> destRgb) {
			var rowLengthBytes = Width * BytesPerRgbeTexel;
			DecodeRow(_rgbe.Slice(y * rowLengthBytes, rowLengthBytes), destRgb);
		}
	}

	public readonly ref struct LinearRowSource : IRowSource {
		readonly ReadOnlySpan<float> _texels;
		readonly int _floatsPerTexel;
		public int Width { get; }
		public int Height { get; }

		public LinearRowSource(ReadOnlySpan<float> texels, int width, int height, int floatsPerTexel) {
			ArgumentOutOfRangeException.ThrowIfLessThan(floatsPerTexel, FloatsPerLinearTexel);
			if (texels.Length < (long) width * height * floatsPerTexel) throw new ArgumentException("Texel buffer is too small.", nameof(texels));
			_texels = texels;
			_floatsPerTexel = floatsPerTexel;
			Width = width;
			Height = height;
		}

		public void ReadRow(int y, Span<float> destRgb) {
			var row = _texels.Slice(y * Width * _floatsPerTexel, Width * _floatsPerTexel);
			if (_floatsPerTexel == FloatsPerLinearTexel) {
				row.CopyTo(destRgb);
				return;
			}
			for (var x = 0; x < Width; ++x) {
				row.Slice(x * _floatsPerTexel, FloatsPerLinearTexel).CopyTo(destRgb.Slice(x * FloatsPerLinearTexel, FloatsPerLinearTexel));
			}
		}
	}

	struct ColorAccumulator {
		double _r;
		double _g;
		double _b;
		long _count;

		public void Add(ReadOnlySpan<float> texels) {
			for (var i = 0; i < texels.Length; i += FloatsPerLinearTexel) {
				_r += texels[i];
				_g += texels[i + 1];
				_b += texels[i + 2];
			}
			_count += texels.Length / FloatsPerLinearTexel;
		}

		public readonly Vector3 Mean => _count == 0L ? Vector3.Zero : new((float) (_r / _count), (float) (_g / _count), (float) (_b / _count));
	}

	public const int FloatsPerLinearTexel = 3;
	public const int MaxHeaderSizeBytes = 8192;
	public const int MaxOutputWidth = 32768;
	const int RleMinWidth = 8;
	const int RleMaxWidth = 32767;
	const int BytesPerRgbeTexel = 4;

	public static bool IsSupportedBackdropShape(int width, int height) {
		return width == height * 2L
			|| (BitOperations.IsPow2(width) && width * 3L == height * 4L)
			|| (BitOperations.IsPow2(height) && height * 3L == width * 4L);
	}

	public static void GetConformedDimensions(int width, int height, BackdropAspectRatioCorrection correction, out int outputWidth, out int outputHeight) {
		if (correction is not (BackdropAspectRatioCorrection.Stretch or BackdropAspectRatioCorrection.MirrorTile) && !IsPad(correction)) {
			throw new ArgumentOutOfRangeException(nameof(correction), correction, null);
		}
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

		var conformedHeight = Math.Max(height, (width + 1L) / 2L);

		if (conformedHeight * 2L > MaxOutputWidth) {
			if (IsPad(correction)) {
				throw new InvalidOperationException($"Can not pad a {width}x{height} image to a 2:1 aspect ratio as the result would exceed the maximum width of {MaxOutputWidth} texels.");
			}
			conformedHeight = MaxOutputWidth / 2;
		}

		outputHeight = (int) conformedHeight;
		outputWidth = outputHeight * 2;
	}

	public static NativeHeapMemory<float> Conform<TSource>(IHeapPool heapPool, TSource source, BackdropAspectRatioCorrection correction, out int outputWidth, out int outputHeight) where TSource : IRowSource, allows ref struct {
		var width = source.Width;
		var height = source.Height;
		GetConformedDimensions(width, height, correction, out outputWidth, out outputHeight);
		var result = AllocateLinearTexels(outputWidth, outputHeight);
		try {
			if (IsPad(correction)) WritePadded(heapPool, source, correction, outputWidth, outputHeight, result.Span);
			else WriteResampled(heapPool, source, correction == BackdropAspectRatioCorrection.MirrorTile, outputWidth, outputHeight, result.Span);
			return result;
		}
		catch {
			result.Dispose();
			throw;
		}
	}

	static bool IsPad(BackdropAspectRatioCorrection correction) => correction is BackdropAspectRatioCorrection.PadWithAverageColor or BackdropAspectRatioCorrection.PadWithEdgeColor;

	static void WritePadded<TSource>(IHeapPool heapPool, TSource source, BackdropAspectRatioCorrection correction, int outputWidth, int outputHeight, Span<float> dest) where TSource : IRowSource, allows ref struct {
		var width = source.Width;
		var height = source.Height;
		var outputRowLength = outputWidth * FloatsPerLinearTexel;

		using var rowScratch = heapPool.Borrow<float>(width * FloatsPerLinearTexel);
		ComputePadFill(source, correction, rowScratch.Span, out var leftEdge, out var rightEdge, out var topEdge, out var bottomEdge);

		var bandLength = outputWidth - width;
		using var sideBandMemory = heapPool.Borrow<float>(Math.Max(1, bandLength) * FloatsPerLinearTexel);
		var sideBand = sideBandMemory.Span[..(bandLength * FloatsPerLinearTexel)];
		for (var d = 0; d < bandLength; ++d) {
			var color = Vector3.Lerp(rightEdge, leftEdge, (d + 0.5f) / bandLength);
			WriteTexel(sideBand, d, color);
		}

		var imageStart = (outputWidth - width) / 2;
		var rightBandStart = imageStart + width;
		var rightBandLength = (outputWidth - rightBandStart) * FloatsPerLinearTexel;
		var rowOffset = (outputHeight - height) / 2;
		for (var y = 0; y < outputHeight; ++y) {
			var destRow = dest.Slice(y * outputRowLength, outputRowLength);
			var sourceRow = y - rowOffset;
			if (sourceRow < 0 || sourceRow >= height) {
				FillWithColor(destRow, sourceRow < 0 ? topEdge : bottomEdge);
				continue;
			}
			sideBand[..rightBandLength].CopyTo(destRow[(rightBandStart * FloatsPerLinearTexel)..]);
			sideBand[rightBandLength..].CopyTo(destRow);
			source.ReadRow(sourceRow, destRow.Slice(imageStart * FloatsPerLinearTexel, width * FloatsPerLinearTexel));
		}
	}

	static void ComputePadFill<TSource>(TSource source, BackdropAspectRatioCorrection correction, Span<float> rowScratch, out Vector3 leftEdge, out Vector3 rightEdge, out Vector3 topEdge, out Vector3 bottomEdge) where TSource : IRowSource, allows ref struct {
		var width = source.Width;
		var height = source.Height;
		var row = rowScratch[..(width * FloatsPerLinearTexel)];
		var stripColumns = Math.Max(1, width / 100);
		var stripRows = Math.Max(1, height / 100);
		var stripLength = stripColumns * FloatsPerLinearTexel;

		var whole = new ColorAccumulator();
		var left = new ColorAccumulator();
		var right = new ColorAccumulator();
		var top = new ColorAccumulator();
		var bottom = new ColorAccumulator();
		for (var y = 0; y < height; ++y) {
			source.ReadRow(y, row);
			if (correction == BackdropAspectRatioCorrection.PadWithAverageColor) {
				whole.Add(row);
				continue;
			}
			left.Add(row[..stripLength]);
			right.Add(row[^stripLength..]);
			if (y < stripRows) top.Add(row);
			if (y >= height - stripRows) bottom.Add(row);
		}

		if (correction == BackdropAspectRatioCorrection.PadWithAverageColor) {
			leftEdge = rightEdge = topEdge = bottomEdge = whole.Mean;
			return;
		}
		leftEdge = left.Mean;
		rightEdge = right.Mean;
		topEdge = top.Mean;
		bottomEdge = bottom.Mean;
	}

	static void WriteResampled<TSource>(IHeapPool heapPool, TSource source, bool isMirrored, int outputWidth, int outputHeight, Span<float> dest) where TSource : IRowSource, allows ref struct {
		var width = source.Width;
		var height = source.Height;
		var virtualWidth = isMirrored ? width * 2 : width;
		var rowLength = width * FloatsPerLinearTexel;
		var outputRowLength = outputWidth * FloatsPerLinearTexel;

		using var rowScratch = heapPool.Borrow<float>(rowLength * 2);
		var topRow = rowScratch.Span[..rowLength];
		var bottomRow = rowScratch.Span.Slice(rowLength, rowLength);
		var loadedTopRowIndex = -1;
		var loadedBottomRowIndex = -1;

		for (var y = 0; y < outputHeight; ++y) {
			var sourceY = (y + 0.5d) * height / outputHeight - 0.5d;
			var sourceYFloor = Math.Floor(sourceY);
			var yFraction = (float) (sourceY - sourceYFloor);
			var topRowIndex = Math.Clamp((int) sourceYFloor, 0, height - 1);
			var bottomRowIndex = Math.Clamp((int) sourceYFloor + 1, 0, height - 1);

			if (topRowIndex != loadedTopRowIndex) {
				if (topRowIndex == loadedBottomRowIndex) bottomRow.CopyTo(topRow);
				else source.ReadRow(topRowIndex, topRow);
				loadedTopRowIndex = topRowIndex;
			}
			if (bottomRowIndex != loadedBottomRowIndex) {
				if (bottomRowIndex == loadedTopRowIndex) topRow.CopyTo(bottomRow);
				else source.ReadRow(bottomRowIndex, bottomRow);
				loadedBottomRowIndex = bottomRowIndex;
			}

			var destRow = dest.Slice(y * outputRowLength, outputRowLength);
			for (var x = 0; x < outputWidth; ++x) {
				var sourceX = (x + 0.5d) * virtualWidth / outputWidth - 0.5d;
				var sourceXFloor = Math.Floor(sourceX);
				var xFraction = (float) (sourceX - sourceXFloor);
				var leftColumn = MapColumn((int) sourceXFloor, width, virtualWidth, isMirrored) * FloatsPerLinearTexel;
				var rightColumn = MapColumn((int) sourceXFloor + 1, width, virtualWidth, isMirrored) * FloatsPerLinearTexel;

				for (var channel = 0; channel < FloatsPerLinearTexel; ++channel) {
					destRow[x * FloatsPerLinearTexel + channel] = Bilerp(
						topRow[leftColumn + channel], topRow[rightColumn + channel],
						bottomRow[leftColumn + channel], bottomRow[rightColumn + channel],
						xFraction, yFraction
					);
				}
			}
		}
	}

	static void WriteTexel(Span<float> dest, int texelIndex, Vector3 color) {
		var texel = dest.Slice(texelIndex * FloatsPerLinearTexel, FloatsPerLinearTexel);
		texel[0] = color.X;
		texel[1] = color.Y;
		texel[2] = color.Z;
	}

	static void FillWithColor(Span<float> dest, Vector3 color) {
		var texelCount = dest.Length / FloatsPerLinearTexel;
		for (var i = 0; i < texelCount; ++i) WriteTexel(dest, i, color);
	}

	static int MapColumn(int virtualColumn, int sourceWidth, int virtualWidth, bool isMirrored) {
		virtualColumn %= virtualWidth;
		if (virtualColumn < 0) virtualColumn += virtualWidth;
		return isMirrored && virtualColumn >= sourceWidth ? virtualWidth - 1 - virtualColumn : virtualColumn;
	}

	static float Bilerp(float topLeft, float topRight, float bottomLeft, float bottomRight, float xFraction, float yFraction) {
		var top = topLeft + (topRight - topLeft) * xFraction;
		var bottom = bottomLeft + (bottomRight - bottomLeft) * xFraction;
		return top + (bottom - top) * yFraction;
	}

	public static NativeHeapMemory<float> ReadAllRows<TSource>(TSource source) where TSource : IRowSource, allows ref struct {
		var result = AllocateLinearTexels(source.Width, source.Height);
		var rowLength = source.Width * FloatsPerLinearTexel;
		for (var y = 0; y < source.Height; ++y) source.ReadRow(y, result.Span.Slice(y * rowLength, rowLength));
		return result;
	}

	public static NativeHeapMemory<float> AllocateLinearTexels(int width, int height) {
		var numElements = (long) width * height * FloatsPerLinearTexel;
		if (numElements > Int32.MaxValue) throw new InvalidOperationException($"Image of {width}x{height} texels is too large to decode.");
		return NativeHeapMemory<float>.Allocate((int) numElements);
	}

	#region Radiance HDR
	public static bool TryReadHeader(ReadOnlySpan<byte> file, out int width, out int height, out int dataOffset, out bool isStandardOrientation) {
		width = 0;
		height = 0;
		dataOffset = 0;
		isStandardOrientation = false;

		var lineStart = 0;
		while (lineStart < file.Length) {
			var lineLength = file[lineStart..].IndexOf((byte) '\n');
			if (lineLength < 0) return false;
			var line = file.Slice(lineStart, lineLength).TrimEnd((byte) '\r').TrimEnd((byte) ' ');
			lineStart += lineLength + 1;

			if (!TryParseResolutionLine(line, out var firstSign, out var firstAxis, out var firstValue, out var secondSign, out var secondAxis, out var secondValue)) continue;
			if (firstAxis == secondAxis) return false;

			if (firstAxis == (byte) 'Y') {
				height = firstValue;
				width = secondValue;
			}
			else {
				width = firstValue;
				height = secondValue;
			}
			dataOffset = lineStart;
			isStandardOrientation = firstAxis == (byte) 'Y' && firstSign == (byte) '-' && secondSign == (byte) '+';
			return true;
		}

		return false;
	}

	static bool TryParseResolutionLine(ReadOnlySpan<byte> line, out byte firstSign, out byte firstAxis, out int firstValue, out byte secondSign, out byte secondAxis, out int secondValue) {
		secondSign = 0;
		secondAxis = 0;
		secondValue = 0;
		var index = 0;
		if (!TryParseAxis(line, ref index, out firstSign, out firstAxis, out firstValue)) return false;
		if (index >= line.Length || line[index] != (byte) ' ') return false;
		++index;
		return TryParseAxis(line, ref index, out secondSign, out secondAxis, out secondValue) && index == line.Length;
	}

	static bool TryParseAxis(ReadOnlySpan<byte> line, ref int index, out byte sign, out byte axis, out int value) {
		sign = 0;
		axis = 0;
		value = 0;
		if (index + 3 > line.Length) return false;
		sign = line[index];
		axis = line[index + 1];
		if (sign is not ((byte) '+' or (byte) '-') || axis is not ((byte) 'X' or (byte) 'Y') || line[index + 2] != (byte) ' ') return false;
		index += 3;

		var digitsStart = index;
		while (index < line.Length && line[index] is >= (byte) '0' and <= (byte) '9') {
			if (value > (Int32.MaxValue - 9) / 10) return false;
			value = value * 10 + (line[index] - (byte) '0');
			++index;
		}
		return index > digitsStart && value > 0;
	}

	public static PooledHeapMemory<byte> DecodeRgbe(IHeapPool heapPool, ReadOnlySpan<byte> file, out int width, out int height) {
		if (!TryReadHeader(file, out width, out height, out var dataOffset, out _)) {
			throw new InvalidDataException("Could not find the resolution line in the HDR file header.");
		}
		var numBytes = (long) width * height * BytesPerRgbeTexel;
		if (numBytes > Int32.MaxValue) throw new InvalidOperationException($"HDR image of {width}x{height} texels is too large to decode.");
		var result = heapPool.Borrow((int) numBytes);
		try {
			DecodeScanlines(file[dataOffset..], width, height, result.Span);
			return result;
		}
		catch {
			result.Dispose();
			throw;
		}
	}

	public static void DecodeScanlines(ReadOnlySpan<byte> data, int width, int height, Span<byte> destRgbe) {
		var rowLengthBytes = width * BytesPerRgbeTexel;
		if (destRgbe.Length < (long) rowLengthBytes * height) throw new ArgumentException("Destination buffer is too small.", nameof(destRgbe));

		var src = 0;
		for (var y = 0; y < height; ++y) {
			var row = destRgbe.Slice(y * rowLengthBytes, rowLengthBytes);
			if (width is >= RleMinWidth and <= RleMaxWidth && src + 4 <= data.Length && data[src] == 0x02 && data[src + 1] == 0x02 && (data[src + 2] & 0x80) == 0) {
				var encodedWidth = (data[src + 2] << 8) | data[src + 3];
				if (encodedWidth != width) throw new InvalidDataException($"HDR scanline {y} declares a width of {encodedWidth} but the image is {width} texels wide.");
				src += 4;

				for (var channel = 0; channel < BytesPerRgbeTexel; ++channel) {
					var x = 0;
					while (x < width) {
						int count = ReadByte(data, ref src);
						if (count > 128) {
							count -= 128;
							if (count > width - x) throw new InvalidDataException($"HDR scanline {y} run overflows the scanline.");
							var value = ReadByte(data, ref src);
							for (var i = 0; i < count; ++i) row[(x++) * BytesPerRgbeTexel + channel] = value;
						}
						else {
							if (count == 0 || count > width - x) throw new InvalidDataException($"HDR scanline {y} literal overflows the scanline.");
							if (src + count > data.Length) throw new InvalidDataException("Unexpected end of HDR pixel data.");
							for (var i = 0; i < count; ++i) row[(x++) * BytesPerRgbeTexel + channel] = data[src++];
						}
					}
				}
			}
			else {
				if (src + rowLengthBytes > data.Length) throw new InvalidDataException("Unexpected end of HDR pixel data.");
				data.Slice(src, rowLengthBytes).CopyTo(row);
				src += rowLengthBytes;
			}
		}
	}

	static byte ReadByte(ReadOnlySpan<byte> data, ref int src) {
		if (src >= data.Length) throw new InvalidDataException("Unexpected end of HDR pixel data.");
		return data[src++];
	}

	public static void DecodeRow(ReadOnlySpan<byte> rgbe, Span<float> dest) {
		var texelCount = rgbe.Length / BytesPerRgbeTexel;
		for (var i = 0; i < texelCount; ++i) {
			var texel = rgbe.Slice(i * BytesPerRgbeTexel, BytesPerRgbeTexel);
			var decoded = dest.Slice(i * FloatsPerLinearTexel, FloatsPerLinearTexel);
			if (texel[3] == 0) {
				decoded.Clear();
				continue;
			}
			var scale = MathF.ScaleB(1f, texel[3] - 136);
			decoded[0] = (texel[0] + 0.5f) * scale;
			decoded[1] = (texel[1] + 0.5f) * scale;
			decoded[2] = (texel[2] + 0.5f) * scale;
		}
	}
	#endregion
}
