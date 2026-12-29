global using System.Security.Cryptography;
global using System.Text;
global using static System.Security.Cryptography.CryptographicOperations;
global using static Bytes;
global using static System.Buffers.Binary.BinaryPrimitives;
global using System.Diagnostics;
global using System.Runtime.InteropServices;
[assembly:DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

static class Bytes
{
    internal static byte[] RandomBytes(int n)=>RandomNumberGenerator.GetBytes(n);
    internal static void Require(bool valid,string reason="形式または整合性の検査に失敗しました")
    {
        if(!valid) throw new InvalidDataException(reason);
    }
    internal static void Equal(ReadOnlySpan<byte> a,ReadOnlySpan<byte> b,string reason="整合性エラー")
        => Require(FixedTimeEquals(a,b),reason);
    internal static readonly UTF8Encoding Utf=new(false,true);
    internal static byte[] Number(long n)=>BitConverter.GetBytes(n);
    internal static byte[] Derive(byte[] input,byte[] salt,byte[] id,byte use,byte[] extra)
        => HKDF.DeriveKey(HashAlgorithmName.SHA512,input,32,salt,[.."ATRDPQHV/v1/"u8,..id,use,..extra]);
}

sealed class Secret(byte[] value):IDisposable
{
    internal readonly byte[] Data=value;
    public void Dispose()=>ZeroMemory(Data);
}

record Device(byte[] Input,byte[] Id,byte[] XY)
{
    internal byte[] Encode(byte mode)
    {
        Require(Input.Length==32 && Id.Length is >0 and <=1024 && XY.Length==64);
        return [mode,..Input,..BitConverter.GetBytes((ushort)Id.Length),..Id,..new byte[1024-Id.Length],..XY];
    }
    internal static Device Parse(byte[] data,byte mode)
    {
        int n=ReadUInt16LittleEndian(data.AsSpan(33));
        Require(data[0]==mode && n is >0 and <=1024 && !data.AsSpan(35+n,1024-n).ContainsAnyExcept((byte)0));
        return new(data[1..33],data[35..(35+n)],data[1059..]);
    }
}

interface IHardware
{
    Device Create(bool titan,byte[] vault,CancellationToken ct);
    Secret Get(bool titan,Device device,CancellationToken ct);
}

record Trust(byte[] Id,byte[] SigningHash,byte[] ProfileHash)
{
    internal void Check(Profile p)
    {
        Equal(Id,p.Id,"Vault ID が一致しません");
        Equal(SigningHash,SHA256.HashData(p.Signing),"署名公開鍵が一致しません");
        Equal(ProfileHash,SHA256.HashData(p.Raw),"プロファイルが一致しません");
    }
}

sealed class Kit:IDisposable
{
    internal const int Size=154;
    internal readonly byte[] Raw;
    internal readonly Trust Trust;
    internal Kit(byte[] data)
    {
        try
        {
            Require(data.Length==Size && data.AsSpan(0,8).SequenceEqual("PQHVRC01"u8) && ReadUInt16LittleEndian(data.AsSpan(8))==1);
            Equal(SHA256.HashData(data.AsSpan(0,122)),data.AsSpan(122),"回復キット破損");
            Trust=new(data[10..26],data[58..90],data[90..122]); Raw=data;
        }
        catch { ZeroMemory(data); throw; }
    }
    internal static Kit Build(Profile p,byte[] r)
    {
        var a=new byte[Size];
        "PQHVRC01"u8.CopyTo(a); a[8]=1; p.Id.CopyTo(a,10);
        SHA256.HashData(p.Signing).CopyTo(a,58); SHA256.HashData(p.Raw).CopyTo(a,90);
        r.CopyTo(a,26); SHA256.HashData(a.AsSpan(0,122),a.AsSpan(122));
        return new(a);
    }
    public void Dispose()=>ZeroMemory(Raw);
}

// The net10 PQC surface is marked experimental. Pin SDK/runtime and verify by real operations.
#pragma warning disable SYSLIB5006
sealed class UnlockedKeys(MLKem kem,MLDsa? signing):IDisposable
{
    internal readonly MLKem Kem=kem;
    internal readonly MLDsa? Signing=signing;
    public void Dispose(){Kem.Dispose();Signing?.Dispose();}
}

sealed class Profile
{
    internal const int Size=6770, Core=6494;
    internal readonly byte[] Raw,Id,Signing,PublicKem;
    internal readonly Device Hello,Titan;
    internal readonly Trust Trust;

    internal Profile(byte[] data)
    {
        Require(data.Length==Size && data.AsSpan(0,8).SequenceEqual("PQHVPR01"u8));
        Equal(SHA256.HashData(data.AsSpan(0,6738)),data.AsSpan(6738),"プロファイル破損");
        Raw=data; Id=data[8..24]; Hello=Device.Parse(data[88..1211],1); Titan=Device.Parse(data[1211..2334],2);
        PublicKem=data[2334..3902]; Signing=data[3902..Core];
        Trust=new(Id,SHA256.HashData(Signing),SHA256.HashData(data));
    }

    static Secret Combine(Secret h,Secret t)
    {
        Require(h.Data.Length==32 && t.Data.Length==32,"PRF 出力長エラー");
        return new([..h.Data,..t.Data]);
    }

    static void Wrap(byte[] raw,byte purpose,byte[] source,byte[] seed,bool seal)
    {
        int pos=purpose switch {1=>Core,2=>Core+92,3=>Core+152,_=>throw new ArgumentException()};
        using var key=new Secret(Derive(source,purpose==3?raw[56..88]:raw[24..56],raw[8..24],purpose,[]));
        using var aes=new AesGcm(key.Data,16);
        var nonce=raw.AsSpan(pos,12); var body=raw.AsSpan(pos+12,seed.Length);
        var tag=raw.AsSpan(pos+12+seed.Length,16);
        byte[] aad=[..SHA512.HashData(raw.AsSpan(0,Core)),purpose];
        if(seal){RandomNumberGenerator.Fill(nonce); aes.Encrypt(nonce,seed,body,tag,aad);}
        else aes.Decrypt(nonce,body,tag,seed,aad);
    }

    internal static (Profile,Kit) Enroll(IHardware hw,CancellationToken ct,Action<string> report)
    {
        byte[] id=RandomBytes(16);
        report("Windows Hello 登録");
        var hello=hw.Create(false,id,ct);
        report("Windows Hello 認証");
        using var h=hw.Get(false,hello,ct);
        report("Titan 検出・登録 / PIN とタッチ");
        var titan=hw.Create(true,id,ct);
        report("Titan 認証 / PIN とタッチ");
        using var t=hw.Get(true,titan,ct);
        ct.ThrowIfCancellationRequested();
        report("PQC 鍵生成");
        using var pair=Combine(h,t);
        using var kem=MLKem.GenerateKey(MLKemAlgorithm.MLKem1024);
        using var dsa=MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
        using var k=new Secret(kem.ExportPrivateSeed());
        using var d=new Secret(dsa.ExportMLDsaPrivateSeed());
        using var r=new Secret(RandomBytes(32));
        Require(k.Data.Length==64 && d.Data.Length==32);
        byte[] raw=[.."PQHVPR01"u8,..id,..RandomBytes(64),..hello.Encode(1),..titan.Encode(2),
            ..kem.ExportEncapsulationKey(),..dsa.ExportMLDsaPublicKey(),..new byte[Size-Core]];
        Wrap(raw,1,pair.Data,k.Data,true); Wrap(raw,2,pair.Data,d.Data,true); Wrap(raw,3,r.Data,k.Data,true);
        SHA256.HashData(raw.AsSpan(0,6738),raw.AsSpan(6738));
        var p=new Profile(raw);
        using var verify=p.Open(pair.Data,false,true);
        return (p,Kit.Build(p,r.Data));
    }

    internal UnlockedKeys Normal(IHardware hw,bool sign,CancellationToken ct,Action<string> report)
    {
        report("Windows Hello 認証待ち");
        using var h=hw.Get(false,Hello,ct);
        report("Titan 検出・認証待ち / PIN とタッチ");
        using var t=hw.Get(true,Titan,ct);
        ct.ThrowIfCancellationRequested();
        using var pair=Combine(h,t);
        report("通常鍵の復元");
        return Open(pair.Data,false,sign);
    }

    internal UnlockedKeys Recover(Kit kit)
    {
        kit.Trust.Check(this);
        using var r=new Secret(kit.Raw[26..58]);
        return Open(r.Data,true,false);
    }

    UnlockedKeys Open(byte[] material,bool recovery,bool sign)
    {
        using var k=new Secret(new byte[64]);
        Wrap(Raw,recovery?(byte)3:(byte)1,material,k.Data,false);
        var kem=MLKem.ImportPrivateSeed(MLKemAlgorithm.MLKem1024,k.Data);
        MLDsa? dsa=null;
        try
        {
            Equal(kem.ExportEncapsulationKey(),PublicKem);
            if(sign && !recovery)
            {
                using var d=new Secret(new byte[32]);
                Wrap(Raw,2,material,d.Data,false);
                dsa=MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa87,d.Data);
                Equal(dsa.ExportMLDsaPublicKey(),Signing);
            }
            return new(kem,dsa);
        }
        catch { kem.Dispose(); dsa?.Dispose(); throw; }
    }
}
#pragma warning restore SYSLIB5006
