using System.Buffers.Binary;
using System.IO.Compression;

namespace PiDF.Core.Imaging;

/// <summary>Escritor PNG mínimo (RGBA de 8 bits, sin filtros) para no depender de librerías externas.</summary>
public static class PngWriter
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Convierte un búfer BGRA (formato de PDFium) en un PNG RGBA.</summary>
    public static void WriteFromBgra(Stream output, ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        if (bgra.Length < (long)stride * height)
        {
            throw new ArgumentException("El búfer es más pequeño de lo que indican las dimensiones.", nameof(bgra));
        }

        output.Write(Signature);

        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], height);
        header[8] = 8;  // profundidad de bits
        header[9] = 6;  // RGBA
        header[10] = 0; // compresión deflate
        header[11] = 0; // filtrado adaptativo
        header[12] = 0; // sin entrelazado
        WriteChunk(output, "IHDR", header);

        using var compressed = new MemoryStream();
        using (var deflate = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var row = new byte[(width * 4) + 1];
            for (var y = 0; y < height; y++)
            {
                row[0] = 0;
                var source = bgra.Slice(y * stride, width * 4);
                for (var x = 0; x < width; x++)
                {
                    var offset = x * 4;
                    row[1 + offset] = source[offset + 2];
                    row[2 + offset] = source[offset + 1];
                    row[3 + offset] = source[offset];
                    row[4 + offset] = source[offset + 3];
                }

                deflate.Write(row);
            }
        }

        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", ReadOnlySpan<byte>.Empty);
    }

    public static void WriteFromBgra(string path, ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        using var stream = File.Create(path);
        WriteFromBgra(stream, bgra, width, height, stride);
    }

    private static void WriteChunk(Stream output, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        output.Write(length);

        Span<byte> typeBytes = stackalloc byte[4];
        for (var i = 0; i < 4; i++)
        {
            typeBytes[i] = (byte)type[i];
        }

        output.Write(typeBytes);
        output.Write(data);

        var crc = Crc32.Compute(typeBytes, data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        output.Write(crcBytes);
    }
}
