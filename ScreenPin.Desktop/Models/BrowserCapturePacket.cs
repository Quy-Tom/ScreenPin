using System;
using System.Buffers.Binary;
namespace ScreenPin.Models;
public readonly record struct BrowserCapturePacket(uint Sequence,long Timestamp,ushort Width,ushort Height,bool IsKeyFrame,ReadOnlyMemory<byte> Payload)
{
    public const int HeaderSize=32;
    public const uint Magic=0x314E5053;
    public const byte Version=1;
    public const int MaxPayloadSize=4*1024*1024;
    public static bool TryParse(ReadOnlyMemory<byte> buffer,out BrowserCapturePacket packet)
    {
        packet=default;
        if(buffer.Length<HeaderSize)return false;
        var span=buffer.Span;
        if(BinaryPrimitives.ReadUInt32LittleEndian(span)!=Magic||span[4]!=Version||span[5]>1)return false;
        uint sequence=BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8,4));
        long timestamp=BinaryPrimitives.ReadInt64LittleEndian(span.Slice(12,8));
        ushort width=BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(20,2));
        ushort height=BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(22,2));
        uint length=BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(24,4));
        if(width==0||height==0||width>2560||height>1440||(width&1)!=0||(height&1)!=0)return false;
        if(length==0||length>MaxPayloadSize||buffer.Length!=HeaderSize+(int)length)return false;
        packet=new BrowserCapturePacket(sequence,timestamp,width,height,span[5]==1,buffer.Slice(HeaderSize,(int)length));
        return true;
    }
}
