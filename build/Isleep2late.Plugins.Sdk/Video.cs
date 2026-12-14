using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Isleep2late.Plugins;

public enum PixelFormat { Rgba8888, Bgra8888, Rgb565 }

public enum DepthFormat { None, Float32, Unorm24, Unorm16 }

public sealed record VideoScreen(int Index, string Name, int Width, int Height, PixelFormat Format, bool HasDepth, bool HasSecondEye);

public sealed record VideoLayout(IReadOnlyList<VideoScreen> Screens, string Hint);

public sealed record VideoFrame(int Screen, int Width, int Height, int Stride, PixelFormat Format, ReadOnlyMemory<byte> Pixels, long FrameNumber, int Eye);

public sealed record DepthFrame(int Screen, int Width, int Height, DepthFormat Format, ReadOnlyMemory<byte> Depth, long FrameNumber);

public sealed record VideoCaps(int Version, bool Mono, bool Stereo, bool Depth, bool Composite);

public interface IVideoTap
{
	VideoCaps Caps { get; }

	VideoLayout Layout { get; }

	Task<VideoFrame?> ReadAsync(int screen, int eye, CancellationToken cancellationToken);

	Task<DepthFrame?> ReadDepthAsync(int screen, CancellationToken cancellationToken);

	Task<VerbReply> SubmitOverlayAsync(int screen, VideoFrame overlay, CancellationToken cancellationToken);

	Task<VerbReply> SubmitCompositeAsync(VideoFrame left, VideoFrame? right, CancellationToken cancellationToken);

	event EventHandler<long>? FrameReady;
}
