using Microsoft.Win32;
// Keep a bounded set of owned fonts. Controls inherit the current size, including
// detached pages when they are reattached. Release only after the last window closes.
sealed partial class MainWindow
{
    readonly Dictionary<int,(Font Body,Font Heading)> faces=[];
    readonly System.Windows.Forms.Timer saveDelay=new(){Interval=300};
    readonly Label brand=LabelOf(Title);
    readonly PictureBox badge=new(){SizeMode=PictureBoxSizeMode.Zoom,Size=new Size(42,42)};
    
    readonly Panel canvas=new(){Dock=DockStyle.Fill,AutoScroll=true};
    bool sizing,resourcesDisposed,writeWarning;
    static int Step(Keys command)
    {
        if((command&(Keys.Control|Keys.Alt))!=Keys.Control)return 0;
        var key=command&Keys.KeyCode;
        // JIS + is Shift with the OEM plus key. Also check the active keyboard layout.
        if(key is Keys.Add or Keys.Oemplus)return 1;
        if(key is Keys.Subtract or Keys.OemMinus)return -1;
        short plus=VkKeyScanExW('+',GetKeyboardLayout(0));
        return plus!=-1 && (int)key==(plus&255) && (command&Keys.Shift)!=0?1:0;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern short VkKeyScanExW(char ch,nint layout);
    [DllImport("user32.dll")]static extern nint GetKeyboardLayout(uint thread);
    internal bool Zoom(Keys keys)
    {
        int delta=Step(keys);
        if(delta==0)return false;
        int size=(int)points.Value+delta;
        if(size is >=Settings.Min and <=Settings.Max)points.Value=size;
        return true;
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        =>Zoom(keyData) || base.ProcessCmdKey(ref msg,keyData);
    void ApplySize(bool changed)
    {
        int size=(int)points.Value;
        if(!faces.TryGetValue(size,out var pair))
        {
            pair=(new Font("Yu Gothic UI",size),new Font("Segoe UI Semibold",size+5));
            faces.Add(size,pair);
        }
        root.SuspendLayout();body.SuspendLayout();nav.SuspendLayout();list.BeginUpdate();
        try
        {
            Font=pair.Body;brand.Font=pair.Heading;
            foreach(Form child in OwnedForms)if(child is Prompt)child.Font=Font;
            MeasureControls();
        }
        finally{list.EndUpdate();nav.ResumeLayout(true);body.ResumeLayout(true);root.ResumeLayout(true);}
        if(changed){saveDelay.Stop();saveDelay.Start();}
    }
    int Px(int value)=>(int)Math.Round(value*DeviceDpi/96.0);
    void MeasureControls()
    {
        if(sizing || IsDisposed)return;
        sizing=true;
        try
        {
            int height=Font.Height;
            int width=Math.Max(Px(760),canvas.ClientSize.Width);
            int minimum=Px(540);
            width-=SystemInformation.VerticalScrollBarWidth;
            
            int interior=Math.Max(Px(710),width-Px(100));
            int sized=TextRenderer.MeasureText(new string('F',32),Font).Width+Px(65);
            vaults.Width=Math.Min(interior-Px(110),Math.Max(Px(410),sized));
            vaults.DropDownWidth=Math.Max(vaults.Width,sized);
            directory.Width=Math.Min(interior,Math.Max(Px(410),height*16));
            points.Width=Px(95);
            badge.Size=new Size(Px(42),Px(42));
            brand.MaximumSize=new Size(interior-Px(40),0);
            status.MaximumSize=new Size(interior-Px(145),0);
            stats.MaximumSize=new Size(interior,0);
            summary.MaximumSize=new Size(interior,0);
            list.MinimumSize=new Size(Px(300),height*3+Px(32));
            if(list.Columns.Count==3)
            {
                list.Columns[0].Width=Math.Max(Px(305),height*13);
                list.Columns[1].Width=Math.Max(Px(155),TextRenderer.MeasureText("1,099,511,627,776",Font).Width+Px(26));
                list.Columns[2].Width=Math.Max(Px(500),height*22);
            }
            // The canvas is the only page scroll host. Measure wrapped rows from
            // their intrinsic sizes, never from the previous zoom factor.
            int Rows(TableLayoutPanel table,int extent)
            {
                int total=table.Padding.Vertical;
                foreach(Control c in table.Controls)
                {
                    if(c==body){total+=Rows(body,extent-table.Padding.Horizontal-body.Margin.Horizontal)+c.Margin.Vertical;continue;}
                    int space=Math.Max(1,extent-table.Padding.Horizontal-c.Margin.Horizontal);
                    int needed=c==list?list.MinimumSize.Height:
                        c==log || c==diagnostic?height*5:
                        c==bar?bar.Height:
                        c.GetPreferredSize(new Size(space,0)).Height;
                    total+=needed+c.Margin.Vertical;
                }
                return total;
            }
            minimum=Math.Max(minimum,Rows(root,width)+Px(6));
            if(canvas.ClientSize.Height>=minimum)width+=SystemInformation.VerticalScrollBarWidth;
            root.Size=new Size(width,Math.Max(canvas.ClientSize.Height,minimum));
        }
        finally{sizing=false;}
    }
    void WireAppearance()
    {
        root.Dock=DockStyle.None;body.Dock=DockStyle.Fill;
        root.AutoScroll=body.AutoScroll=false;
        canvas.Resize+=(_,_)=>MeasureControls();
        stats.TextChanged+=(_,_)=>MeasureControls();
        status.TextChanged+=(_,_)=>MeasureControls();
        summary.TextChanged+=(_,_)=>MeasureControls();
        DpiChanged+=(_,_)=>BeginInvoke(MeasureControls);
        Shown+=(_,_)=>MeasureControls();
        saveDelay.Tick+=(_,_)=>{saveDelay.Stop();SaveSettings(true);};
        points.ValueChanged+=(_,_)=>ApplySize(true);
        ApplySize(false);
    }
    void SaveSettings(bool fontOnly=false)
    {
        saveDelay.Stop();
        var b=WindowState==FormWindowState.Normal?Bounds:RestoreBounds;
        try
        {
            new Settings((int)points.Value,b.Width,b.Height,b.X,b.Y,directory.Text,vaults.Text).Save(ini,fontOnly:fontOnly);
            if(!fontOnly && operation==null)status.Text="INI 保存済み";
        }
        catch(Exception ex)
        {
            if(writeWarning)return;
            writeWarning=true;
            try{Notice("EXE の隣に設定を保存できません。他の場所には保存しません。\r\n"+Errors.Describe(ex));}
            finally{writeWarning=false;}
        }
    }
    sealed class PointPicker:NumericUpDown
    {
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if((ModifierKeys&Keys.Control)==0)base.OnMouseWheel(e);
        }
    }
    internal sealed class Prompt:Form
    {
        readonly MainWindow host;
        internal Prompt(MainWindow parent,string text,bool question)
        {
            host=parent;
            Icon=parent.Icon;Text=Title;Font=parent.Font;AutoScaleMode=AutoScaleMode.Dpi;
            ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;MinimizeBox=false;
            MinimumSize=new Size(460,300);
            Size=new Size(Math.Min(parent.Width,800),Math.Min(parent.Height,475));
            var content=Grid();
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            Controls.Add(content);
            var message=Memo();message.Text=text;message.WordWrap=true;message.ScrollBars=ScrollBars.Vertical;
            Add(content,message,true);
            var cancel=ButtonOf(question?"いいえ":"閉じる");
            cancel.DialogResult=question?DialogResult.No:DialogResult.OK;
            var row=Row(cancel);row.FlowDirection=FlowDirection.RightToLeft;
            if(question)
            {
                var accept=ButtonOf("はい");accept.DialogResult=DialogResult.Yes;row.Controls.Add(accept);
            }
            Add(content,row);AcceptButton=CancelButton=cancel;ActiveControl=cancel;
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)=>host.Zoom(keyData)||base.ProcessCmdKey(ref msg,keyData);
    }
    void Notice(string text){using var p=new Prompt(this,text,false);p.ShowDialog(this);}
    bool Consent(string text){using var p=new Prompt(this,text,true);return p.ShowDialog(this)==DialogResult.Yes;}
    protected override void Dispose(bool disposing)
    {
        if(disposing && !resourcesDisposed)
        {
            resourcesDisposed=true;
            saveDelay.Dispose();
            SystemEvents.SessionSwitch-=Lock;
            var image=badge.Image;
            var icon=Icon;
            base.Dispose(true);
            foreach(var c in new Control[]{list,summary,directory,diagnostic,log,detail,points,vaults})if(!c.IsDisposed)c.Dispose();
            image?.Dispose();icon?.Dispose();
            foreach(var pair in faces.Values){pair.Body.Dispose();pair.Heading.Dispose();}
            return;
        }
        base.Dispose(disposing);
    }
}


