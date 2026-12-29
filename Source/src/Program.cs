using Microsoft.Win32;
using System.Reflection;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var mutex=new Mutex(true,@"Local\ATRDD.PQHV.1",out bool first);
        if(!first){MessageBox.Show("既に起動しています。","PQC Hardware File Vault");return;}
        Application.ThreadException+=(_,e)=>MessageBox.Show(Errors.Describe(e.Exception),"PQC Hardware File Vault");
        using var form=new MainWindow();
        Application.Run(form);
    }
}

sealed partial class MainWindow:Form
{
    const string Title="PQC Hardware File Vault v1.0.1";
    const string Division="Advanced Technology Research & Development Division（ATRDD）";
    static readonly string[] Names=["暗号化","通常復号","緊急回復","Vault 管理","診断","設定","ログ","About"];
    static readonly Color Navy=Color.FromArgb(10,29,56), Blue=Color.FromArgb(13,87,160);
    readonly TableLayoutPanel root=Grid(), body=Grid();
    readonly FlowLayoutPanel nav=Flow();
    readonly Button[] tabs=new Button[8];
    readonly ListView list=new(){View=View.Details,FullRowSelect=true,HideSelection=false,Dock=DockStyle.Fill,BorderStyle=BorderStyle.FixedSingle};
    readonly Label summary=LabelOf(""), status=LabelOf("待機中"),stats=LabelOf("");
    readonly TextBox directory=new(){ReadOnly=true,Width=410};
    readonly TextBox diagnostic=Memo(), log=Memo();
    readonly ComboBox vaults=new(){Width=410,DropDownStyle=ComboBoxStyle.DropDownList};
    readonly CheckBox detail=new(){Text="ファイルパスを含めてコピー・保存する",AutoSize=true};
    readonly PointPicker points=new(){Minimum=Settings.Min,Maximum=Settings.Max,Width=85,ReadOnly=true};
    readonly Button stop=ButtonOf("キャンセル");
    readonly ProgressBar bar=new(){Maximum=1000,Dock=DockStyle.Top,Height=9};
    readonly List<(string Line,string File)> logs=[];
    readonly Settings initial;
    readonly string ini;
    CancellationTokenSource? operation;
    bool closing;
    int page;
    internal static TableLayoutPanel Grid()=>new(){ColumnCount=1,Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(12)};
    static FlowLayoutPanel Flow()=>new(){AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,WrapContents=true};
    static Label LabelOf(string text)=>new(){AutoSize=true,Text=text,Padding=new Padding(3,5,3,5),UseMnemonic=false};
    static TextBox Memo()=>new(){Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false,Dock=DockStyle.Fill,BackColor=Color.White,BorderStyle=BorderStyle.FixedSingle};
    static Button ButtonOf(string text,Action? action=null,bool primary=false)
    {
        var b=new Button{Text=text,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,FlatStyle=FlatStyle.Flat,
            Padding=new Padding(9,4,9,4),BackColor=primary?Blue:Color.FromArgb(230,239,249),ForeColor=primary?Color.White:Navy};
        b.FlatAppearance.BorderSize=0;
        if(action!=null)b.Click+=(_,_)=>action();
        return b;
    }
    static FlowLayoutPanel Row(params Control[] items){var p=Flow();p.Controls.AddRange(items);return p;}
    static void Add(TableLayoutPanel grid,Control c,bool fill=false)
    {
        int row=grid.RowStyles.Count;
        grid.RowCount=row+1;
        grid.RowStyles.Add(fill?new RowStyle(SizeType.Percent,100):new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(c,0,row);
    }
    internal MainWindow(string? settingsFile=null)
    {
        ini=settingsFile??Settings.Location;
        initial=Settings.Load(ini,out string warning);
        Text=Title;ForeColor=Navy;BackColor=Color.White;AutoScaleMode=AutoScaleMode.Dpi;
        using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Vault.ico")!;
        Icon=new Icon(stream,64,64);
        MinimumSize=new Size(800,630); Size=new Size(initial.Width,initial.Height);
        var pos=new Rectangle(initial.X,initial.Y,Width,Height);
        if(Screen.AllScreens.Any(s=>s.WorkingArea.Contains(new Rectangle(pos.X,pos.Y,150,60))))
        {StartPosition=FormStartPosition.Manual;Location=pos.Location;}
        else StartPosition=FormStartPosition.CenterScreen;
        points.Value=initial.Points;
        directory.Text=initial.Output;
        list.Columns.Add("ファイル名",305);list.Columns.Add("サイズ (Bytes)",155,HorizontalAlignment.Right);list.Columns.Add("フォルダ",500);
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        Controls.Add(canvas);canvas.Controls.Add(root);
        brand.ForeColor=Color.White;badge.Image=Icon.ToBitmap();
        var header=Row(badge,brand);
        header.BackColor=Navy;header.Padding=new Padding(10,6,10,6);
        Add(root,header);
        for(int i=0;i<Names.Length;i++)
        {
            int target=i;
            tabs[i]=ButtonOf(Names[i],()=>Navigate(target));
            nav.Controls.Add(tabs[i]);
        }
        Add(root,nav);
        
        Add(root,body,true);
        Add(root,bar);stop.Enabled=false;stop.Click+=(_,_)=>operation?.Cancel();
        Add(root,Row(stop,status));Add(root,stats);
        WireAppearance();
        try{RefreshVaults(initial.Vault);}catch(Exception e){warning+=" "+Errors.Describe(e);}
        Navigate(0);
        AllowDrop=true;
        DragEnter+=(_,e)=>e.Effect=operation==null && e.Data?.GetDataPresent(DataFormats.FileDrop)==true?DragDropEffects.Copy:DragDropEffects.None;
        DragDrop+=(_,e)=>{if(operation==null && e.Data?.GetData(DataFormats.FileDrop) is string[] files)Include(files);};
        Shown+=(_,_)=>{
            try
            {
                if(Directory.Exists(Storage.Home))
                {
                    Storage.EnsurePrivate(Storage.Home);
                    var pending=Directory.GetFiles(Storage.Home,"*.pending");
                    if(pending.Length>0)
                    {
                        var paths=pending.Take(5).Select(Storage.Pending);
                        warning+=$"\r\n未完了記録 {pending.Length} 件。平文残存の可能性があります。手動確認してください。\r\n"+string.Join("\r\n",paths);
                    }
                }
            }catch(Exception e){warning+=" 残存確認失敗 "+Errors.Describe(e);}
            if(warning!="")Notice(warning);
        };
        FormClosing+=(_,e)=>{
            if(operation!=null){closing=true;operation.Cancel();e.Cancel=true;return;}
            SaveSettings();
        };
        SystemEvents.SessionSwitch+=Lock;
        FormClosed+=(_,_)=>SystemEvents.SessionSwitch-=Lock;
    }
    void Lock(object sender,SessionSwitchEventArgs e)
    {
        if(e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.SessionLogoff)
        {try{operation?.Cancel();}catch(ObjectDisposedException){}}
    }
    void RefreshVaults(string select)
    {
        vaults.Items.Clear();
        if(!Directory.Exists(Storage.Home))return;
        Storage.EnsurePrivate(Storage.Home);
        foreach(string path in Directory.GetFiles(Storage.Home,"*.profile"))
        {
            string id=Path.GetFileNameWithoutExtension(path);
            if(id.Length==32 && id.All(char.IsAsciiHexDigit))vaults.Items.Add(id);
        }
        if(vaults.Items.Contains(select))vaults.SelectedItem=select;
    }
    internal void Navigate(int index)
    {
        if(operation!=null)return;
        status.Text="待機中";stats.Text="";bar.Value=0;
        page=index;
        body.SuspendLayout();
        // Detach reusable controls before disposing transient rows.
        foreach(Control c in new Control[]{summary,list,directory,vaults,diagnostic,log,detail,points})c.Parent=null;
        while(body.Controls.Count!=0)body.Controls[0].Dispose();
        canvas.AutoScrollPosition=Point.Empty;
        body.RowStyles.Clear();body.RowCount=0;body.AutoScrollPosition=Point.Empty;
        for(int n=0;n<tabs.Length;n++)
        {
            tabs[n].BackColor=index==n?Blue:Color.FromArgb(230,239,249);
            tabs[n].ForeColor=index==n?Color.White:Navy;
        }
        void TextRow(string text)
        {
            var label=LabelOf(text);label.Dock=DockStyle.Top;
            Add(body,label);
        }
        if(index<3)
        {
            if(index==2)TextRow("緊急回復専用  /  署名は作成できません。開始後に別媒体の回復キットを選択します。");
            else Add(body,Row(LabelOf("Vault"),vaults,ButtonOf("管理",()=>Navigate(3)),LabelOf("Windows Hello ＋ Titan  /  指紋限定は保証されません")));
            Add(body,Row(ButtonOf("ファイル追加",Choose),ButtonOf("選択を除外",()=>{foreach(ListViewItem x in list.SelectedItems)x.Remove();Totals();}),
                ButtonOf("クリア",()=>{list.Items.Clear();Totals();}),summary));

            Add(body,list,true);
            Add(body,Row(ButtonOf("出力先…",Folder),directory,ButtonOf(Names[index]+"を開始",StartBatch,true)));
            TextRow("ローカル NTFS 専用  /  同名はスキップ。同期・公開領域は使用不可。原本と回復キットは別媒体で保管。");
            Totals();
        }
        else if(index==3)
        {
            TextRow("Vault 管理   /   登録済みの Vault ID を選択してください");
            Add(body,Row(vaults,ButtonOf("公開鍵を確認",()=>{try{var p=Storage.Get(vaults.Text);Notice("ML-DSA-87 公開鍵 SHA-256\r\n"+Convert.ToHexString(p.Trust.SigningHash));}catch(Exception e){Notice(Errors.Describe(e));}})));
            TextRow("新規作成にはローカル Windows Hello と Google Titan v2（USB）が必要です。\r\nWindows Hello の指紋・顔・PIN は区別できません。Titan の PIN は OS 画面でのみ入力してください。\r\n回復キットには別の物理ストレージが必要です。再発行や再登録はできません。");
            Add(body,Row(ButtonOf("Vault 新規作成",Setup,true)));
        }
        else if(index==4)
        {
            Add(body,Row(ButtonOf("読み取り専用診断",()=>Diagnose(false)),ButtonOf(".NET 暗号実演算",()=>Diagnose(true),true)));
            TextRow("登録・実認証は行いません。対応フラグだけでは動作を保証できません。");
            Add(body,diagnostic,true);
        }
        else if(index==5)
        {
            Add(body,Row(LabelOf("文字サイズ（9〜17 pt）"),points,ButtonOf("設定を保存",()=>SaveSettings(),true)));
            TextRow("Ctrl ＋ プラス / マイナス（テンキー対応）\r\n文字サイズは約300 ms後に自動保存。終了時にウィンドウ位置・サイズ・文字サイズ・出力先・Vault ID を保存します。\r\nVault と回復キットは設定に含まれません。");
            TextRow(ini);
        }
        else if(index==6)
        {
            Add(body,Row(ButtonOf("コピー",()=>{try{Clipboard.SetText(LogText(false));}catch{Notice("コピーできません");}}),
                ButtonOf("TXT 保存",()=>SaveLog(false)),ButtonOf("CSV 保存",()=>SaveLog(true)),detail));
            Add(body,log,true);
        }
        else
        {
            TextRow(Title+"\r\nHardware-backed Post-Quantum File Encryption & Decryption\r\n\r\nIntellect Archives\r\n"+Division);
            TextRow("ML-KEM-1024   /   ML-DSA-87   /   AES-256-GCM   /   HKDF-SHA-512\r\n\r\n重要データの唯一の保管先にしないでください。\r\n実行中のメモリや復号後のファイルは保護対象外です。");
        }
        body.ResumeLayout(true);MeasureControls();
    }
    internal void Include(string[] paths)
    {
        if(operation!=null)return;
        if(page>2)Navigate(0);
        var seen=Jobs().Select(x=>x.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int rejected=0;
        list.BeginUpdate();
        try
        {
            foreach(string path in paths)
            {
                if(!seen.Add(path))continue;
                try
                {
                    Storage.Local(path);
                    string name=Storage.Name(Path.GetFileName(path));
                    Require(!name.EndsWith(".pqhv-recovery",StringComparison.OrdinalIgnoreCase));
                    using var f=Storage.Read(path);
                    var job=new Input(path,f.Length);
                    list.Items.Add(new ListViewItem([name,$"{job.Length:N0}",Path.GetDirectoryName(path)!]){Tag=job});
                }
                catch{rejected++;}
            }
        }
        finally{list.EndUpdate();Totals();}
        if(rejected>0)Notice($"対象外または読込不可   {rejected} 件");
    }
    internal Input[] Jobs()=>list.Items.Cast<ListViewItem>().Select(x=>(Input)x.Tag!).ToArray();
    void Totals(){var items=Jobs();summary.Text=$"{items.Length} 件   {items.Sum(x=>(decimal)x.Length):N0} Bytes  /  ドロップ可";}
    void Choose()
    {
        using var dlg=new OpenFileDialog{Multiselect=true,AddToRecent=false,RestoreDirectory=true,Filter=page==0?"ファイル|*.*":"PQHV|*.pqhv|すべて|*.*"};
        if(dlg.ShowDialog(this)==DialogResult.OK)Include(dlg.FileNames);
    }
    void Folder()
    {
        using var dlg=new FolderBrowserDialog{AddToRecent=false};
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        try{Storage.Output(dlg.SelectedPath,0);directory.Text=dlg.SelectedPath;}catch(Exception e){Notice(Errors.Describe(e));}
    }
    async void Work(Func<CancellationToken,Task> task,bool setup=false)
    {
        if(operation!=null)return;
        using var src=new CancellationTokenSource();
        operation=src;stop.Enabled=true;nav.Enabled=body.Enabled=false;bar.Value=0;stats.Text="";
        try{await task(src.Token);}
        catch(Exception e)
        {
            status.Text=Errors.Describe(e);
            Log(status.Text);
            if(!closing)Notice(status.Text+(setup?"\r\n登録済み認証情報やキットが残る場合があります。自動削除しません。":""));
        }
        finally
        {
            operation=null;stop.Enabled=false;nav.Enabled=body.Enabled=true;
            if(closing)Close();
        }
    }
    void Diagnose(bool full)=>Work(async ct=>{
        status.Text="診断中";
        diagnostic.Text=await Task.Run(()=>full?CryptoCheck():WebAuthn.Diagnose(),ct);
        status.Text="診断完了";Log(status.Text);
    });
    static string CryptoCheck()
    {
        Probe.Run();
        return $"{RuntimeInformation.FrameworkDescription} 実演算成功\r\nML-KEM-1024 生成・64 B 復元・公開鍵一致・カプセル化・解除\r\nML-DSA-87 生成・32 B 復元・公開鍵一致・署名検証\r\nAES-256-GCM / HKDF-SHA-512\r\n認証器は未試験。FIPS 認証を示すものではありません。";
    }
    void Setup()=>Work(async ct=>{
        status.Text="事前検査";
        await Task.Run(()=>{Probe.Run();WebAuthn.Preflight();},ct);
        if(ct.IsCancellationRequested || !Consent("新しい Windows Hello と Titan のクレデンシャルを作成しますか？\r\nローカル PC と Titan 1台のみを選択し、他のキーを外してください。\r\n中断時に登録が残る場合があります。既存登録は削除しません。\r\n別の物理媒体に秘密の回復キットを保存します。exFAT に NTFS 相当の ACL はありません。"))return;
        using var dlg=new SaveFileDialog{Title="別の物理媒体に回復キットを新規保存",OverwritePrompt=false,FileName="Vault-"+Guid.NewGuid().ToString("N")+".pqhv-recovery",Filter="回復キット|*.pqhv-recovery",AddToRecent=false,RestoreDirectory=true,ClientGuid=Guid.NewGuid()};
        if(dlg.ShowDialog(this)!=DialogResult.OK){status.Text="中止";return;}
        var hw=new WebAuthn(Handle);
        IProgress<string> progress=new Progress<string>(s=>status.Text=s);
        var path=dlg.FileName;
        var id=await Task.Run(()=>Storage.Setup(path,hw,ct,progress.Report),ct);
        RefreshVaults(id);status.Text="Vault 作成完了";Log(status.Text);
        if(!closing)Notice("作成と読み戻しが完了しました。回復キットを安全に複製し、別々の場所で保管してください。");
    },true);
    void StartBatch()
    {
        var items=Jobs();string folder=directory.Text,id=vaults.Text;
        var mode=(Mode)page;
        if(items.Length==0 || folder=="" || (page!=2 && id=="")){Notice("入力・出力先・通常処理用 Vault の選択を確認してください。");return;}
        string? recovery=null;
        if(mode==Mode.Recovery)
        {
            if(!Consent("ハードウェアを使わず、回復キットで緊急復号しますか？\r\n信頼できる別媒体のキットだけを選択してください。"))return;
            using var dlg=new OpenFileDialog{Filter="回復キット|*.pqhv-recovery",RestoreDirectory=true,AddToRecent=false,ClientGuid=Guid.NewGuid()};
            if(dlg.ShowDialog(this)!=DialogResult.OK)return;
            recovery=dlg.FileName;
            if(!recovery.EndsWith(".pqhv-recovery",StringComparison.OrdinalIgnoreCase)){Notice("回復キットを選択してください。");return;}
        }
        if(!Consent($"{Names[page]}   {items.Length} 件\r\n出力先  {folder}\r\n同期・公開領域でないことを確認してください。復号中は一時平文が残る場合があります。開始しますか？"))return;
        var hw=new WebAuthn(Handle);
        long total=items.Sum(x=>x.Length);
        Work(async ct=>{
            IProgress<Update> progress=new Progress<Update>(x=>ShowUpdate(x,total));
            var end=await Task.Run(()=>{
                Probe.Run();
                Storage.Output(folder,0);
                using var k=recovery==null?null:new Kit(Storage.Load(recovery,Kit.Size));
                var p=k==null?Storage.Get(id):null;
                return Batch.Run(items,folder,mode,p,k,hw,Storage.Home,ct,progress.Report);
            },ct);
            status.Text=end.Stage;stats.Text=Counts(end);
            if(end.Ok==items.Length)bar.Value=1000;
            Log(stats.Text);if(!closing)Notice(stats.Text+"\r\n詳細はログを確認してください。");
        });
    }
    static string Counts(Update u)=>$"成功 {u.Ok}   失敗 {u.Bad}   スキップ {u.Skip}   取消 {u.Cancel}   経過 {u.Elapsed:hh\\:mm\\:ss}";
    internal void ShowUpdate(Update u,long total)
    {
        bool data=u.Stage is "暗号化" or "復号" or "完全性照合" or "ML-DSA 署名" or "フラッシュ・出力確定";
        double ratio=u.Total==0?0:(double)u.Bytes/u.Total;
        double overall=(u.Index+(u.Result!=""?1:data?ratio:0))/u.Count;
        bar.Value=(int)Math.Clamp(overall*1000,0,1000);
        string percent=u.Total==0?"":$"   工程 {ratio:P1}";
        status.Text=$"{u.Index+1}/{u.Count}   {Path.GetFileName(u.File)}   {u.Stage}{percent}";
        long done=u.Finished+(data?Math.Min(u.Bytes,u.Total):0);
        var rate=done/Math.Max(.001,u.Elapsed.TotalSeconds);
        string speed=data && rate>0 && u.Elapsed.TotalSeconds>1?$"   {rate/1048576:F1} MiB/s   残り約 {Math.Max(0,total-done)/rate:F0} 秒":"";
        stats.Text=$"全体 {overall:P1}   {done:N0} / {total:N0} B{speed}\r\n"+Counts(u);
        if(u.Result!="")Log($"{u.Result} | {u.Stage} | {u.Index+1}/{u.Count} | {u.Total} B | {u.Elapsed.TotalSeconds:F2} s",u.File);
    }
    void Log(string text,string file="")
    {
        string line=$"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {Names[page]} | {text}";
        logs.Add((line,file));log.AppendText(line+Environment.NewLine);
    }
    internal string LogText(bool csv)
    {
        var lines=logs.Select(x=>(x.Line,File:detail.Checked?x.File:""));
        return csv?"記録,ファイル\r\n"+string.Join("\r\n",lines.Select(x=>"\""+x.Line.Replace("\"","\"\"")+"\",\""+x.File.Replace("\"","\"\"")+"\"")):
            string.Join("\r\n",lines.Select(x=>x.Line+(x.File==""?"":" | "+x.File)));
    }
    void SaveLog(bool csv)
    {
        using var dlg=new SaveFileDialog{OverwritePrompt=false,Filter=csv?"CSV|*.csv":"テキスト|*.txt",AddToRecent=false,RestoreDirectory=true};
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var path=dlg.FileName; var dir=Path.GetDirectoryName(path)!;
            using var pins=new Pins(dir); Storage.Output(dir,0); Storage.Name(Path.GetFileName(path));
            Storage.NewFile(path,[..Encoding.UTF8.GetPreamble(),..Utf.GetBytes(LogText(csv))]);Notice("ログを保存しました。");
        }catch(Exception e){Notice(Errors.Describe(e));}
    }
}



