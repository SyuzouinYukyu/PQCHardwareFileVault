enum Mode { Encrypt,Decrypt,Recovery }
record Input(string Path,long Length);
record Update(string File,string Stage,long Bytes,long Total,int Index,int Count,int Ok,int Bad,int Skip,int Cancel,long Finished,TimeSpan Elapsed,string Result="");
static class Errors
{
    internal static string Describe(Exception ex)=>ex switch
    {
        OperationCanceledException=>"キャンセル",
        AuthenticationTagMismatchException=>"GCM 認証失敗（鍵・データを確認）",
        CryptographicException=>"暗号処理失敗 / OS・鍵・データを確認",
        InvalidDataException=>ex.Message,
        PlatformNotSupportedException or DllNotFoundException or EntryPointNotFoundException=>"必要な OS 暗号機能または API がありません",
        EndOfStreamException=>"ファイル切断または非対応形式",
        Collision=>"同名の出力あり",
        UnauthorizedAccessException=>"アクセス拒否",
        TimeoutException=>"認証器検出タイムアウト",
        IOException=>$"入出力失敗（競合・容量・接続を確認）0x{ex.HResult:X8}",
        _=>$"{ex.GetType().Name} 0x{ex.HResult:X8}"
    };
}
static class Batch
{
    internal static Update Run(Input[] items,string directory,Mode mode,Profile? local,Kit? kit,IHardware hardware,
        string home,CancellationToken token,Action<Update> report)
    {
        bool encrypt=mode==Mode.Encrypt;
        Require(items.Length>0 && (mode==Mode.Recovery ? kit!=null && local==null : local!=null && kit==null));
        var trust=kit?.Trust??local!.Trust;
        var time=Stopwatch.StartNew();
        UnlockedKeys? keys=null;
        int ok=0,bad=0,skip=0,cancel=0,i=0;
        long finished=0;
        Update State(string phase,long done=0,long total=0,string result="")=>
            new(i<items.Length?items[i].Path:"",phase,done,total,i,items.Length,ok,bad,skip,cancel,finished,time.Elapsed,result);
        try
        {
            for(;i<items.Length;i++)
            {
                var job=items[i];
                bool unlocking=false;
                void Say(string s)=>report(State(s));
                UnlockedKeys Unlock(Profile p)
                {
                    if(keys!=null)return keys;
                    unlocking=true;
                    Say("鍵の解除");
                    keys=kit!=null?p.Recover(kit):local!.Normal(hardware,encrypt,token,Say);
                    unlocking=false;
                    return keys;
                }
                Stage? stage=null;
                try
                {
                    token.ThrowIfCancellationRequested();
                    Say("入力検査");
                    using var source=Storage.Read(job.Path);
                    Require(source.Length==job.Length,"選択後にサイズが変化しました");
                    var file=Path.GetFileName(job.Path);
                    var ext=Path.GetExtension(file);
                    Require(!(job.Path.StartsWith(home+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)),"Vault 専用領域は対象外です");
                    Require(!ext.Equals(".pqhv-recovery",StringComparison.OrdinalIgnoreCase) && !ext.Equals(".profile",StringComparison.OrdinalIgnoreCase),"鍵・プロファイルは処理対象外です");
                    long last=-200; string phase="";
                    var container=new Container(token,(s,n,m)=>{
                        if(phase!=s || n==m || time.ElapsedMilliseconds-last>=125)
                        {last=time.ElapsedMilliseconds;phase=s;report(State(s,n,m));}
                    });
                    Stream Destination(string name,long size)
                    {
                        token.ThrowIfCancellationRequested();
                        string path=Path.Combine(directory,Storage.Name(name));
                        Require(!path.StartsWith(home+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"Vault 専用領域への出力は禁止です");
                        Require(!StringComparer.OrdinalIgnoreCase.Equals(job.Path,path),"入出力が同じです");
                        stage=new Stage(path,size,home);return stage.Stream;
                    }
                    if(encrypt)
                    {
                        Require(!ext.Equals(".pqhv",StringComparison.OrdinalIgnoreCase),"暗号化済み拡張子です");
                        long size=Container.Size(job.Length);
                        Storage.Output(directory,size);
                        var session=Unlock(local!);
                        var target=Destination(Convert.ToHexString(RandomBytes(16))+".pqhv",size);
                        container.Encrypt(source,file,target,local!,session);
                    }
                    else container.Decrypt(source,trust,Unlock,Destination);
                    token.ThrowIfCancellationRequested();
                    report(State("フラッシュ・出力確定",job.Length,job.Length));
                    stage!.Commit(token);
                    ok++;finished+=job.Length;
                    report(State("確定済み",job.Length,job.Length,"成功"));
                }
                catch(OperationCanceledException){cancel=items.Length-i; report(State("中断",0,job.Length,"取消"));break;}
                catch(Collision){skip++;report(State("同名の出力あり",0,job.Length,"スキップ"));}
                catch(Exception ex)
                {
                    bad++;
                    if(unlocking)cancel=items.Length-i-1;
                    report(State(Errors.Describe(ex),0,job.Length,"失敗"));
                    if(unlocking)break; // never retry a failed authenticator in this batch
                }
                finally {stage?.Dispose();}
            }
            return State("処理終了");
        }
        finally {keys?.Dispose();}
    }
}
