using System.Security.Cryptography;
using System.Diagnostics;
using System.Text;
using static System.Buffers.Binary.BinaryPrimitives;
using static Bytes;
#pragma warning disable SYSLIB5006
sealed class Fake:IHardware
{
    internal byte[] H=RandomBytes(32),T=RandomBytes(32);
    internal int Calls;
    public Device Create(bool titan,byte[] vault,CancellationToken ct)=>new(RandomBytes(32),RandomBytes(48),RandomBytes(64));
    public Secret Get(bool titan,Device d,CancellationToken ct){Calls++;return new((titan?T:H).ToArray());}
}
static partial class Tests
{
    static int pass,fail,skip;
    static readonly string root=Path.Combine(Directory.GetCurrentDirectory(),"Run-"+Guid.NewGuid().ToString("N"));
    static string Dir(string sub)=>Directory.CreateDirectory(Path.Combine(root,sub)).FullName;
    static void Test(string name,Action test)
    {
        try{test();Console.WriteLine("PASS "+name);pass++;}
        catch(NotSupportedException ex) when(ex.Message=="symlink privilege"){skip++;Console.WriteLine($"SKIP {name}: {ex.Message}");} catch(Exception ex){Console.WriteLine($"FAIL {name} {ex}");fail++;}
    }
    static void Refuse(Action action)
    {
        try{action();}
        catch(Exception ex) when(ex is InvalidDataException or CryptographicException or IOException or UnauthorizedAccessException or OperationCanceledException or OverflowException or EncoderFallbackException){return;}
        throw new Exception("Expected refusal");
    }
    static void Ignore(string stage){}
    static readonly Fake hw=new();
    static readonly Container codec=new(default,(_,_,_)=>{});
    static Profile profile=null!;
    static Kit kit=null!;
    static UnlockedKeys keys=null!;
    static byte[] Seal(byte[] data,string name="資料 🔑.txt")
    {
        using var output=new MemoryStream();
        codec.Encrypt(new MemoryStream(data),name,output,profile,keys);
        return output.ToArray();
    }
    static byte[] Open(byte[] data,Kit? recovery=null,string expected="資料 🔑.txt")
    {
        using var output=new MemoryStream();
        UnlockedKeys? k=null;
        try
        {
            codec.Decrypt(new MemoryStream(data),recovery?.Trust??profile.Trust,
                p=>k=recovery==null?p.Normal(hw,false,default,Ignore):p.Recover(recovery),
                (name,n)=>{Require(name==expected);return output;});
            return output.ToArray();
        }
        finally{k?.Dispose();}
    }
    static Input Item(string path)=>new(path,new FileInfo(path).Length);
    static Update Run(Input[] items,string dest,Mode mode,CancellationToken ct=default,Action<Update>? report=null)
        =>Batch.Run(items,Dir(dest),mode,mode==Mode.Recovery?null:profile,mode==Mode.Recovery?kit:null,hw,Path.Combine(root,"private"),ct,report??(_=>{}));
    [STAThread]
    static int Main(string[] args)
    {
        Require(File.Exists("PQHV.slnx"));
        if(args.Length==2 && args[0]=="--independent")
        {
            string temp=args[1];
            Require(Path.GetDirectoryName(temp)==Directory.GetCurrentDirectory() && Path.GetFileName(temp).StartsWith("Run-"));
            var dest=Path.Combine(temp,"independent");
            using var recovery=new Kit(Storage.Load(Path.Combine(dest,"kit.pqhv-recovery"),Kit.Size));
            Equal(Open(File.ReadAllBytes(Path.Combine(dest,"data.pqhv")),recovery),[9,8,7]);
            Require(hw.Calls==0);
            return 0;
        }
        if(args.Length==2 && args[0]=="--abrupt")
        {
            string temp=args[1];
            Require(Path.GetDirectoryName(temp)==Directory.GetCurrentDirectory() && Path.GetFileName(temp).StartsWith("Run-") && Directory.Exists(temp));
            var stage=new Stage(Path.Combine(temp,"abrupt.bin"),16,Path.Combine(temp,"private"));
            stage.Stream.Write([1,2,3]);stage.Stream.Flush(true);
            Environment.Exit(73);
        }
        Console.WriteLine($"{DateTime.Now:s} {Environment.Version} {root}");
        Directory.CreateDirectory(root);
        (profile,kit)=Profile.Enroll(hw,default,Ignore);
        using(kit)
        using(keys=profile.Normal(hw,true,default,Ignore))
        {
            if(args.Contains("--large"))Test("5 GiB real file + streaming + SHA512",Large);
            else if(args.Contains("--gui")){Test("WinForms 8 pages, fonts, log, add, close",Gui);Test("zoom, focus, bounds, debounce and restart",Zoom);Test("9-17 layout, dialog, header and resource stability",Layout);Test("zoom during real crypto with mock devices",DuringBatch);}
            else {Crypto();Format();Files();Preferences();}
        }
        Console.WriteLine($"PASS={pass} FAIL={fail} SKIP={skip}");
        return fail==0?0:1;
    }
    static void Crypto()
    {
        Test("runtime KEM/DSA, GCM and HKDF",Probe.Run);
        foreach(string v in new[]{"ML-KEM-keyGen-FIPS203","ML-DSA-keyGen-FIPS204"})
        Test("NIST ACVP "+v,()=>{
            var vector=File.ReadAllLines("tests/"+v+".txt");
            byte[] seed=Convert.FromHexString(vector[2]),pub;
            if(v.Contains("KEM")){using var k=MLKem.ImportPrivateSeed(MLKemAlgorithm.MLKem1024,seed);pub=k.ExportEncapsulationKey();}
            else {using var k=MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa87,seed);pub=k.ExportMLDsaPublicKey();}
            Equal(SHA256.HashData(pub),Convert.FromHexString(vector[3]));
        });
        Test("RFC5869 A.1 + SHA512 independent expansion",()=>{
            byte[] ikm=Enumerable.Repeat((byte)11,22).ToArray(), salt=Convert.FromHexString("000102030405060708090A0B0C"),info=Convert.FromHexString("F0F1F2F3F4F5F6F7F8F9");
            Equal(HKDF.DeriveKey(HashAlgorithmName.SHA256,ikm,42,salt,info),Convert.FromHexString("3cb25f25faacd57a90434f64d0362f2a2d2d0a90cf1a5a4c5db02d56ecc4c5bf34007208d5b887185865"));
            Equal(HKDF.DeriveKey(HashAlgorithmName.SHA512,ikm,32,salt,info),HMACSHA512.HashData(HMACSHA512.HashData(salt,ikm),(byte[])[..info,1])[..32]);
        });
        Test("AES-GCM 256 empty KAT and bad tag",()=>{
            using var a=new AesGcm(new byte[32],16);
            byte[] tag=new byte[16];
            a.Encrypt(new byte[12],Array.Empty<byte>(),Array.Empty<byte>(),tag);
            Equal(tag,Convert.FromHexString("530f8afbc74536b9a963b4f1c4cb738b"));
            tag[0]^=1;Refuse(()=>a.Decrypt(new byte[12],Array.Empty<byte>(),tag,Array.Empty<byte>()));
        });
        Test("H/T absent, changed or swapped",()=>{
            foreach(var f in new[]{new Fake{H=[],T=hw.T},new Fake{T=[],H=hw.H},new Fake{H=hw.H},new Fake{T=hw.T},new Fake{H=hw.T,T=hw.H}})
                Refuse(()=>profile.Normal(f,true,default,Ignore).Dispose());
        });
        Test("recovery decrypt only, bad R with valid checksum",()=>{
            using var k=profile.Recover(kit);Require(k.Signing==null);
            using var wrong=Kit.Build(profile,RandomBytes(32));Refuse(()=>profile.Recover(wrong).Dispose());
            Refuse(()=>codec.Encrypt(new MemoryStream(),"x",new MemoryStream(),profile,k));
        });
        Test("corrupt kit/profile and wrong vault",()=>{
            byte[] a=kit.Raw.ToArray();a[29]^=1;Refuse(()=>new Kit(a));Require(a.All(x=>x==0));
            a=profile.Raw.ToArray();a[130]^=1;Refuse(()=>new Profile(a));
            var (other,wrong)=Profile.Enroll(new Fake(),default,Ignore);
            using(wrong){Refuse(()=>Open(Seal([]),wrong));Refuse(()=>profile.Trust.Check(other));}
        });
        Test("KDF purpose and record index separation",()=>{
            var salt=RandomBytes(32);var s=RandomBytes(32);
            var values=new HashSet<string>();
            foreach(byte use in new byte[]{1,2,3,4,11,12,13})foreach(int i in new[]{0,1,262144,262145})
                Require(values.Add(Convert.ToHexString(Derive(s,salt,profile.Id,use,Number(i)))));
        });
        Test("WebAuthn signed RP, UP UV BE BS, challenge, credential",()=>{
            using var e=ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var q=e.ExportParameters(false).Q;
            var d=new Device(RandomBytes(32),RandomBytes(48),[..q.X!,..q.Y!]);
            byte[] auth=[..SHA256.HashData(Utf.GetBytes(WebAuthn.Rp(false))),5,0,0,0,0];
            byte[] json=RandomBytes(32);
            byte[] sig=e.SignData((byte[])[..auth,..SHA256.HashData(json)],HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence);
            WebAuthn.Verify(d,false,d.Id,auth,json,sig);
            Refuse(()=>WebAuthn.Verify(d,true,d.Id,auth,json,sig));
            Refuse(()=>WebAuthn.Verify(d,false,RandomBytes(48),auth,json,sig));
            Refuse(()=>WebAuthn.Verify(d,false,d.Id,auth,RandomBytes(32),sig));
            foreach(byte flags in new byte[]{1,4,13,21,29,69}){auth[32]=flags;Refuse(()=>WebAuthn.Flags(auth,false,false));}
            auth[32]=69;
            byte[] att=[..auth,..Convert.FromHexString("9DDD1817AF5A4672A2B93E3DD95000A9"),0,48,..d.Id,
                ..Convert.FromHexString("A5010203262001215820"),..q.X!,0x22,0x58,0x20,..q.Y!];
            Equal(WebAuthn.Public(att,d.Id,false),d.XY);
            att[37]^=1;Refuse(()=>WebAuthn.Public(att,d.Id,false));
        });
        Test("read-only native API and PnP",()=>Console.WriteLine(WebAuthn.Diagnose()));
    }
    static void Format()
    {
        const int C=Container.Chunk,H=Container.Header;
        foreach(int size in new[]{0,1,C-1,C,C+1,2*C+241})
        Test("normal and independent recovery "+size,()=>{
            var data=RandomBytes(size);var a=Seal(data);Require(a.Length==Container.Size(size));
            Equal(data,Open(a));int calls=hw.Calls;Equal(data,Open(a,kit));Require(hw.Calls==calls);
        });
        Test("255 UTF16 name",()=>{var name=new string('テ',255);Equal(Open(Seal([1],name),kit,name),[1]);});
        Test("fresh file id, capsule, salt, nonce",()=>{
            byte[] a=Seal([]),b=Seal([]);
            foreach(var (pos,len) in new[]{(32,16),(6818,1568),(8386,32),(8418,4)})Require(!a.AsSpan(pos,len).SequenceEqual(b.AsSpan(pos,len)));
        });
        Test("1 TiB / overflow boundaries",()=>{
            Require(Container.Count(1L<<40)==262144 && Container.Size(1L<<40)==(1L<<40)+8442+1024+80+29L*262146+4627);
            foreach(long n in new[]{-1L,Container.Limit+1,long.MaxValue,long.MinValue})Refuse(()=>Container.Size(n));
        });
        byte[] good=Seal(RandomBytes(C*2)),different=Seal(RandomBytes(C*2));
        int first=H+1053,next=first+C+29;
        Test("pre-auth refusal magic, version, suite, size, profile, key, metadata, ciphertext, signature",()=>{
            int calls=hw.Calls;
            foreach(int offset in new[]{0,8,10,12,16,48+3902,8422,8426,8433,8434,8441,H,H+20,first+21,next+30,good.Length-1})
            {good[offset]^=128;Refuse(()=>Open(good));good[offset]^=128;}
            Require(hw.Calls==calls);
        });
        Test("truncation, missing records, extra",()=>{
            foreach(int cut in new[]{1,13,4627+109,C+29})Refuse(()=>Open(good[..^cut]));
            Refuse(()=>Open([..good,0]));
        });
        void Resign(byte[] data)
        {
            int end=data.Length-4627;
            keys.Signing!.SignData((byte[])[.."ATRDPQHV/v1/sign/"u8,..SHA512.HashData(data.AsSpan(0,end))]).CopyTo(data,end);
        }
        Test("validly signed record swap, duplicate, foreign, length",()=>{
            for(int i=0;i<4;i++)
            {
                var x=good.ToArray();
                if(i==0){good.AsSpan(next,C+29).CopyTo(x.AsSpan(first));good.AsSpan(first,C+29).CopyTo(x.AsSpan(next));}
                if(i==1)good.AsSpan(first,C+29).CopyTo(x.AsSpan(next));
                if(i==2)different.AsSpan(first,C+29).CopyTo(x.AsSpan(first));
                if(i==3)WriteInt32LittleEndian(x.AsSpan(first+9),int.MaxValue);
                Resign(x);Refuse(()=>Open(x));
            }
        });
        Test("valid signature with invalid KEM, tags or final ciphertext",()=>{
            foreach(int at in new[]{6818,first-1,next-1,good.Length-4628})
            {var x=good.ToArray();x[at]^=1;Resign(x);Refuse(()=>Open(x));}
        });
        Test("signing key replaced, recomputed profile checksum",()=>{
            var x=good.ToArray();x[48+3902]^=1;
            SHA256.HashData(x.AsSpan(48,6738),x.AsSpan(48+6738));Resign(x);
            int calls=hw.Calls;Refuse(()=>Open(x));Require(calls==hw.Calls);
        });
    }
    static void Large()
    {
        string src=Path.Combine(root,"large.bin");
        const long length=5L<<30;
        Require(Storage.Local(src).AvailableFreeSpace>18L<<30);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        var timer=Stopwatch.StartNew();
        using(var file=new FileStream(src,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            byte[] data=new byte[Container.Chunk];
            for(int n=0;n<1280;n++){RandomNumberGenerator.Fill(data);hash.AppendData(data);file.Write(data);}
            file.Flush(true);
        }
        Console.WriteLine($"generated {length} B {timer.Elapsed.TotalSeconds:F2}s");
        var expected=hash.GetHashAndReset();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        using var gui=new MainWindow(Path.Combine(root,"large.ini")){ShowInTaskbar=false,Opacity=0};
        gui.Show();Application.DoEvents();
        int ticks=0;long worst=0,last=timer.ElapsedMilliseconds;
        using var beat=new System.Windows.Forms.Timer{Interval=100};
        beat.Tick+=(_,_)=>{ticks++;worst=Math.Max(worst,timer.ElapsedMilliseconds-last);last=timer.ElapsedMilliseconds;};
        beat.Start();
        IProgress<Update> display=new Progress<Update>(x=>gui.ShowUpdate(x,length));
        Update Pump(Input input,string output,Mode mode,CancellationTokenSource? cancel=null)
        {
            var task=Task.Run(()=>Run([input],output,mode,cancel?.Token??default,x=>{
                if(x.Result=="失敗")Console.WriteLine(x.Stage);
                display.Report(x);
                if(x.Stage=="暗号化" && x.Bytes>=64L<<20)cancel?.Cancel();
            }));
            while(!task.IsCompleted){Application.DoEvents();Thread.Sleep(5);}
            Application.DoEvents();
            return task.GetAwaiter().GetResult();
        }
        using var stop=new CancellationTokenSource();
        Require(Pump(Item(src),"cancel",Mode.Encrypt,stop).Cancel==1 && !Directory.EnumerateFileSystemEntries(Dir("cancel")).Any());
        Console.WriteLine("cancelled large input after >=64 MiB; no published output");
        var sealedResult=Pump(Item(src),"cipher",Mode.Encrypt);
        Require(sealedResult.Ok==1);
        var path=Directory.GetFiles(Dir("cipher")).Single();
        Console.WriteLine($"encrypted {new FileInfo(path).Length} B {sealedResult.Elapsed.TotalSeconds:F2}s {5120/sealedResult.Elapsed.TotalSeconds:F1} MiB/s");
        var plain=Pump(Item(path),"plain",Mode.Decrypt); beat.Stop();gui.Close();Require(ticks>0);Console.WriteLine($"WinForms ticks {ticks}; max tick interval {worst} ms");
        Require(plain.Ok==1);
        using var after=File.OpenRead(Path.Combine(root,"plain","large.bin"));
        Equal(expected,SHA512.HashData(after));
        using var before=File.OpenRead(src);Equal(expected,SHA512.HashData(before));
        Console.WriteLine($"decrypted {after.Length} B {plain.Elapsed.TotalSeconds:F2}s {5120/plain.Elapsed.TotalSeconds:F1} MiB/s; SHA512 both matched, peak working set {Process.GetCurrentProcess().PeakWorkingSet64} B");
    }
}




