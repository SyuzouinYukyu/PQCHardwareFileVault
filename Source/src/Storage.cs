using Microsoft.Win32.SafeHandles;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;

sealed class Collision():IOException("出力先に同名の項目があります");

static class Storage
{
    internal static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ATRDD","PQC Hardware File Vault");
    internal static string Name(string name)
    {
        Require(name.Length is >=1 and <=255 && name.TrimEnd(' ','.')==name &&
            name.IndexOfAny(Path.GetInvalidFileNameChars())<0 && !name.Any(char.IsControl) &&
            !name.Any(c=>char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format) &&
            Utf.GetByteCount(name)<=1022 &&
            !Regex.IsMatch(name.Split('.')[0].TrimEnd(),@"^(CON|PRN|AUX|NUL|CLOCK\$|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant),
            "使用できないファイル名です");
        return name;
    }
    internal static DriveInfo Local(string path)
    {
        Require(path.Length>=3 && char.IsAsciiLetter(path[0]) && path[1]==':' && path[2]=='\\' &&
            path.Length<32000 && !path[2..].Contains(':') && !path.Contains('/') &&
            Path.GetFullPath(path)==path,"ローカルの絶対パスを指定してください");
        var drive=new DriveInfo(path[..3]);
        Require(drive.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.CDRom,"ネットワーク経由は非対応です");
        return drive;
    }
    internal static void Output(string dir,long size,bool kit=false)
    {
        var d=Local(dir);
        Require(d.DriveFormat=="NTFS" || kit && d.DriveFormat=="exFAT","出力はローカル NTFS（キットは exFAT も可）に限定されます");
        Require(d.AvailableFreeSpace>=checked(size+65536),"空き容量が不足しています");
        foreach(string env in new[]{"OneDrive","OneDriveCommercial","OneDriveConsumer","PUBLIC"})
            if(Environment.GetEnvironmentVariable(env) is string root && root.Length>2)
                Require(!(dir+"\\").StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase),"同期・共有領域は非対応です");
        Require(!dir.Split('\\').Any(x=>x.StartsWith("OneDrive",StringComparison.OrdinalIgnoreCase) ||
            x.Equals("Dropbox",StringComparison.OrdinalIgnoreCase) || x.Equals("Google Drive",StringComparison.OrdinalIgnoreCase)),
            "同期フォルダは非対応です");
        Require(!(dir+"\\").StartsWith(Path.GetTempPath(),StringComparison.OrdinalIgnoreCase),"一時フォルダは出力先にできません");
        Require(CfGetSyncRootInfoByPath(dir,0,new byte[256],256,out _)<0,"同期領域は非対応です");
    }
    [DllImport("cldapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int CfGetSyncRootInfoByPath(string path,int info,byte[] buffer,int len,out int used);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    internal static extern SafeFileHandle CreateFileW(string path,uint access,uint share,nint security,uint mode,uint flags,nint template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint code,nint p,int n,byte[] data,int size,out int used,nint overlapped);
    internal static int Disk(string path)
    {
        Local(path);
        using var h=CreateFileW(@"\\.\"+path[..2],0,7,0,3,0,0);
        byte[] b=new byte[1024];
        Require(!h.IsInvalid && DeviceIoControl(h,0x560000,0,0,b,b.Length,out int len,0) && len>=32 && ReadInt32LittleEndian(b)==1,
            "物理ディスクを特定できません。単一ディスクのローカル媒体を使用してください");
        return ReadInt32LittleEndian(b.AsSpan(8));
    }
    internal static FileStream Read(string path)
    {
        Local(path); Name(Path.GetFileName(path));
        using var pins=new Pins(Path.GetDirectoryName(path)!);
        var handle=CreateFileW(@"\\?\"+path,0x80000000,1,0,3,0x08200000,0);
        if(handle.IsInvalid){var code=Marshal.GetLastWin32Error();handle.Dispose();throw new IOException("入力を開けません",unchecked((int)0x80070000)|code);}
        try
        {
            Require((File.GetAttributes(handle)&(FileAttributes.ReparsePoint|FileAttributes.Directory|FileAttributes.Device))==0,"リンクやフォルダは対象外です");
            return new FileStream(handle,FileAccess.Read,4096,false);
        }
        catch { handle.Dispose();throw; }
    }
    internal static byte[] Load(string path,int size)
    {
        using var s=Read(path);
        Require(s.Length==size,"ファイル長が不正です");
        var data=new byte[size];
        try { s.ReadExactly(data);return data; } catch { ZeroMemory(data);throw; }
    }
    internal static DirectorySecurity Private()
    {
        using var user=WindowsIdentity.GetCurrent();
        var sid=user.User!;
        var acl=new DirectorySecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
        return acl;
    }
    internal static void EnsurePrivate(string dir)
    {
        Local(dir);
        var folder=new DirectoryInfo(dir);
        if(!folder.Exists)
        {
            var parent=folder.Parent!;
            if(!parent.Exists)parent.Create(Private());
            using var before=new Pins(parent.FullName);
            folder.Create(Private());
        }
        using var guard=new Pins(dir);
        var acl=folder.GetAccessControl();
        using var user=WindowsIdentity.GetCurrent();
        Require(acl.AreAccessRulesProtected && acl.GetAccessRules(true,true,typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().All(x=>x.IdentityReference.Equals(user.User)),"専用フォルダのアクセス制御を確認してください");
    }
    internal static void NewFile(string path,byte[] data)
    {
        using var s=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough);
        s.Write(data);s.Flush(true);
    }
    internal static string Pending(string path)
    {
        string id=Path.GetFileNameWithoutExtension(path);
        if(!Guid.TryParseExact(id,"N",out _))return "不明";
        using var s=Read(path);
        if(s.Length is <=0 or >96000)return "不明";
        byte[] data=new byte[(int)s.Length];s.ReadExactly(data);
        string dir=Utf.GetString(data);
        Local(dir);
        return Path.GetFileName(dir)==".pqhv-"+id && !dir.Any(char.IsControl)?dir:"不明";
    }
    internal static string ProfilePath(string id)
    {
        Require(Regex.IsMatch(id,@"\A[A-F0-9]{32}\z"));
        return Path.Combine(Home,id+".profile");
    }
    internal static Profile Get(string id)
    {
        EnsurePrivate(Home);
        var p=new Profile(Load(ProfilePath(id),Profile.Size));
        Equal(p.Id,Convert.FromHexString(id));
        return p;
    }
    internal static string Setup(string recovery,IHardware hw,CancellationToken token,Action<string> report)
    {
        Require(Path.GetExtension(recovery).Equals(".pqhv-recovery",StringComparison.OrdinalIgnoreCase));
        Local(recovery); Name(Path.GetFileName(recovery));
        var dir=Path.GetDirectoryName(recovery)!;
        EnsurePrivate(Home);
        using var homePins=new Pins(Home);
        using var kitPins=new Pins(dir);
        Output(Home,Profile.Size); Output(dir,Kit.Size,true);
        if(Path.Exists(recovery)) throw new Collision();
        int disk=Disk(dir);
        Require(Disk(Home)!=disk,"回復キットには別の物理ディスクが必要です");
        foreach(string folder in new[]{dir,Home})
        {
            using var probe=new FileStream(Path.Combine(folder,Guid.NewGuid().ToString("N")+".probe"),FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);
        }
        var (profile,kit)=Profile.Enroll(hw,token,report);
        using(kit)
        {
            token.ThrowIfCancellationRequested();
            report("回復キットの保存・読み戻し");
            Require(Disk(dir)==disk);
            NewFile(recovery,kit.Raw);
            using var check=new Kit(Load(recovery,Kit.Size));
            using var keys=profile.Recover(check);
            token.ThrowIfCancellationRequested();
            string id=Convert.ToHexString(profile.Id), path=ProfilePath(id);
            report("プロファイルの保存・検証");
            using var stage=new Stage(path,Profile.Size,Home);
            stage.Stream.Write(profile.Raw);
            stage.Stream.Flush(true); stage.Stream.Position=0;
            var read=new byte[Profile.Size]; stage.Stream.ReadExactly(read);
            profile.Trust.Check(new Profile(read));
            stage.Commit(token);
            profile.Trust.Check(Get(id));
            return id;
        }
    }
}

// Hold every parent without FILE_SHARE_DELETE until the open or rename is complete.
sealed class Pins:IDisposable
{
    readonly List<SafeFileHandle> handles=[];
    internal Pins(string dir)
    {
        Storage.Local(dir);
        try
        {
            string here=dir[..3];
            foreach(string part in dir[3..].TrimEnd('\\').Split('\\',StringSplitOptions.RemoveEmptyEntries))
            {
                here=Path.Combine(here,Storage.Name(part));
                var handle=Storage.CreateFileW(@"\\?\"+here,0,3,0,3,0x02200000,0);
                handles.Add(handle);
                Require(!handle.IsInvalid && (File.GetAttributes(here)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==FileAttributes.Directory,
                    "フォルダを固定できません。リンク、権限、接続を確認してください");
            }
        }
        catch {Dispose();throw;}
    }
    public void Dispose(){foreach(var handle in handles)handle.Dispose();}
}

sealed class Stage:IDisposable
{
    readonly string target,folder,part,notice;
    readonly Pins pins;
    readonly Pins? stagingPins;
    readonly long expected;
    internal readonly FileStream Stream;
    bool complete,ownsPart,ownsFolder,ownsNotice;
    internal Stage(string path,long size,string home)
    {
        var dir=Path.GetDirectoryName(path)!;
        Storage.Name(Path.GetFileName(path)); Storage.Local(path);
        pins=new Pins(dir); expected=size; target=path;
        var id=Guid.NewGuid().ToString("N");
        folder=Path.Combine(dir,".pqhv-"+id); part=Path.Combine(folder,"data.partial");
        notice=Path.Combine(home,id+".pending");
        try
        {
            Storage.Output(dir,size);
            if(Path.Exists(path))throw new Collision();
            Storage.EnsurePrivate(home);
            Storage.NewFile(notice,Utf.GetBytes(folder)); ownsNotice=true;
            Require(!Path.Exists(folder));
            Storage.EnsurePrivate(folder); ownsFolder=true;
            stagingPins=new Pins(folder);
            Stream=new FileStream(part,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.SequentialScan);
            ownsPart=true;
        }
        catch { Dispose(); throw; }
    }
    internal void Commit(CancellationToken token)
    {
        Require(Stream.Length==expected);
        Stream.Flush(true);Stream.Dispose();
        token.ThrowIfCancellationRequested();
        if(Path.Exists(target))throw new Collision();
        File.Move(part,target,false);
        complete=true;
    }
    public void Dispose()
    {
        try
        {
            Stream?.Dispose();
            if(!complete && ownsPart) File.Delete(part);
            stagingPins?.Dispose();
            if(ownsFolder) Directory.Delete(folder,false);
            if(ownsNotice) File.Delete(notice);
        }
        catch(IOException){} catch(UnauthorizedAccessException){}
        finally { stagingPins?.Dispose(); pins.Dispose(); }
    }
}


