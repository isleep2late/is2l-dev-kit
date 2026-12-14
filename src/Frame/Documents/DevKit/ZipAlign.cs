using System.Buffers.Binary;
using System.Text;

namespace Isleep2late.Files.Services.Documents.DevKit;

public static class ZipAlign
{
	public const string SignHint = "Repacked APKs lose their signature. Sign with your own key: apksigner sign --ks my.keystore app-aligned.apk (zipalign runs first; is2l bundles no keys). An app signed with another key cannot update the installed one; uninstall it first. IPAs need codesign with your own certificate and provisioning profile.";

	public static byte[] Align(byte[] zip, int alignment = 4, int soAlignment = 16384)
	{
		var eocd = -1;
		for (var i = zip.Length - 22; i >= Math.Max(0, zip.Length - 65557); i--)
			if (BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(i)) == 0x06054B50)
			{
				eocd = i;
				break;
			}
		if (eocd < 0)
			throw new InvalidDataException("No zip end record.");
		int count = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(eocd + 10));
		var cdSize = BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(eocd + 12));
		var cdOff = BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(eocd + 16));
		if (cdOff == 0xFFFFFFFF || count == 0xFFFF)
			throw new InvalidDataException("Zip64 archives are not aligned here.");
		using var o = new MemoryStream();
		var cd = zip.AsSpan((int)cdOff, (int)cdSize).ToArray();
		var p = 0;
		for (var n = 0; n < count; n++)
		{
			if (BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(p)) != 0x02014B50)
				throw new InvalidDataException("Broken central directory.");
			var method = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 10));
			var csize = BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(p + 20));
			int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 28));
			int extraLen = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 30));
			int commentLen = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 32));
			var localOff = (int)BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(p + 42));
			var name = Encoding.UTF8.GetString(cd, p + 46, nameLen);
			int lName = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(localOff + 26));
			int lExtra = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(localOff + 28));
			var flags = BinaryPrimitives.ReadUInt16LittleEndian(zip.AsSpan(localOff + 6));
			var dataStart = localOff + 30 + lName + lExtra;
			var newLocal = (int)o.Position;
			var align = method == 0 ? (name.EndsWith(".so", StringComparison.Ordinal) ? soAlignment : alignment) : 1;
			var pad = 0;
			if (align > 1)
			{
				var bare = newLocal + 30 + lName;
				pad = (int)((align - bare % align) % align);
			}
			var header = zip.AsSpan(localOff, 30).ToArray();
			BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(28), (ushort)pad);
			o.Write(header);
			o.Write(zip, localOff + 30, lName);
			o.Write(new byte[pad]);
			o.Write(zip, dataStart, (int)csize);
			if ((flags & 8) != 0)
			{
				var dd = dataStart + (int)csize;
				var ddLen = BinaryPrimitives.ReadUInt32LittleEndian(zip.AsSpan(dd)) == 0x08074B50 ? 16 : 12;
				o.Write(zip, dd, ddLen);
			}
			BinaryPrimitives.WriteUInt32LittleEndian(cd.AsSpan(p + 42), (uint)newLocal);
			p += 46 + nameLen + extraLen + commentLen;
		}
		var newCd = (uint)o.Position;
		o.Write(cd);
		var end = zip.AsSpan(eocd).ToArray();
		BinaryPrimitives.WriteUInt32LittleEndian(end.AsSpan(16), newCd);
		o.Write(end);
		return o.ToArray();
	}
}
