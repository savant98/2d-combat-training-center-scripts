using System;
using System.IO;
using System.IO.Compression;

/// <summary>스냅샷을 개별 압축한다. 한 프레임이 유실돼도 다음 프레임은 독립적으로 복원된다.</summary>
public static class CoopPacket
{
    public static byte[] Compress(byte[] frame)
    {
        if (frame.Length > 65536) throw new InvalidDataException();
        using var result = new MemoryStream();
        using (var writer = new BinaryWriter(result,System.Text.Encoding.UTF8,true)) writer.Write(frame.Length);
        using (var zip = new DeflateStream(result, CompressionLevel.Fastest, true)) zip.Write(frame,0,frame.Length);
        return result.ToArray();
    }

    public static byte[] Expand(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length < 0 || length > 65536) throw new InvalidDataException();
        var frame = new byte[length];
        using var zip = new DeflateStream(reader.BaseStream,CompressionMode.Decompress,true);
        int count = 0;
        while (count < length)
        {
            int n = zip.Read(frame,count,length-count);
            if (n <= 0) throw new InvalidDataException();
            count += n;
        }
        return frame;
    }
}
