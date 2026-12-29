// Bound all allocations before parsing. The same file handle stays open across both passes.
#pragma warning disable SYSLIB5006
sealed class Container(CancellationToken ct,Action<string,long,long> progress)
{
    internal const long Limit=1L<<40;
    internal const int Chunk=4194304, Header=8442, Signature=4627;
    internal static long Count(long length)
    {
        Require(length is >=0 and <=Limit,"1 TiB の上限外です");
        return (length+Chunk-1)/Chunk;
    }
    internal static long Size(long length)=>checked(Header+1024+length+80+29*(Count(length)+2)+Signature);
    static byte[] Message(byte[] digest)=>[.."ATRDPQHV/v1/sign/"u8,..digest];

    internal void Encrypt(Stream input,string name,Stream output,Profile profile,UnlockedKeys keys)
    {
        long length=input.Length;
        var n=Count(length);
        ct.ThrowIfCancellationRequested();
        Require(keys.Signing!=null,"署名鍵が必要です");
        Equal(keys.Signing!.ExportMLDsaPublicKey(),profile.Signing);
        Equal(keys.Kem.ExportEncapsulationKey(),profile.PublicKem);
        keys.Kem.Encapsulate(out var capsule,out var shared);
        using var secret=new Secret(shared);
        byte[] header=[.."ATRDPQHV"u8,1,0,1,0,..BitConverter.GetBytes(Header),..profile.Id,..RandomBytes(16),
            ..profile.Raw,..capsule,..RandomBytes(36),..BitConverter.GetBytes(Chunk),..Number(length),..Number(n)];
        Require(header.Length==Header);
        output.Write(header);
        using var pipe=new Records(header,shared,output,true);
        using var meta=new Secret(new byte[1024]);
        int bytes=Utf.GetBytes(Storage.Name(name),meta.Data.AsSpan(2));
        WriteUInt16LittleEndian(meta.Data,(ushort)bytes);
        pipe.Record(11,0,meta.Data);
        Transfer(input,pipe,length,true);
        ct.ThrowIfCancellationRequested();
        progress("ML-DSA 署名",length,length);
        var sig=keys.Signing.SignData(Message(pipe.Digest()));
        output.Write(sig);
        Require(output.Position==Size(length));
    }

    internal void Decrypt(Stream input,Trust trust,Func<Profile,UnlockedKeys> unlock,Func<string,long,Stream> destination)
    {
        ct.ThrowIfCancellationRequested();
        byte[] header=new byte[Header];
        input.ReadExactly(header);
        Equal(header.AsSpan(0,12),"ATRDPQHV\u0001\0\u0001\0"u8,"非対応の形式・版・暗号スイート");
        Require(ReadInt32LittleEndian(header.AsSpan(12))==Header && ReadInt32LittleEndian(header.AsSpan(8422))==Chunk);
        long length=ReadInt64LittleEndian(header.AsSpan(8426));
        Require(ReadInt64LittleEndian(header.AsSpan(8434))==Count(length) && input.Length==Size(length));
        var profile=new Profile(header[48..6818]);
        Equal(header.AsSpan(16,16),profile.Id);
        trust.Check(profile);
        byte[] digest,sig=new byte[Signature];
        using(var dsa=MLDsa.ImportMLDsaPublicKey(MLDsaAlgorithm.MLDsa87,profile.Signing))
        using(var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA512))
        {
            hash.AppendData(header);
            var buf=new byte[Chunk];
            long end=input.Length-Signature;
            while(input.Position<end)
            {
                ct.ThrowIfCancellationRequested();
                int take=(int)Math.Min(buf.Length,end-input.Position);
                input.ReadExactly(buf.AsSpan(0,take)); hash.AppendData(buf,0,take);
                progress("署名検証",input.Position,end);
            }
            input.ReadExactly(sig);
            digest=hash.GetHashAndReset();
            Require(input.ReadByte()==-1 && dsa.VerifyData(Message(digest),sig),"ML-DSA 署名が不正です");
        }
        ct.ThrowIfCancellationRequested();
        var keys=unlock(profile); // owned and disposed by the current batch
        ct.ThrowIfCancellationRequested();
        Equal(keys.Kem.ExportEncapsulationKey(),profile.PublicKem);
        using var secret=new Secret(keys.Kem.Decapsulate(header[6818..8386]));
        input.Position=0; var again=new byte[Header]; input.ReadExactly(again); Equal(header,again);
        using var pipe=new Records(header,secret.Data,input,false);
        using var meta=new Secret(new byte[1024]);
        pipe.Record(11,0,meta.Data);
        int len=ReadUInt16LittleEndian(meta.Data);
        Require(len is >=1 and <=1022 && !meta.Data.AsSpan(len+2).ContainsAnyExcept((byte)0));
        var name=Storage.Name(Utf.GetString(meta.Data,2,len));
        var output=destination(name,length);
        Transfer(output,pipe,length,false);
        Equal(pipe.Digest(),digest);
        byte[] endSig=new byte[Signature]; input.ReadExactly(endSig);
        Equal(endSig,sig); Require(input.ReadByte()==-1 && output.Position==length);
        ct.ThrowIfCancellationRequested();
    }

    void Transfer(Stream plain,Records pipe,long length,bool encrypt)
    {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var buffer=new Secret(new byte[(int)Math.Min(length,Chunk)]);
        long done=0, i=0;
        while(done<length)
        {
            ct.ThrowIfCancellationRequested();
            int take=(int)Math.Min(Chunk,length-done);
            var block=buffer.Data.AsSpan(0,take);
            if(encrypt) plain.ReadExactly(block);
            pipe.Record(12,++i,block);
            hash.AppendData(block);
            if(!encrypt) plain.Write(block);
            done+=take;
            progress(encrypt?"暗号化":"復号",done,length);
        }
        ct.ThrowIfCancellationRequested();
        Require(!encrypt || plain.ReadByte()==-1);
        progress("完全性照合",done,length);
        using var expected=new Secret(new byte[80]);
        WriteInt64LittleEndian(expected.Data,done); WriteInt64LittleEndian(expected.Data.AsSpan(8),i);
        hash.GetHashAndReset(expected.Data.AsSpan(16));
        using var final=new Secret(new byte[80]);
        if(encrypt) expected.Data.CopyTo(final.Data,0);
        pipe.Record(13,i+1,final.Data);
        Equal(expected.Data,final.Data,"最終レコードまたは SHA-512 が一致しません");
    }

    sealed class Records:IDisposable
    {
        readonly byte[] id,fileId,salt,noncePrefix,key,headHash,cipher=new byte[Chunk];
        readonly Stream stream;
        readonly bool encrypt;
        readonly IncrementalHash hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        internal Records(byte[] header,byte[] shared,Stream stream,bool encrypt)
        {
            this.stream=stream; this.encrypt=encrypt;
            id=header[16..32]; fileId=header[32..48]; salt=header[8386..8418]; noncePrefix=header[8418..8422];
            headHash=SHA512.HashData(header); hash.AppendData(header);
            key=Derive(shared,salt,id,4,fileId);
        }
        internal void Record(byte type,long index,Span<byte> plain)
        {
            Require(index is >=0 and <=262145 && plain.Length<=Chunk);
            byte[] prefix=[type,..Number(index),..BitConverter.GetBytes(plain.Length)];
            byte[] aad=[..headHash,..prefix], nonce=[..noncePrefix,..Number(index)], tag=new byte[16];
            using var sub=new Secret(Derive(key,salt,id,type,[..fileId,..Number(index)]));
            using var aes=new AesGcm(sub.Data,16);
            var body=cipher.AsSpan(0,plain.Length);
            if(encrypt)
            {
                aes.Encrypt(nonce,plain,body,tag,aad);
                stream.Write(prefix); stream.Write(body); stream.Write(tag);
            }
            else
            {
                byte[] actual=new byte[13]; stream.ReadExactly(actual); Equal(actual,prefix,"レコード順・長さエラー");
                stream.ReadExactly(body); stream.ReadExactly(tag);
                aes.Decrypt(nonce,body,tag,plain,aad);
            }
            hash.AppendData(prefix); hash.AppendData(body); hash.AppendData(tag);
        }
        internal byte[] Digest()=>hash.GetHashAndReset();
        public void Dispose(){ZeroMemory(key);hash.Dispose();}
    }
}
#pragma warning restore SYSLIB5006
