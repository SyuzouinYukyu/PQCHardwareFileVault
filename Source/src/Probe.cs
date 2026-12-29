using System.Security.Cryptography;
using static System.Security.Cryptography.CryptographicOperations;

// .NET 10 marks the following standardized PQC APIs experimental (SYSLIB5006).
#pragma warning disable SYSLIB5006
static class Probe
{
    internal static string Status() => $"ML-KEM {MLKem.IsSupported} / ML-DSA {MLDsa.IsSupported} / GCM {AesGcm.IsSupported}";
    internal static void Run()
    {
        if (!MLKem.IsSupported || !MLDsa.IsSupported || !AesGcm.IsSupported) throw new PlatformNotSupportedException();
        using var kem = MLKem.GenerateKey(MLKemAlgorithm.MLKem1024);
        using var dsa = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);
        byte[] k=[], d=[], s=[], t=[], key=[];
        try
        {
            k=kem.ExportPrivateSeed(); d=dsa.ExportMLDsaPrivateSeed();
            using var a=MLKem.ImportPrivateSeed(MLKemAlgorithm.MLKem1024,k);
            using var b=MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa87,d);
            kem.Encapsulate(out var ct,out s);
            t=a.Decapsulate(ct);
            var msg=RandomNumberGenerator.GetBytes(64);
            var sig=b.SignData(msg);
            if(k.Length!=64 || d.Length!=32 || sig.Length!=4627 || ct.Length!=1568 ||
                !FixedTimeEquals(s,t) || !FixedTimeEquals(kem.ExportEncapsulationKey(),a.ExportEncapsulationKey()) ||
                !FixedTimeEquals(dsa.ExportMLDsaPublicKey(),b.ExportMLDsaPublicKey()) || !dsa.VerifyData(msg,sig))
                throw new CryptographicException();
            key=HKDF.DeriveKey(HashAlgorithmName.SHA512,s,32,msg);
            using var g=new AesGcm(key,16);
            byte[] tag=new byte[16], nonce=RandomNumberGenerator.GetBytes(12), c=new byte[64], p=new byte[64];
            g.Encrypt(nonce,msg,c,tag); g.Decrypt(nonce,c,tag,p);
            if(!FixedTimeEquals(msg,p)) throw new CryptographicException();
        }
        finally { ZeroMemory(k); ZeroMemory(d); ZeroMemory(s); ZeroMemory(t); ZeroMemory(key); }
    }
}
#pragma warning restore SYSLIB5006
