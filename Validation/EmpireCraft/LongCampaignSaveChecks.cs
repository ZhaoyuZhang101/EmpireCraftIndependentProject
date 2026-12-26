using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using EmpireCraft.Core;

public static partial class RulesChecks
{
    // --groups LongCampaignSave. Exercise the byte[] boundary without allocating
    // a 2 GiB test fixture or requiring a millennium of game time on the CI host.
    sealed class ExtendedSave : Stream
    {
        static readonly byte[] Head=Encoding.UTF8.GetBytes("{\"city_leaders\":{");
        static readonly byte[] Tail=Encoding.UTF8.GetBytes("\"18\":2708}}");
        const long Size=(long)int.MaxValue+9097;
        long at;
        readonly bool writing;
        public ExtendedSave(bool verify=false)=>writing=verify;
        public override bool CanRead=>!writing;
        public override bool CanWrite=>writing;
        public override bool CanSeek=>false;
        public override long Length=>Size;
        public override long Position {get=>at;set=>throw new NotSupportedException();}
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long n)=>throw new NotSupportedException();
        public override void Flush(){}
        public override int Read(byte[] buffer,int offset,int count)
        {
            if(writing)throw new NotSupportedException();
            int n=(int)Math.Min(count,Size-at);
            Span<byte> block=buffer.AsSpan(offset,n);
            block.Fill(32);
            Slice(Head,0,block);
            Slice(Tail,Size-Tail.Length,block);
            at+=n;
            return n;
        }
        void Slice(byte[] marker,long start,Span<byte> block)
        {
            long a=Math.Max(start,at),b=Math.Min(start+marker.Length,at+block.Length);
            if(b<=a)return;
            var bytes=block.Slice((int)(a-at),(int)(b-a));
            var expected=marker.AsSpan((int)(a-start),bytes.Length);
            if(writing)Check(bytes.SequenceEqual(expected),"bad JSON boundary crossing");
            else expected.CopyTo(bytes);
        }
        public override void Write(byte[] buffer,int offset,int count)
        {
            if(!writing)throw new NotSupportedException();
            Check(at+count<=Size,"appended data");
            Span<byte> block=buffer.AsSpan(offset,count);
            Slice(Head,0,block);
            Slice(Tail,Size-Tail.Length,block);
            long a=Math.Max(Head.Length,at),b=Math.Min(Size-Tail.Length,at+count);
            if(b>a)Check(!block.Slice((int)(a-at),(int)(b-a)).ContainsAnyExcept((byte)32),"unexpected data in padding");
            at+=count;
        }
    }

    public static void LongCampaignSave()
    {
        var legacy=Encoding.UTF8.GetBytes("{\"city_leaders\":{\"0\":1},\"name\":\"洛美\"}");
        using var old=new MemoryStream();
        using(var gz=new GZipStream(old,CompressionLevel.Optimal,true))gz.Write(legacy,0,legacy.Length);
        using var recovered=new MemoryStream();
        PortedSave.Unpack(old.ToArray(),recovered);
        Check(recovered.ToArray().AsSpan().SequenceEqual(legacy),"new reader changed old UTF-8 data");
        var encoded=PortedSave.Pack(new MemoryStream(legacy));
        using var before=new GZipStream(new MemoryStream(encoded),CompressionMode.Decompress);
        using var plain=new MemoryStream();
        before.CopyTo(plain);
        Check(plain.ToArray().AsSpan().SequenceEqual(legacy),"new writer changed gzip layout");
        using var source=new ExtendedSave();
        using var sink=new ExtendedSave(true);
        byte[] packed=PortedSave.Pack(source);
        PortedSave.Unpack(packed,sink);
        Check(source.Position==source.Length && sink.Position==source.Length,"truncated ported state");
        Console.WriteLine($"LongCampaignSave PASS gzip legacy read/write, {source.Length} bytes -> {packed.Length} -> {sink.Position}");
    }
}
