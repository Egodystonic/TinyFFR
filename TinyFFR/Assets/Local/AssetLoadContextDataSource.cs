// Created on 2026-11-25 by Ben Bowen
// (c) Egodystonic / TinyFFR 2026

using System.IO;
using Egodystonic.TinyFFR.Factory.Local;
using Egodystonic.TinyFFR.Resources.Memory;

namespace Egodystonic.TinyFFR.Assets.Local;

enum AssetLoadContextDataSourceType {
	Unset,
	FilePath,
	OwnedBinarySpan,
	BorrowedReference
}

sealed unsafe class AssetLoadContextDataSource {
	public readonly struct BorrowedReferenceData {
		public byte* Pointer { get; }
		public int LengthBytes { get; }
		public ReadOnlySpan<byte> AsSpan => new(Pointer, LengthBytes);

		public BorrowedReferenceData(byte* pointer, int lengthBytes) {
			Pointer = pointer;
			LengthBytes = lengthBytes;
		}
	}

	PooledHeapMemory<char>? _filePath;
	PooledHeapMemory<byte>? _ownedData;
	byte* _borrowedDataPtr;
	int _borrowedDataLength;
	PooledHeapMemory<byte>? _fileTypeHint;

	public AssetLoadContextDataSourceType Type {
		get {
			if (_filePath != null) return AssetLoadContextDataSourceType.FilePath;
			if (_ownedData != null) return AssetLoadContextDataSourceType.OwnedBinarySpan;
			if (_borrowedDataPtr != null) return AssetLoadContextDataSourceType.BorrowedReference;
			return AssetLoadContextDataSourceType.Unset;
		}
	}

	public ReadOnlySpan<char> AsFilePath => _filePath is { } filePath ? filePath.Span : throw new InvalidOperationException("Asset source is not a file path (this is a bug in TinyFFR).");
	public ReadOnlySpan<byte> AsOwnedBinarySpan => _ownedData is { } ownedData ? ownedData.Span : throw new InvalidOperationException("Asset source is not owned binary span (this is a bug in TinyFFR).");
	public BorrowedReferenceData AsBorrowedReference => _borrowedDataPtr != null ? new BorrowedReferenceData(_borrowedDataPtr, _borrowedDataLength) : throw new InvalidOperationException("Asset source is not a borrowed ref (this is a bug in TinyFFR).");
	public ReadOnlySpan<byte> FileTypeHint => _fileTypeHint is { } hint ? hint.Span : ReadOnlySpan<byte>.Empty;
	
	public bool HasInMemoryData => _ownedData != null || _borrowedDataPtr != null;
	public ReadOnlySpan<byte> InMemoryData {
		get {
			if (_ownedData is { } ownedData) return ownedData.Span;
			if (_borrowedDataPtr != null) return new ReadOnlySpan<byte>(_borrowedDataPtr, _borrowedDataLength);
			throw new InvalidOperationException($"Asset source {this} does not hold in-memory data (this is a bug in TinyFFR).");
		}
	}
	
	public void SetAsFilePath(ReadOnlySpan<char> filePath, IHeapPool heapPool) {
		Reset();
		_filePath = heapPool.BorrowAndCopy(filePath);
	}

	public void SetAsBorrowedReference(byte* dataPtr, int dataLength, ReadOnlySpan<byte> normalizedFileTypeHint, IHeapPool heapPool) {
		Reset();
		_borrowedDataPtr = dataPtr;
		_borrowedDataLength = dataLength;
		if (!normalizedFileTypeHint.IsEmpty) _fileTypeHint = heapPool.BorrowAndCopy(normalizedFileTypeHint);
	}

	public void SetAsOwnedBinarySpan(ReadOnlySpan<byte> data, ReadOnlySpan<byte> normalizedFileTypeHint, IHeapPool heapPool) {
		Reset();
		_ownedData = heapPool.BorrowAndCopy(data);
		if (!normalizedFileTypeHint.IsEmpty) _fileTypeHint = heapPool.BorrowAndCopy(normalizedFileTypeHint);
	}

	public PooledHeapMemory<byte> TakeOrExtractToHeapPoolBuffer(IHeapPool heapPool, string assetKindDescription) {
		if (_ownedData is { } ownedData) {
			_ownedData = null;
			return ownedData;
		}
		if (_borrowedDataPtr != null) return heapPool.BorrowAndCopy(new ReadOnlySpan<byte>(_borrowedDataPtr, _borrowedDataLength));
		if (_filePath is { } filePath) return LocalFileSystemUtils.ReadFileIntoPooledMemory(heapPool, filePath.Span, assetKindDescription);
		throw new InvalidOperationException("No file path or data set in asset source (this is a bug in TinyFFR).");
	}

	public void RethrowWrappedExceptionIfSetAsMissingFilePath(Exception innerException) {
		if (_filePath is not { } filePath) return;
		var filePathString = new String(filePath.Span);
		if (!File.Exists(filePathString)) throw new InvalidOperationException($"File '{filePathString}' does not exist.", innerException);
	}

	public void Reset() {
		_filePath?.Dispose();
		_filePath = null;
		_ownedData?.Dispose();
		_ownedData = null;
		_borrowedDataPtr = null;
		_borrowedDataLength = 0;
		_fileTypeHint?.Dispose();
		_fileTypeHint = null;
	}

	public override string ToString() => Type switch {
		AssetLoadContextDataSourceType.Unset => "<none>",
		AssetLoadContextDataSourceType.FilePath => $"'{AsFilePath}'",
		AssetLoadContextDataSourceType.OwnedBinarySpan => $"<binary stream of {AsOwnedBinarySpan.Length} bytes>",
		AssetLoadContextDataSourceType.BorrowedReference => $"<borrowed binary stream of {AsBorrowedReference.LengthBytes} bytes>",
		_ => "<unknown>"
	};
}
