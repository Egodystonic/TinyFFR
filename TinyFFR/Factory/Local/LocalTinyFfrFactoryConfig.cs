// Created on 2024-10-02 by Ben Bowen
// (c) Egodystonic / TinyFFR 2024

using Egodystonic.TinyFFR.Resources.Memory;
using Egodystonic.TinyFFR.Threading;
using Microsoft.Extensions.Logging;

namespace Egodystonic.TinyFFR.Factory.Local;

/// <summary>
/// Enum used for setting a selected <see cref="LocalTinyFfrFactoryConfig.MemoryUsageRubric"/> when constructing a local factory. 
/// </summary>
public enum MemoryUsageRubric {
	/// <summary>
	/// TinyFFR will automatically adjust the memory profile according to the host environment.  
	/// </summary>
	/// <remarks>
	/// Currently, selecting this value means desktop users will get an <see cref="Unrestricted"/> profile while
	/// web/browser users will get the <see cref="UseSignificantlyLessMemory"/> profile.
	/// </remarks>
	Recommended = 0,
	/// <summary>
	/// TinyFFR will reduce its memory footprint at the potential cost of performance.
	/// </summary>
	UseLessMemory = 1,
	/// <summary>
	/// TinyFFR will use as little memory as possible, regardless of the performance cost.
	/// </summary>
	UseSignificantlyLessMemory = 2,
	/// <summary>
	/// TinyFFR is permitted to use as much memory as it deems necessary to provide a high performance threshold.  
	/// </summary>
	Unrestricted = 3
}

static class MemoryUsageRubricExtensions {
	const uint MaxQueuedFrames = 5U;
	const uint StandardDriverHandleArenaSizeMb = 128U;
	const uint ReducedDriverHandleArenaSizeMb = 32U;

	public const long BytesPerMb = 1024L * 1024L;

	public readonly record struct QuantifiedMemoryUsageRubric(
		uint MinCommandBufferSizeMb, uint CommandBufferSizeMb, uint PerRenderPassArenaSizeMb, uint DriverHandleArenaSizeMb, uint PerFrameCommandsSizeMb,
		long MaxRetainedUploadMemoryBytes, long UploadMemoryBufferFlushThresholdBytes, long UploadMemoryBufferStallThresholdBytes, long MaxRetainedLargeBufferBytes
	);

	public static QuantifiedMemoryUsageRubric Quantify(this MemoryUsageRubric @this, bool inBrowserEnvironment) {
		return @this switch {
			MemoryUsageRubric.Unrestricted => new(
				50U, 50U * MaxQueuedFrames, 70U, StandardDriverHandleArenaSizeMb, 35U,
				LocalTinyFfrFactoryConfig.DefaultMaxRetainedUploadMemoryBytes,
				LocalTinyFfrFactoryConfig.DefaultUploadMemoryBufferFlushThresholdBytes,
				LocalTinyFfrFactoryConfig.DefaultUploadMemoryBufferStallThresholdBytes,
				TinyFfrArrayPool.UnlimitedLargeBufferRetention
			),
			MemoryUsageRubric.UseLessMemory => new(
				15U, 15U * MaxQueuedFrames, 70U, inBrowserEnvironment ? ReducedDriverHandleArenaSizeMb : StandardDriverHandleArenaSizeMb, 35U,
				128L * BytesPerMb, 128L * BytesPerMb, 512L * BytesPerMb, 128L * BytesPerMb
			),
			MemoryUsageRubric.UseSignificantlyLessMemory => new(
				2U, 2U * MaxQueuedFrames, 3U, 8U, 2U,
				16L * BytesPerMb, 32L * BytesPerMb, 128L * BytesPerMb, 0L
			),
			_ => inBrowserEnvironment ? MemoryUsageRubric.UseSignificantlyLessMemory.Quantify(inBrowserEnvironment) : MemoryUsageRubric.Unrestricted.Quantify(inBrowserEnvironment),
		};
	}
}

/// <summary>
/// Object used to configure a <see cref="Egodystonic.TinyFFR.Factory.Local.LocalTinyFfrFactory"/>'s general settings.
/// </summary>
public sealed class LocalTinyFfrFactoryConfig {
	readonly long? _maxRetainedUploadMemoryBytes;
	readonly long? _uploadMemoryBufferFlushThresholdBytes;
	readonly long? _uploadMemoryBufferStallThresholdBytes;

	/// <summary>
	/// The default value for <see cref="MaxRetainedUploadMemoryBytes"/>: <c>536,870,912</c> (512 MB).
	/// </summary>
	public const long DefaultMaxRetainedUploadMemoryBytes = 512L * 1024 * 1024;
	/// <summary>
	/// The default value for <see cref="UploadMemoryBufferMaxRetentionTime"/>: 4 seconds.
	/// </summary>
	public static readonly TimeSpan DefaultUploadMemoryBufferMaxRetentionTime = TimeSpan.FromSeconds(4d);
	/// <summary>
	/// The default value for <see cref="UploadMemoryBufferFlushThresholdBytes"/>: <c>268,435,456</c> (256 MB).
	/// </summary>
	public const long DefaultUploadMemoryBufferFlushThresholdBytes = 256L * 1024 * 1024;
	/// <summary>
	/// The default value for <see cref="UploadMemoryBufferStallThresholdBytes"/>: <c>1,073,741,824</c> (1 GB).
	/// </summary>
	public const long DefaultUploadMemoryBufferStallThresholdBytes = 1024L * 1024 * 1024;
	/// <summary>
	/// The default value for <see cref="MemoryUsageRubric"/>: <c>Standard</c>.
	/// </summary>
	public static readonly MemoryUsageRubric DefaultMemoryUsageRubric = MemoryUsageRubric.Recommended;
	/// <summary>
	/// The default value for <see cref="EnhanceSecurity"/>: <c>false</c>.
	/// </summary>
	public const bool DefaultEnhanceSecurity = false;
	/// <summary>
	/// The default value for <see cref="HeadlessMode"/>: <c>false</c>.
	/// </summary>
	public const bool DefaultHeadlessMode = false;
	public static readonly bool DefaultBrowserMode = OperatingSystem.IsBrowser();

	/// <summary>
	/// The maximum amount of memory, in bytes, that TinyFFR keeps for reuse after data (e.g. a mesh, a texture, or a frame being read back)
	/// has finished being uploaded to the GPU. Lower values use less RAM, but values that are too low can slow down large uploads that repeat
	/// every frame (e.g. reading back every frame at 4K). Defaults to <see cref="DefaultMaxRetainedUploadMemoryBytes"/>.
	/// </summary>
	/// <remarks>
	/// Memory used by uploads that are still in progress is not limited by this value; it is normally released by the next rendered frame
	/// (see <see cref="UploadMemoryBufferFlushThresholdBytes"/> and <see cref="UploadMemoryBufferStallThresholdBytes"/> for how it is limited).
	/// Memory kept for reuse is returned once it has gone unused for <see cref="UploadMemoryBufferMaxRetentionTime"/>, or immediately when
	/// <see cref="Egodystonic.TinyFFR.Resources.IResourceAllocator.TrimPooledMemory"/> is invoked. Set to <c>0</c> to never keep memory for reuse.
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">Thrown if negative.</exception>
	public long MaxRetainedUploadMemoryBytes {
		get => _maxRetainedUploadMemoryBytes ?? QuantifiedMemoryUsage.MaxRetainedUploadMemoryBytes;
		init {
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_maxRetainedUploadMemoryBytes = value;
		}
	}

	/// <summary>
	/// How long memory kept for reuse after uploading data to the GPU (see <see cref="MaxRetainedUploadMemoryBytes"/>) may go unused
	/// before it is released. Defaults to <see cref="DefaultUploadMemoryBufferMaxRetentionTime"/>.
	/// </summary>
	/// <remarks>
	/// Unused memory is checked for and released whenever new uploads happen. If your application stops uploading data entirely, memory that
	/// was being kept for reuse stays allocated until <see cref="Egodystonic.TinyFFR.Resources.IResourceAllocator.TrimPooledMemory"/> is invoked
	/// or the factory is disposed.
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">Thrown if negative.</exception>
	public TimeSpan UploadMemoryBufferMaxRetentionTime {
		get;
		init {
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
			field = value;
		}
	} = DefaultUploadMemoryBufferMaxRetentionTime;

	/// <summary>
	/// Once this many bytes of data are waiting to be uploaded to the GPU, TinyFFR asks the GPU driver to start processing them rather than
	/// waiting for the next rendered frame. Defaults to <see cref="DefaultUploadMemoryBufferFlushThresholdBytes"/>.
	/// </summary>
	/// <remarks>
	/// This is normally only reached when loading a large amount of data without rendering any frames in between.
	/// Must not be greater than <see cref="UploadMemoryBufferStallThresholdBytes"/> (checked when the factory is created).
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">Thrown if not positive.</exception>
	public long UploadMemoryBufferFlushThresholdBytes {
		get => _uploadMemoryBufferFlushThresholdBytes ?? Int64.Min(QuantifiedMemoryUsage.UploadMemoryBufferFlushThresholdBytes, _uploadMemoryBufferStallThresholdBytes ?? Int64.MaxValue);
		init {
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			_uploadMemoryBufferFlushThresholdBytes = value;
		}
	}

	/// <summary>
	/// Once this many bytes of data are waiting to be uploaded to the GPU, TinyFFR waits for the GPU to catch up before continuing, which
	/// bounds how much memory pending uploads can use. Defaults to <see cref="DefaultUploadMemoryBufferStallThresholdBytes"/>.
	/// </summary>
	/// <remarks>
	/// This is normally only reached when loading a large amount of data without rendering any frames in between.
	/// Must not be less than <see cref="UploadMemoryBufferFlushThresholdBytes"/> (checked when the factory is created).
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">Thrown if not positive.</exception>
	public long UploadMemoryBufferStallThresholdBytes {
		get => _uploadMemoryBufferStallThresholdBytes ?? Int64.Max(QuantifiedMemoryUsage.UploadMemoryBufferStallThresholdBytes, _uploadMemoryBufferFlushThresholdBytes ?? 0L);
		init {
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			_uploadMemoryBufferStallThresholdBytes = value;
		}
	}

	/// <summary>
	/// Setting this property allows you to moderate how much RAM TinyFFR uses (at the cost of its performance ceiling).
	/// Defaults to <see cref="DefaultMemoryUsageRubric"/>.
	/// </summary>
	public MemoryUsageRubric MemoryUsageRubric {
		get;
		init {
			if (!Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(value), value, null);
			field = value;
		}
	} = DefaultMemoryUsageRubric;
	
	/// <summary>
	/// If true, under certain conditions where TinyFFR encounters an error (usually when loading asset data) that may
	/// leave memory in an uncertain condition, rather than attempt to recover (which may, in crafted scenarios, leak memory/data),
	/// it instead opts to <see cref="System.Environment.FailFast(string)">fail fast</see>.
	/// Defaults to <see cref="DefaultEnhanceSecurity"/>.
	/// </summary>
	public bool EnhanceSecurity { get; init; } = DefaultEnhanceSecurity;
	
	/// <summary>
	/// The threading config.
	/// </summary>
	public ThreadingConfig ThreadingConfig { get; init; } = new();

	/// <summary>
	/// If <c>true</c>, TinyFFR will not interact with the local system's rendering, windowing, and input subsystems.
	/// Defaults to <c>false</c>. 
	/// </summary>
	/// <remarks>
	/// <para>
	/// There are generally two cases where you'd set this to <c>true</c>:
	/// <ul>
	/// <li>
	/// When integrating TinyFFR with a UI framework (e.g. Avalonia, WPF, or Windows Forms) you generally want the host application framework
	/// to control the rendering, display driving, and input. In fact, having TinyFFR attempt to <i>simultaneously</i> control those subsystems
	/// of the host machine will more-often-than-not cause conflicts; and therefore it's often better to run TinyFFR in headless mode in these cases.
	/// </li>
	/// <li>
	/// If you're attempting to run TinyFFR in a server environment or on a specialized operating system with a bespoke or non-existent shell it may
	/// crash when attempting to request OS services/APIs that are not present. Running TinyFFR in headless mode avoids attempting to instrument these
	/// APIs entirely, therefore avoiding this issue.
	/// </li>
	/// </ul>
	/// </para>
	/// <para>
	/// In headless mode, you can still render to <see cref="Rendering.RenderOutputBuffer">output buffers</see> and UI framework control panels. However
	/// you will not be able to create windows, discover displays, or access input data when looping frames.
	/// </para>
	/// <para>
	/// This means the <see cref="Egodystonic.TinyFFR.Environment.Local.IWindowBuilder">window builder</see>,
	/// <see cref="Egodystonic.TinyFFR.Environment.Local.IDisplayDiscoverer">display discoverer</see>, and
	/// built-in <see cref="Egodystonic.TinyFFR.Environment.Input.ILatestInputRetriever">input retriever</see> will be inoperable
	/// (though the one provided via UI framework loop will still work as that gathers its data from the framework itself).
	/// </para>
	/// </remarks>
	public bool HeadlessMode { get; init; } = DefaultHeadlessMode;

	public bool BrowserMode { get; init; } = DefaultBrowserMode;

	internal MemoryUsageRubricExtensions.QuantifiedMemoryUsageRubric QuantifiedMemoryUsage => MemoryUsageRubric.Quantify(BrowserMode);

	/// <summary>
	/// The <see cref="ILogger"/> that TinyFFR will send its log output to while the factory is live.
	/// Defaults to <see langword="null"/>, meaning TinyFFR will write log output to the console.
	/// </summary>
	/// <remarks>
	/// <para>
	/// When this property is <see langword="null"/>, warnings and errors are written to the standard error stream and all other messages are written to
	/// the standard output stream. <see cref="LogLevel.Trace"/> messages are omitted.
	/// </para>
	/// <para>
	/// The logger may be invoked from any thread, including TinyFFR's worker threads and the rendering engine's internal threads, so it must be thread-safe.
	/// It should also not throw exceptions.
	/// <see cref="ILogger.IsEnabled"/> is checked before each message is sent, so filtering out levels you are not interested in avoids the cost of
	/// passing those messages to the logger.
	/// </para>
	/// <para>
	/// The logger is only used while the factory that was created with this config is live. Once that factory is disposed, TinyFFR reverts to
	/// writing log output to the console.
	/// </para>
	/// </remarks>
	public ILogger? Logger { get; init; }
}