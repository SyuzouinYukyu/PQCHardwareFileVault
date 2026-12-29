using System.Reflection;
using System.Runtime.InteropServices;
using System.Diagnostics;
using static Bytes;

static partial class Tests
{
    [DllImport("user32.dll")]static extern int GetGuiResources(nint process,int flags);
    static void Pump(int ms=0)
    {
        var watch=Stopwatch.StartNew();
        do{Application.DoEvents();Thread.Sleep(2);}while(watch.ElapsedMilliseconds<ms);
    }
    static MainWindow ShowForm(string file)
    {
        var f=new MainWindow(file){ShowInTaskbar=false,Opacity=0};
        f.Show();Pump();return f;
    }
    static IEnumerable<Control> Walk(Control root)
    {
        yield return root;
        foreach(Control child in root.Controls)
            foreach(var c in Walk(child))yield return c;
    }
    static bool Command(Control focus,Keys keys)
    {
        var msg=Message.Create(focus.Handle,0x100,(nint)(keys&Keys.KeyCode),0);
        var method=typeof(Control).GetMethod("ProcessCmdKey",BindingFlags.NonPublic|BindingFlags.Instance)!;
        return (bool)method.Invoke(focus,[msg,keys])!;
    }
    static void Zoom()
    {
        string file=Path.Combine(root,"zoom.ini");
        using(var f=ShowForm(file))
        {
            var list=Walk(f).OfType<ListView>().Single();
            list.Focus();Require(f.ContainsFocus && list.Focused,"child focus");
            Require(f.Font.Size==10);
            var time=File.GetLastWriteTimeUtc(file);
            foreach(var key in new[]{Keys.Oemplus,Keys.Oemplus|Keys.Shift,Keys.Add,Keys.OemMinus,Keys.Subtract})
            {
                var before=f.Font.Size;
                Require(Command(list,Keys.Control|key));
                Require(f.Font.Size==before+((key&Keys.KeyCode) is Keys.Subtract or Keys.OemMinus?-1:1));
            }
            Require(!f.Zoom(Keys.Control|Keys.C) && !f.Zoom(Keys.Oemplus) && !f.Zoom(Keys.Alt|Keys.Control|Keys.Add));
            for(int i=0;i<20;i++)f.Zoom(Keys.Control|Keys.Add);
            Require(f.Font.Size==17 && File.GetLastWriteTimeUtc(file)==time);
            Pump(480);Require(Settings.Load(file,out _).Points==17);
            time=File.GetLastWriteTimeUtc(file);
            for(int i=0;i<40;i++)f.Zoom(Keys.Control|Keys.Add);
            Pump(380);Require(File.GetLastWriteTimeUtc(file)==time);
            for(int i=0;i<20;i++)f.Zoom(Keys.Control|Keys.Subtract);
            Pump(400);Require(f.Font.Size==9 && Settings.Load(file,out _).Points==9);
            time=File.GetLastWriteTimeUtc(file);
            for(int i=0;i<30;i++)f.Zoom(Keys.Control|Keys.OemMinus);
            Pump(400);Require(File.GetLastWriteTimeUtc(file)==time);
            f.Navigate(6);
            var log=Walk(f).OfType<TextBox>().Single();log.Focus();
            Require(Command(log,Keys.Control|Keys.Shift|Keys.Oemplus) && log.Font.Size==10);
            f.Zoom(Keys.Control|Keys.Add);f.Close();
        }
        using var reopened=ShowForm(file);Require(reopened.Font.Size==11);reopened.Close();
    }
    static void Capture(Form f,string name)
    {
        using var shot=new Bitmap(f.Width,f.Height);
        f.DrawToBitmap(shot,new Rectangle(Point.Empty,shot.Size));shot.Save(Path.Combine(root,name+".png"));
    }
    static void Layout()
    {
        using var f=ShowForm(Path.Combine(root,"layout.ini"));
        f.Size=new Size(1090,800);
        var original=f.Size;
        Console.WriteLine($"Display DPI {f.DeviceDpi}");
        f.Zoom(Keys.Control|Keys.Subtract);
        for(int n=9;n<=17;n++)
        {
            if(n>9)f.Zoom(Keys.Control|Keys.Add);
            for(int i=0;i<8;i++)
            {
                f.Navigate(i);Pump();
                Require(f.Font.Size==n && f.Size==original);
                bool heading=false,about=false;
                foreach(var c in Walk(f))
                {
                    if(c is Label && c.Text==f.Text){Require(c.Font.Size==n+5);heading=true;continue;}
                    if(c is Label && c.Text.Contains("Advanced Technology Research & Development Division（ATRDD）"))about=true;
                    if(c is Label or Button or TextBox or ListView or ComboBox or NumericUpDown or CheckBox)
                        Require(c.Font.Size==n,$"font {n} {i} {c.GetType().Name} {c.Font.Size}");
                    if(c is Button b)Require(b.Height>=b.Font.Height && b.Width>=TextRenderer.MeasureText(b.Text,b.Font).Width,$"clipped button {i} {n} {b.Text}");
                    if(c is FlowLayoutPanel)
                    {
                        var kids=c.Controls.Cast<Control>().Where(x=>x.Visible).ToArray();
                        foreach(var a in kids)foreach(var other in kids)if(a!=other)
                            Require(!a.Bounds.IntersectsWith(other.Bounds),$"overlap {n}/{i}");
                    }
                }
                Require(heading && about==(i==7));
                if(n==17 || i==0 && n==9)Capture(f,$"size{n}page{i}");
            }
        }
        using(var p=new MainWindow.Prompt(f,"試験用の確認メッセージ",true){Opacity=0})
        {
            p.Show(f);Pump();Require(p.Font.Size==17 && p.Icon!=null);
            Require(Command(p,Keys.Control|Keys.Subtract) && p.Font.Size==16 && f.Font.Size==16);
            Command(p,Keys.Control|Keys.Add);Pump();
            Require(Walk(p).OfType<Button>().All(x=>x.Visible && x.Font.Size==17));
            Capture(p,"prompt");p.Close();
        }
        f.Navigate(0);
        var list=Walk(f).OfType<ListView>().Single();
        var sizes=list.Columns.Cast<ColumnHeader>().Select(x=>x.Width).ToArray();
        using var process=Process.GetCurrentProcess();
        long start=0;
        for(int round=0;round<4;round++)
        {
            for(int k=0;k<8;k++)
            {
                for(int i=0;i<8;i++)f.Zoom(Keys.Control|Keys.Subtract);
                for(int i=0;i<8;i++)f.Zoom(Keys.Control|Keys.Add);
                Pump();
            }
            Pump(320);GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            var gdi=GetGuiResources(process.Handle,0);var memory=GC.GetTotalMemory(true);
            process.Refresh();
            Console.WriteLine($"changes {(round+1)*128} GDI {gdi} managed {memory} private {process.PrivateMemorySize64}");
            if(round==0)start=gdi;
            Require(gdi>0 && gdi<=start+15 && f.Size==original && sizes.SequenceEqual(list.Columns.Cast<ColumnHeader>().Select(x=>x.Width)));
        }
        f.Close();
    }
    static void DuringBatch()
    {
        using var f=ShowForm(Path.Combine(root,"active.ini"));
        var path=Path.Combine(root,"active.dat");
        byte[] plain=RandomBytes(3*Container.Chunk);
        File.WriteAllBytes(path,plain);f.Include([path]);
        int count=hw.Calls;
        using var gate=new ManualResetEventSlim();
        using var resume=new ManualResetEventSlim();
        var test=Task.Run(()=>Run([Item(path)],"active",Mode.Encrypt,default,x=>{
            if(x.Stage=="暗号化" && !gate.IsSet){gate.Set();Require(resume.Wait(8000));}
        }));
        Require(gate.Wait(8000));
        try
        {
            f.ShowUpdate(new Update(path,"暗号化",Container.Chunk,plain.Length,0,1,0,0,0,0,0,TimeSpan.FromSeconds(1)),plain.Length);
            int before=Walk(f).OfType<ProgressBar>().Single().Value;
            for(int i=0;i<7;i++)f.Zoom(Keys.Control|Keys.Add);
            Pump(400);
            Require(before>0 && before==Walk(f).OfType<ProgressBar>().Single().Value && f.Jobs().Length==1 && f.Font.Size==17);
        }
        finally{resume.Set();}
        Require(test.GetAwaiter().GetResult().Ok==1 && hw.Calls==count+2);
        Equal(plain,Open(File.ReadAllBytes(Directory.GetFiles(Dir("active")).Single()),kit,"active.dat"));
        f.Close();
    }
}
