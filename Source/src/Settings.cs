using System.Globalization;

record Settings(int Points=10,int Width=1060,int Height=760,int X=-32000,int Y=-32000,string Output="",string Vault="")
{
    internal const int Min=9,Max=17,Default=10;
    internal static readonly string Location=Path.Combine(AppContext.BaseDirectory,"PQC_Hardware_File_Vault.ini");
    static readonly object Writer=new();
    static readonly StringComparer Eq=StringComparer.OrdinalIgnoreCase;
    // Keep unrelated lines and comments. Only replace values we own.
    sealed class Document
    {
        readonly List<string> lines=[];
        readonly Dictionary<string,int> entries=new(Eq), sections=new(Eq);
        internal Document(string path)
        {
            if(!File.Exists(path))return;
            using var file=Storage.Read(path);
            Require(file.Length<=65536,"INI サイズ超過");
            using var reader=new StreamReader(file,Utf,false);
            string section="";
            while(reader.ReadLine() is string raw)
            {
                if(lines.Count==0)raw=raw.TrimStart('\uFEFF');
                string line=raw.Trim();
                Require(!line.Contains('\0'),"INI 形式異常");
                if(line.StartsWith('[') && line.EndsWith(']'))
                {
                    section=line[1..^1].Trim();
                    Require(sections.TryAdd(section,lines.Count),"INI セクション重複");
                }
                else if(line.Length!=0 && line[0] is not (';' or '#'))
                {
                    int sep=line.IndexOf('=');
                    Require(sep>0 && section.Length>0 && entries.TryAdd(section+"/"+line[..sep].Trim(),lines.Count),"INI 形式・重複エラー");
                }
                lines.Add(raw);
            }
        }
        internal string? Value(string key)=>entries.TryGetValue(key,out int i)?lines[i][(lines[i].IndexOf('=')+1)..].Trim():null;
        internal byte[] Update(Settings s,bool fontOnly)
        {
            var changes=new Dictionary<string,string>(Eq){["Appearance/FontSize"]=s.Points.ToString(CultureInfo.InvariantCulture)};
            if(!fontOnly)
            {
                changes["Window/Width"]=s.Width.ToString();changes["Window/Height"]=s.Height.ToString();
                changes["Window/Left"]=s.X.ToString();changes["Window/Top"]=s.Y.ToString();
                changes["Window/Output"]=s.Output;changes["Window/Vault"]=s.Vault;
            }
            foreach(var (key,value) in changes)
                if(entries.TryGetValue(key,out int i))lines[i]=key.Split('/')[1]+"="+value;
            if(entries.TryGetValue("Window/Font",out int old))lines[old]="";
            foreach(var group in changes.Where(pair=>!entries.ContainsKey(pair.Key)).GroupBy(pair=>pair.Key.Split('/')[0])
                .OrderByDescending(g=>sections.GetValueOrDefault(g.Key,int.MaxValue)))
            {
                if(!sections.TryGetValue(group.Key,out int pos)){pos=lines.Count;lines.Add("["+group.Key+"]");}
                lines.InsertRange(pos+1,group.Select(pair=>pair.Key.Split('/')[1]+"="+pair.Value));
            }
            var bytes=Utf.GetBytes(string.Join("\r\n",lines)+"\r\n");Require(bytes.Length<=65536);
            return bytes;
        }
    }
    static int FontValue(string? text,out bool invalid)
    {
        invalid=false;
        if(text==null)return Default;
        if(int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n))
        {invalid=n is <Min or >Max;return Math.Clamp(n,Min,Max);}
        invalid=true;
        var digits=text.AsSpan();
        if(digits.Length>0 && digits[0] is '+' or '-')digits=digits[1..];
        if(!digits.IsEmpty && !digits.ContainsAnyExceptInRange('0','9'))return text[0]=='-'?Min:Max;
        return Default;
    }
    internal static Settings Load(string path,out string warning)
    {
        warning="";
        lock(Writer)
        try
        {
            if(!File.Exists(path))
            {
                var defaults=new Settings();defaults.Save(path,true);return defaults;
            }
            var doc=new Document(path);
            int font=FontValue(doc.Value("Appearance/FontSize")??doc.Value("Window/Font"),out bool bad);
            int Parse(string key,int fallback,int min,int max)
            {
                if(doc.Value("Window/"+key) is not string value)return fallback;
                if(int.TryParse(value,out int n) && n>=min && n<=max)return n;
                bad=true;return fallback;
            }
            var output=doc.Value("Window/Output")??"";
            var id=doc.Value("Window/Vault")??"";
            try{if(output!="")Storage.Local(output);}catch{bad=true;output="";}
            try{if(id!="")Storage.ProfilePath(id);}catch{bad=true;id="";}
            var s=new Settings(font,Parse("Width",1060,500,16000),Parse("Height",760,400,16000),
                Parse("Left",-32000,-64000,64000),Parse("Top",-32000,-64000,64000),output,id);
            if(bad)warning="INI の数値またはパスが不正なため、安全な値に補正しました。";
            return s;
        }
        catch(Exception ex){warning="INI を生成・読込できません。既定値で起動します。"+Errors.Describe(ex);return new();}
    }
    internal void Save(string path,bool first=false,bool fontOnly=false)
    {
        lock(Writer)
        {
            using var pins=new Pins(Path.GetDirectoryName(path)!);
            Require(Points is >=Min and <=Max && !Output.Any(char.IsControl) && !Vault.Any(char.IsControl));
            bool exists=File.Exists(path);
            if(exists)Require(!first && (File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.ReadOnly))==0,"INI 書込不可");
            var bytes=new Document(path).Update(this,fontOnly && exists);
            string tmp=path+"."+Guid.NewGuid().ToString("N");
            bool own=false;
            try
            {
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {own=true;f.Write(bytes);f.Flush(true);}
                File.Move(tmp,path,exists);own=false;
            }
            finally {if(own)File.Delete(tmp);}
        }
    }
}
