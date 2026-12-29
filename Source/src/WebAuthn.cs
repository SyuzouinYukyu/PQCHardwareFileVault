using System.Text.Json;
using System.Security.Principal;

static class Detection
{
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int CM_Get_Device_ID_ListW(string filter,[Out]char[] buffer,int length,int flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int CM_Locate_DevNodeW(out uint node,string id,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int CM_Get_DevNode_Registry_PropertyW(uint node,int property,out int type,byte[] buffer,ref int length,int flags);
    internal static (int Titan,int All) Scan()
    {
        char[] list=new char[262144];
        Require(CM_Get_Device_ID_ListW("HID",list,list.Length,0x101)==0,"PnP 検出失敗");
        int all=0,titan=0;
        foreach(var id in new string(list).Split('\0',StringSplitOptions.RemoveEmptyEntries))
        {
            if(CM_Locate_DevNodeW(out var node,id,0)!=0)continue;
            byte[] b=new byte[8192];
            foreach(int prop in new[]{2,3})
            {
                int n=b.Length;
                if(CM_Get_DevNode_Registry_PropertyW(node,prop,out var type,b,ref n,0)!=0 || type!=7)continue;
                if(!Encoding.Unicode.GetString(b,0,n).Contains("UP:F1D0_U:0001",StringComparison.OrdinalIgnoreCase))continue;
                all++;
                if(id.StartsWith(@"HID\VID_18D1&PID_9470",StringComparison.OrdinalIgnoreCase))titan++;
                break;
            }
        }
        return (titan,all);
    }
    internal static void Wait(CancellationToken ct)
    {
        var timer=Stopwatch.StartNew();
        do
        {
            ct.ThrowIfCancellationRequested();
            var state=Scan();
            Require(state.All<=1,"外部 FIDO 認証器を Titan 1台のみにしてください");
            if(state.Titan==1)return;
            if(ct.WaitHandle.WaitOne(750))ct.ThrowIfCancellationRequested();
        }while(timer.Elapsed.TotalSeconds<60);
        throw new TimeoutException("Titan USB FIDO2 未検出（60秒）");
    }
}

// All offsets are for x64 SDK 10.0.26100.0 webauthn.h. See Gates/Layout.cpp.
// Zero-filled reserved fields, native BOOL/DWORD are 4 bytes, pointers 8.
sealed class Arena:IDisposable
{
    readonly List<nint> blocks=[];
    internal nint Block(int size)
    {
        nint p=Marshal.AllocHGlobal(size); blocks.Add(p);
        Marshal.Copy(new byte[size],0,p,size);
        return p;
    }
    internal nint Copy(byte[] bytes)
    {
        var p=Block(bytes.Length); Marshal.Copy(bytes,0,p,bytes.Length); return p;
    }
    internal nint Text(string s)=>Copy(Encoding.Unicode.GetBytes(s+"\0"));
    internal nint Pointer(nint p){var b=Block(8);Marshal.WriteIntPtr(b,p);return b;}
    public void Dispose(){foreach(var p in blocks)Marshal.FreeHGlobal(p);}
}

sealed class WebAuthn(nint window):IHardware
{
    const string Dll="webauthn.dll";
    [DllImport(Dll)] static extern int WebAuthNGetApiVersionNumber();
    [DllImport(Dll)] static extern int WebAuthNIsUserVerifyingPlatformAuthenticatorAvailable(out int available);
    [DllImport(Dll)] static extern int WebAuthNGetCancellationId(nint id);
    [DllImport(Dll)] static extern int WebAuthNCancelCurrentOperation(nint id);
    [DllImport(Dll)] static extern int WebAuthNAuthenticatorMakeCredential(nint hwnd,nint rp,nint user,nint alg,nint client,nint options,out nint result);
    [DllImport(Dll)] static extern int WebAuthNAuthenticatorGetAssertion(nint hwnd,nint rp,nint client,nint options,out nint result);
    [DllImport(Dll)] static extern void WebAuthNFreeCredentialAttestation(nint p);
    [DllImport(Dll)] static extern void WebAuthNFreeAssertion(nint p);
    static void Check(int hr)
    {
        if(hr!=0)throw new InvalidDataException($"Windows WebAuthn 失敗 0x{hr:X8}（OS取消・機能・接続を確認。PIN再試行なし）");
    }
    internal static string Diagnose()
    {
        using var user=WindowsIdentity.GetCurrent();
        var admin=new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
        var version=WebAuthNGetApiVersionNumber();
        int hr=WebAuthNIsUserVerifyingPlatformAuthenticatorAvailable(out int available);
        var state=Detection.Scan();
        return $"{RuntimeInformation.OSDescription} / {RuntimeInformation.FrameworkDescription} x64\r\n権限  {(admin?"管理者":"標準")}    WebAuthn API v{version}\r\nWindows Hello 利用可  {available==1 && hr==0} (0x{hr:X8})\r\nUSB Titan 候補 {state.Titan} / FIDO HID {state.All}（PnP のみ）\r\n対応フラグ    {Probe.Status()}";
    }
    internal static void Preflight()
    {
        Require(IntPtr.Size==8 && WebAuthNGetApiVersionNumber()>=9,"Windows WebAuthn API v9 以上が必要です");
        Check(WebAuthNIsUserVerifyingPlatformAuthenticatorAvailable(out int available));
        Require(available==1,"Windows Hello が利用できません");
    }
    internal static string Rp(bool titan)=>"pqc-hardware-file-vault-"+(titan?"titan":"hello")+".localhost";
    static int I(nint p,int at)=>Marshal.ReadInt32(p,at);
    static nint P(nint p,int at)=>Marshal.ReadIntPtr(p,at);
    static void Put(nint p,int at,int value)=>Marshal.WriteInt32(p,at,value);
    static void Ptr(nint p,int at,nint value)=>Marshal.WriteIntPtr(p,at,value);
    static byte[] Take(nint p,int sizeAt,int ptrAt,int max)
    {
        int size=I(p,sizeAt); var ptr=P(p,ptrAt);
        Require(size>0 && size<=max && ptr!=0,"WebAuthn 出力の長さが不正です");
        var result=new byte[size];Marshal.Copy(ptr,result,0,size);return result;
    }
    internal static void Flags(byte[] auth,bool titan,bool registration)
    {
        Require(auth.Length>=(registration?55:37),"認証データ不足");
        Equal(auth.AsSpan(0,32),SHA256.HashData(Utf.GetBytes(Rp(titan))),"RP ID 不一致");
        Require((auth[32]&0x7F)==(registration?0x45:5),"UP/UV・バックアップ属性・AT が要件外です");
    }
    internal static byte[] Public(byte[] auth,byte[] id,bool titan)
    {
        Flags(auth,titan,true);
        Equal(auth.AsSpan(37,16),Convert.FromHexString(titan?"42B4FB4A286643B29BF76C6669C2E5D3":"9DDD1817AF5A4672A2B93E3DD95000A9"),"未対応 AAGUID。登録を中止しました");
        Require(ReadUInt16BigEndian(auth.AsSpan(53))==id.Length && auth.Length>=55+id.Length+77);
        Equal(auth.AsSpan(55,id.Length),id);
        // CTAP canonical COSE EC2 {1:2,3:-7,-1:1,-2:x,-3:y}
        var cose=auth.AsSpan(55+id.Length);
        Equal(cose[..10],Convert.FromHexString("A5010203262001215820"),"ES256 COSE 鍵が必要です");
        Equal(cose.Slice(42,3),Convert.FromHexString("225820"));
        byte[] xy=[..cose.Slice(10,32),..cose.Slice(45,32)];
        using var key=Verifier(xy);
        return xy;
    }
    static ECDsa Verifier(byte[] xy)=>ECDsa.Create(new ECParameters{
        Curve=ECCurve.NamedCurves.nistP256,Q=new ECPoint{X=xy[..32],Y=xy[32..]}});
    internal static void Verify(Device dev,bool titan,byte[] id,byte[] auth,byte[] json,byte[] sig)
    {
        Equal(dev.Id,id,"Credential ID 不一致");Flags(auth,titan,false);
        using var key=Verifier(dev.XY);
        Require(key.VerifyData((byte[])[..auth,..SHA256.HashData(json)],sig,HashAlgorithmName.SHA256,
            DSASignatureFormat.Rfc3279DerSequence),"WebAuthn アサーション署名が不正です");
    }
    static int Extension(nint p,string name)
    {
        int count=I(p,96); var table=P(p,104);
        Require(count is >=1 and <=32 && table!=0,"WebAuthn 拡張出力なし");
        for(int i=0;i<count;i++)
        {
            var entry=table+24*i;
            if(Marshal.PtrToStringUni(P(entry,0))!=name)continue;
            Require(I(entry,8)==4 && P(entry,16)!=0);
            return I(P(entry,16),0);
        }
        throw new InvalidDataException(name+" 出力なし");
    }

    public Device Create(bool titan,byte[] vault,CancellationToken ct)
        => (Device)Execute(titan,null,vault,ct);
    public Secret Get(bool titan,Device device,CancellationToken ct)
        => (Secret)Execute(titan,device,[],ct);
    object Execute(bool titan,Device? dev,byte[] vault,CancellationToken ct)
    {
        Preflight();
        if(titan)Detection.Wait(ct);
        bool create=dev==null;
        int transport=titan?1:16;
        using var a=new Arena();
        var rpName=Rp(titan); var rp=a.Text(rpName);
        var challenge=Convert.ToBase64String(RandomBytes(32)).TrimEnd('=').Replace('+','-').Replace('/','_');
        // Client data is produced locally, never supplied by the file or an external client.
        var json=JsonSerializer.SerializeToUtf8Bytes(new{type=create?"webauthn.create":"webauthn.get",challenge,origin="https://"+rpName,crossOrigin=false});
        var client=a.Block(24);Put(client,0,1);Put(client,4,json.Length);Ptr(client,8,a.Copy(json));Ptr(client,16,a.Text("SHA-256"));
        var opt=a.Block(200);
        Put(opt,0,9);Put(opt,4,120000);Put(opt,40,titan?2:1);
        var cancellation=a.Block(16);Check(WebAuthNGetCancellationId(cancellation));
        Ptr(opt,create?64:72,cancellation);
        Put(opt,create?136:144,1);Ptr(opt,create?144:152,a.Pointer(a.Text(titan?"security-key":"client-device")));
        var input=dev?.Input??RandomBytes(32);
        var salt=a.Block(32);Put(salt,0,32);Ptr(salt,8,a.Copy(input));
        var type=a.Text("public-key");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(125));
        using var cancel=timeout.Token.Register(()=>WebAuthNCancelCurrentOperation(cancellation));
        nint result=0;
        try
        {
            timeout.Token.ThrowIfCancellationRequested();
            if(create)
            {
                var entity=a.Block(32);Put(entity,0,1);Ptr(entity,8,rp);Ptr(entity,16,a.Text("PQC Hardware File Vault"));
                var user=a.Block(40);Put(user,0,1);Put(user,4,vault.Length);Ptr(user,8,a.Copy(vault));
                var label=a.Text("Vault "+Convert.ToHexString(vault));Ptr(user,16,label);Ptr(user,32,label);
                var alg=a.Block(24);Put(alg,0,1);Ptr(alg,8,type);Put(alg,16,-7);
                var algorithms=a.Block(16);Put(algorithms,0,1);Ptr(algorithms,8,alg);
                Put(opt,44,titan?0:1);Put(opt,48,1);Put(opt,52,3);Put(opt,96,1);
                var ext=a.Block(48);Put(opt,24,titan?2:1);Ptr(opt,32,ext);
                Ptr(ext,0,a.Text("hmac-secret"));Put(ext,8,4);Ptr(ext,16,a.Copy(BitConverter.GetBytes(1)));
                if(!titan)Ptr(opt,128,salt);
                else
                {
                    Ptr(ext,24,a.Text("credProtect"));Put(ext,32,8);Ptr(ext,40,a.Copy([3,0,0,0,1,0,0,0]));
                }
                int hr=WebAuthNAuthenticatorMakeCredential(window,entity,user,algorithms,client,opt,out result);
                timeout.Token.ThrowIfCancellationRequested();Check(hr);
                Require(result!=0 && I(result,0)==8,"登録応答バージョン非対応");
                Require(I(result,112)==transport && I(result,124)==(titan?0:1),"登録先・常駐属性が不正です");
                if(titan)Require(Extension(result,"credProtect")==3 && Extension(result,"hmac-secret")==1,"Titan 拡張要件未達");
                else Require(I(result,128)==1 || Extension(result,"hmac-secret")==1,"Hello PRF 未対応");
                if(I(result,160)!=0)Equal(Take(result,160,168,4096),json,"clientData 不一致");
                var id=Take(result,80,88,1024);
                return new Device(input,id,Public(Take(result,16,24,65536),id,titan));
            }
            var cred=a.Block(32);Put(cred,0,1);Put(cred,4,dev!.Id.Length);Ptr(cred,8,a.Copy(dev.Id));Ptr(cred,16,type);Put(cred,24,transport);
            var allow=a.Block(16);Put(allow,0,1);Ptr(allow,8,a.Pointer(cred));
            var salts=a.Block(24);Ptr(salts,0,salt);
            Put(opt,44,1);Ptr(opt,80,allow);Ptr(opt,104,salts); // flags=0: Windows applies WebAuthn PRF once
            int status=WebAuthNAuthenticatorGetAssertion(window,rp,client,opt,out result);
            timeout.Token.ThrowIfCancellationRequested();Check(status);
            Require(result!=0 && I(result,0)==6 && I(result,32)==1,"認証応答バージョン非対応");
            Require(I(result,120)==transport && Marshal.PtrToStringUni(P(result,48))=="public-key","認証器種別が一致しません");
            if(I(result,136)!=0)Equal(Take(result,136,144,4096),json,"clientData 不一致");
            Verify(dev,titan,Take(result,36,40,1024),Take(result,4,8,65536),json,Take(result,16,24,256));
            var output=P(result,112);
            Require(output!=0 && I(output,0)==32 && I(output,16)==0,"32 byte PRF 出力が得られません");
            return new Secret(Take(output,0,8,32));
        }
        finally
        {
            if(result!=0)
            {
                if(create)WebAuthNFreeCredentialAttestation(result);
                else WebAuthNFreeAssertion(result);
            }
        }
    }
}
