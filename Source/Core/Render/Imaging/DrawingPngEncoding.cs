using System.IO;
using System.IO.Compression;
using System.Text;

namespace MicroSugar.Mxui.Rendering;

public static class DrawingPngEncoding
{
    /// <summary>AOT-safe lossless RGBA8/sRGB PNG encoding. No metadata reflection,
    /// decoder, native backend or on-screen GPU readback is involved.</summary>
    public static byte[] EncodePng(this DrawingImage image)
    {
        using var output = new MemoryStream();image.SavePng(output);return output.ToArray();
    }

    /// <summary>Write at the current position; never flush or close the destination.
    /// Stores straight alpha and sRGB. Does not retain or mutate the source pixels.</summary>
    public static void SavePng(this DrawingImage image, Stream destination)
        => image.SavePng(destination, CompressionLevel.Optimal);

    internal static void SavePng(this DrawingImage image, Stream destination, CompressionLevel compression)
    {
        if(image is null)throw new ArgumentNullException(nameof(image));
        if(destination is null)throw new ArgumentNullException(nameof(destination));
        if(!destination.CanWrite)throw new ArgumentException("Destination must be writable.",nameof(destination));
        var signature=new byte[]{137,80,78,71,13,10,26,10};destination.Write(signature,0,signature.Length);
        using(var header=new MemoryStream())
        {
            WriteUInt(header,(uint)image.PixelWidth);WriteUInt(header,(uint)image.PixelHeight);
            header.WriteByte(8);header.WriteByte(6);header.WriteByte(0);header.WriteByte(0);header.WriteByte(0);
            WriteChunk(destination,"IHDR",header.ToArray(),0,13);
        }
        WriteChunk(destination,"sRGB",new byte[]{0},0,1);
        using var compressed=new MemoryStream();
        // DeflateStream emits raw deflate on supported runtimes. PNG stores one
        // zlib stream: 32K window, no dictionary, Adler32 of filtered scanlines.
        compressed.WriteByte(0x78);compressed.WriteByte(0x9c);
        uint a=1,b=0;
        var stride=checked(image.PixelWidth*4);var row=new byte[checked(stride+1)];
        var pixels=image.PixelsForReadOnlyUse;
        using(var deflate=new DeflateStream(compressed,compression,leaveOpen:true))
        {
            for(var y=0;y<image.PixelHeight;y++)
            {
                // Filter 0 preserves bytes, including RGB beneath alpha=0.
                Buffer.BlockCopy(pixels,y*stride,row,1,stride);Adler(row,ref a,ref b);
                deflate.Write(row,0,row.Length);
            }
        }
        WriteUInt(compressed,(b<<16)|a);
        var bytes=compressed.GetBuffer();var count=checked((int)compressed.Length);
        for(var offset=0;offset<count;)
        {var length=Math.Min(65536,count-offset);WriteChunk(destination,"IDAT",bytes,offset,length);offset+=length;}
        WriteChunk(destination,"IEND",Array.Empty<byte>(),0,0);
    }

    private static void Adler(byte[] bytes,ref uint a,ref uint b)
    {
        for(var offset=0;offset<bytes.Length;)
        {
            var end=offset+Math.Min(5552,bytes.Length-offset);
            while(offset<end){a+=bytes[offset++];b+=a;}
            a%=65521;b%=65521;
        }
    }
    private static readonly uint[] CrcTable=CreateCrcTable();
    private static uint[] CreateCrcTable()
    {
        var table=new uint[256];
        for(uint index=0;index<256;index++)
        {var crc=index;for(var bit=0;bit<8;bit++)crc=(crc&1)!=0?0xedb88320^(crc>>1):crc>>1;table[index]=crc;}
        return table;
    }
    private static void WriteChunk(Stream output,string type,byte[] data,int offset,int count)
    {
        WriteUInt(output,(uint)count);var name=Encoding.ASCII.GetBytes(type);output.Write(name,0,4);
        uint crc=0xffffffff;
        foreach(var value in name)crc=CrcTable[(crc^value)&255]^(crc>>8);
        for(var index=offset;index<offset+count;index++)crc=CrcTable[(crc^data[index])&255]^(crc>>8);
        output.Write(data,offset,count);WriteUInt(output,crc^0xffffffff);
    }
    private static void WriteUInt(Stream output,uint value)
    {output.WriteByte((byte)(value>>24));output.WriteByte((byte)((value>>16)&255));output.WriteByte((byte)((value>>8)&255));output.WriteByte((byte)(value&255));}
}
