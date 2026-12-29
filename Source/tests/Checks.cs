using System.Diagnostics;
using System.Security.Cryptography;
using System.Reflection;
using static Bytes;

static partial class Tests
{
    static void Files()
    {
        string home=Path.Combine(root,"private");
        string src=Path.Combine(root,"日本語🙂.bin"), second=Path.Combine(root,"空.dat");
        var original=RandomBytes(Container.Chunk+79); File.WriteAllBytes(src,original); File.WriteAllBytes(second,[]);
        Test("local NTFS and disk extents",()=>{Storage.Output(root,1);Console.WriteLine("disk "+Storage.Disk(root));});
        Test("new only; concurrent input; original unchanged",()=>{
            Refuse(()=>Storage.NewFile(src,[1]));
            using(var locked=new FileStream(src,FileMode.Open,FileAccess.Read,FileShare.None))
                Refuse(()=>Storage.Read(src).Dispose());
            Equal(original,File.ReadAllBytes(src));
        });
        Test("path validation including ADS, DOS names, Unicode",()=>{
            foreach(string name in new[]{"CON","Nul.txt","COM¹.X","LPT2","a:foo","..",Path.Combine(Path.GetPathRoot(root)!,"abs"),"../test","name.","name ","\tfoo","\uD800","\u202Efoo",new string('a',256)})
                Refuse(()=>Storage.Name(name));
            Refuse(()=>Storage.Local(new string((char)92,2)+Path.Combine("example.invalid","share")));Refuse(()=>Storage.Local(root+@"\..\a"));
            Refuse(()=>Storage.Output(Dir("OneDrive"),0));
        });
        Test("insufficient space precheck",()=>Refuse(()=>Storage.Output(root,Storage.Local(root).AvailableFreeSpace+65536)));
        Test("NTFS symlink rejection",()=>{
            string alias=Path.Combine(root,"test.link");
            try{File.CreateSymbolicLink(alias,src);}catch(IOException e) when((e.HResult&65535)==1314){throw new NotSupportedException("symlink privilege");}
            Refuse(()=>Storage.Read(alias).Dispose());
            File.Delete(alias);
        });
        Test("NTFS junction and hardlink rejection",()=>{
            string folder=Dir("links");
            string junction=Path.Combine(root,"alias"),hard=Path.Combine(root,"hard");
            var start=new ProcessStartInfo("powershell.exe"){UseShellExecute=false,CreateNoWindow=true};
            start.ArgumentList.Add("-NoProfile");start.ArgumentList.Add("-Command");
            start.ArgumentList.Add("$ErrorActionPreference='Stop'; New-Item -ItemType Junction -Path $env:PQTEST_J -Target $env:PQTEST_D | Out-Null; New-Item -ItemType HardLink -Path $env:PQTEST_H -Target $env:PQTEST_F | Out-Null");
            start.Environment["PQTEST_J"]=junction;start.Environment["PQTEST_D"]=folder;
            start.Environment["PQTEST_H"]=hard;start.Environment["PQTEST_F"]=src;
            using var process=Process.Start(start)!;process.WaitForExit();Require(process.ExitCode==0);
            try
            {
                Refuse(()=>new Pins(junction).Dispose());
                Refuse(()=>new Stage(hard,1,home).Dispose());
                Equal(original,File.ReadAllBytes(src));
            }
            finally{Directory.Delete(junction,false);File.Delete(hard);}
        });
        Test("process interruption leaves only marked private staging",()=>{
            var psi=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
            psi.ArgumentList.Add("--abrupt");psi.ArgumentList.Add(root);
            using var child=Process.Start(psi)!;child.WaitForExit();Require(child.ExitCode==73);
            var notice=Directory.GetFiles(home,"*.pending").Single();
            var residual=Storage.Pending(notice);
            Require(!File.Exists(Path.Combine(root,"abrupt.bin")) && Path.GetDirectoryName(residual)==root &&
                File.Exists(Path.Combine(residual,"data.partial")));
            File.Delete(Path.Combine(residual,"data.partial"));Directory.Delete(residual);File.Delete(notice);
        });
        Test("cancelled stage; no partial publication",()=>{
            string target=Path.Combine(root,"cancel.tmp");
            using(var s=new Stage(target,2,home))
            {
                s.Stream.Write([1,2]);Require(!File.Exists(target) && Directory.GetFiles(home,"*.pending").Length==1);
                Refuse(()=>s.Commit(new CancellationToken(true)));
            }
            Require(!File.Exists(target) && Directory.GetFiles(home,"*.pending").Length==0);
        });
        Test("late collision and read only",()=>{
            string target=Path.Combine(root,"late");
            using(var s=new Stage(target,1,home))
            {
                s.Stream.WriteByte(1);
                File.WriteAllBytes(target,[2]);
                using var locked=File.Open(target,FileMode.Open,FileAccess.Read,FileShare.None);
                Refuse(()=>s.Commit(default));
            }
            File.SetAttributes(target,FileAttributes.ReadOnly);
            Refuse(()=>new Stage(target,1,home).Dispose());
            File.SetAttributes(target,FileAttributes.Normal);
            Equal(File.ReadAllBytes(target),[2]);
        });
        Test("two files; once per batch; fresh auth; decrypt; recovery; collisions",()=>{
            int calls=hw.Calls;
            void Monitor(Update u){if(u.Result!="")Console.WriteLine(u.Result+" "+u.Stage);}
            var a=Run([Item(src),Item(second)],"sealed",Mode.Encrypt,default,Monitor);
            Require(a.Ok==2 && hw.Calls==calls+2);
            var encrypted=Directory.GetFiles(Dir("sealed")).Select(Item).ToArray();
            var digests=encrypted.Select(x=>SHA512.HashData(File.ReadAllBytes(x.Path))).ToArray();
            var b=Run(encrypted,"restored",Mode.Decrypt,default,Monitor);
            Require(b.Ok==2 && hw.Calls==calls+4);
            Require(Run(encrypted,"restored",Mode.Recovery).Skip==2);
            Require(Run(encrypted,"recovered",Mode.Recovery).Ok==2 && hw.Calls==calls+4);
            foreach(string folder in new[]{"restored","recovered"})
                Equal(File.ReadAllBytes(Path.Combine(Dir(folder),Path.GetFileName(src))),original);
            for(int i=0;i<2;i++)Equal(digests[i],SHA512.HashData(File.ReadAllBytes(encrypted[i].Path)));
            Equal(original,File.ReadAllBytes(src));
        });
        Test("failed authentication stops batch without retry",()=>{
            var fake=new Fake();
            var x=Batch.Run([Item(src),Item(second)],Dir("fail"),Mode.Encrypt,profile,null,fake,home,default,_=>{});
            Require(x.Bad==1 && x.Cancel==1 && fake.Calls==2 && !Directory.EnumerateFileSystemEntries(Dir("fail")).Any());
        });
        Test("cancel in decrypt after first block; no orphan",()=>{
            var cipher=Directory.GetFiles(Dir("sealed")).Select(Item).MaxBy(x=>x.Length)!;
            using var c=new CancellationTokenSource();
            var r=Run([cipher],"cancel",Mode.Recovery,c.Token,x=>{if(x.Stage=="復号")c.Cancel();});
            Require(r.Cancel==1 && !Directory.EnumerateFileSystemEntries(Dir("cancel")).Any());
        });
        Test("same input and output name rejected",()=>{
            var path=Path.Combine(Dir("same"),"source.pqhv");
            var data=Seal([1],"source.pqhv");File.WriteAllBytes(path,data);
            Require(Run([Item(path)],"same",Mode.Decrypt).Bad==1);Equal(data,File.ReadAllBytes(path));
        });
        Test("separate-process recovery from container and kit alone",()=>{
            var fixture=Dir("independent");
            Storage.NewFile(Path.Combine(fixture,"data.pqhv"),Seal([9,8,7]));
            Storage.NewFile(Path.Combine(fixture,"kit.pqhv-recovery"),kit.Raw);
            var psi=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
            psi.ArgumentList.Add("--independent");psi.ArgumentList.Add(root);
            using var child=Process.Start(psi)!;child.WaitForExit();Require(child.ExitCode==0);
        });
        Test("profile and kit disk round trip; independent recovery",()=>{
            Storage.EnsurePrivate(home);
            var pp=Path.Combine(home,"local.profile");var kp=Path.Combine(home,"test.pqhv-recovery");
            Storage.NewFile(pp,profile.Raw);Storage.NewFile(kp,kit.Raw);
            var check=new Profile(Storage.Load(pp,Profile.Size));profile.Trust.Check(check);
            using var reloaded=new Kit(Storage.Load(kp,Kit.Size));
            using var session=check.Recover(reloaded);Require(session.Signing==null);
            Refuse(()=>Storage.NewFile(kp,[]));
        });
    }
    static void Preferences()
    {
        Test("INI create, save, relocate, CWD, nonsecret allowlist",()=>{
            string file=Path.Combine(root,"prefs.ini");
            Require(Settings.Load(file,out var warning)==new Settings() && warning=="" && File.Exists(file));
            var set=new Settings(15,950,690,1,2,root,Convert.ToHexString(profile.Id));set.Save(file);
            var relocated=Path.Combine(Dir("portable"),"prefs.ini");File.Copy(file,relocated);
            Require(Settings.Load(relocated,out warning)==set && warning=="");
            Require(Settings.Location==Path.Combine(AppContext.BaseDirectory,"PQC_Hardware_File_Vault.ini"));
            Require(File.ReadAllLines(relocated).Select(x=>x.Split('=')[0]).SequenceEqual(new[]{"[Appearance]","FontSize","[Window]","Width","Height","Left","Top","Output","Vault"}));
        });
        Test("INI malformed, read only and lock",()=>{
            var f=Path.Combine(root,"broken.ini");
            File.WriteAllText(f,"[Window]\r\nFont=999");Require(Settings.Load(f,out var error)==new Settings(17) && error!="");
            new Settings().Save(f);File.SetAttributes(f,FileAttributes.ReadOnly);Refuse(()=>new Settings(15).Save(f));
            File.SetAttributes(f,FileAttributes.Normal);
            using var locked=File.Open(f,FileMode.Open,FileAccess.Read,FileShare.None);Refuse(()=>new Settings(12).Save(f));
        });
        Test("font bounds, legacy merge and unknown settings",()=>{
            string path=Path.Combine(root,"font.ini");
            foreach(var (input,expected) in new[]{("",10),("invalid",10),("-5",9),("0",9),("9",9),("12",12),("17",17),("18",17),("9999999999999999",17)})
            {
                File.WriteAllText(path,$"[Appearance]\nFontSize={input}\n[Window]\nWidth=912\n[Custom]\n;retain\nKey=A=B\n");
                var s=Settings.Load(path,out _);Require(s.Points==expected && s.Width==912);
                s.Save(path, fontOnly:true);var text=File.ReadAllText(path);
                Require(text.Contains(";retain") && text.Contains("Key=A=B") && text.Contains("Width=912"));
            }
            File.WriteAllText(path,"[Window]\nWidth=1000\n");Require(Settings.Load(path,out _).Points==10);
            File.WriteAllText(path,"[Window]\nFont=13\nWidth=1000\n[User]\nExtra=keep\n");
            var legacy=Settings.Load(path,out _);Require(legacy.Points==13);
            legacy.Save(path);Require(File.ReadAllText(path).Contains("Extra=keep") && Settings.Load(path,out _)==legacy);
            Parallel.For(0,24,i=>new Settings(9+i%9).Save(path,fontOnly:true));
            var last=Settings.Load(path,out var warning);Require(warning=="" && last.Width==1000 && File.ReadAllText(path).Contains("Extra=keep"));
        });
        Test("embedded icon sizes and RGBA",()=>{
            using var stream=typeof(Profile).Assembly.GetManifestResourceStream("Vault.ico")!;
            using var r=new BinaryReader(stream);Require(r.ReadInt32()==65536 && r.ReadInt16()==10);
            foreach(int size in new[]{16,20,24,32,40,48,64,96,128,256})
            {
                Require(r.ReadInt32()==(size%256)*257 && r.ReadInt16()==1 && r.ReadInt16()==32);
                int len=r.ReadInt32(),offset=r.ReadInt32();var back=stream.Position;stream.Position=offset;
                var bytes=r.ReadBytes(len);Require(bytes[24]==8 && bytes[25]==6);
                using var bmp=new Bitmap(new MemoryStream(bytes));
                Require(bmp.Width==size && bmp.Height==size && bmp.GetPixel(0,0).A==0 && bmp.GetPixel(size/2,size/2).A==255);
                stream.Position=back;
            }
        });
        Test("test double absent from product",()=>Require(!typeof(Profile).Assembly.GetTypes().Any(t=>t!=typeof(WebAuthn) && t!=typeof(IHardware) && typeof(IHardware).IsAssignableFrom(t))));
    }
    static void Gui()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        var file=Path.Combine(root,"test.ini");
        using var f=new MainWindow(file){ShowInTaskbar=false,Opacity=0};
        f.Show();Application.DoEvents();
        string path=Path.Combine(root,"gui.dat");File.WriteAllBytes(path,[1,2]);
        var drop=new DataObject();drop.SetData(DataFormats.FileDrop,new string[]{path,path});
        var drag=new DragEventArgs(drop,0,1,1,DragDropEffects.Copy,DragDropEffects.None);
        typeof(Control).GetMethod("OnDragEnter",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(f,[drag]);
        Require(drag.Effect==DragDropEffects.Copy);
        typeof(Control).GetMethod("OnDragDrop",BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(f,[drag]);
        Require(f.Jobs().Length==1);
        f.ShowUpdate(new Update(path,"完了",2,2,0,1,1,0,0,0,2,TimeSpan.FromSeconds(1),"成功"),2);
        Require(!f.LogText(false).Contains(path) && f.LogText(true).Contains("成功"));
        for(int n=0;n<8;n++)
        {
            f.Navigate(n);Application.DoEvents();
            Require(f.Icon!=null);
            Require(f.Text=="PQC Hardware File Vault v1.0.1");
            using var bmp=new Bitmap(f.Width,f.Height);
            f.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
            bmp.Save(Path.Combine(root,$"page{n}.png"));
        }
        f.Navigate(5);
        var points=(NumericUpDown)typeof(MainWindow).GetField("points",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(f)!;
        points.Value=17;f.Size=f.MinimumSize;f.Navigate(0);Application.DoEvents();
        f.ShowUpdate(new Update(path,"復号",1,2,0,1,0,0,0,0,0,TimeSpan.FromSeconds(2)),2);Application.DoEvents();using var shot=new Bitmap(f.Width,f.Height);
        f.DrawToBitmap(shot,new Rectangle(Point.Empty,shot.Size));shot.Save(Path.Combine(root,"small.png"));
        f.Close();Require(Settings.Load(file,out _).Points==17);
    }
}




