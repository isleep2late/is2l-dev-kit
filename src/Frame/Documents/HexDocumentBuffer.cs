using Isleep2late.Files.Services.HexTool;
using Isleep2late.Plugins;

namespace Isleep2late.Files.Services.Documents;

public sealed class HexDocumentBuffer(HexDocument hex) : IByteBuffer
{
	public HexDocument Hex { get; } = hex;

	public long Length => Hex.Length;

	public bool FixedSize => false;

	public int Read(long offset, Span<byte> destination) => Hex.Read(offset, destination);

	public void Write(long offset, ReadOnlySpan<byte> data) => Hex.Overwrite(offset, data);

	public void Insert(long offset, ReadOnlySpan<byte> data) => Hex.Insert(offset, data);

	public void Delete(long offset, long length) => Hex.Delete(offset, length);

	public static Document Wrap(HexDocument hex, DocumentService service, string formatId = BuiltInFormats.Raw)
	{
		var path = hex.SourcePath ?? hex.DisplayName;
		var source = new HexByteSource(hex, new VirtualPath(path, []));
		return new Document(source, formatId, new HexDocumentBuffer(hex), service.Annotations, DocumentOpenPolicy.Gate(formatId, hex.Length, true));
	}

	private sealed class HexByteSource(HexDocument hex, VirtualPath path) : IByteSource
	{
		public string Name => hex.DisplayName;

		public VirtualPath Path => path;

		public long Length => hex.Length;

		public Stream OpenRead()
		{
			var ms = new MemoryStream();
			hex.WriteTo(ms);
			ms.Position = 0;
			return ms;
		}

		public ValueTask<int> ReadAtAsync(long offset, Memory<byte> buffer, CancellationToken cancellationToken) => ValueTask.FromResult(hex.Read(offset, buffer.Span));
	}
}
