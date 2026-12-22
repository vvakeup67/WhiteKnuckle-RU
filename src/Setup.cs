using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("White Knuckle RU Setup")]
[assembly: AssemblyVersion("1.1.0.0")]

public static class Setup {
    const string Title = "White Knuckle RU 1.1.0";
    const string Plugins = "BepInEx/plugins/";
    static bool Has(string root, string file) { return File.Exists(Path.Combine(root, file)); }

    static void CheckPath(string root, string path) {
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Недопустимый путь.");
        for (string p=path; p.Length>=root.Length; p=Path.GetDirectoryName(p))
            if ((Directory.Exists(p) || File.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint)!=0)
                throw new IOException("В папке установки обнаружена ссылка. Проверьте путь " + p);
    }
    static string Hash(Stream stream) {
        using (var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    }

    public static bool Inspect(string folder) {
        if (!Has(folder,"White Knuckle.exe") || !Has(folder,"White Knuckle_Data/Managed/Assembly-CSharp.dll"))
            throw new IOException("Выберите папку установленной игры White Knuckle.");
        bool installed=Has(folder,"BepInEx/core/BepInEx.dll") && Has(folder,"BepInEx/core/BepInEx.Preloader.dll") && Has(folder,"winhttp.dll") && Has(folder,"doorstop_config.ini");
        if (!installed && (Has(folder,"winhttp.dll") || Has(folder,"doorstop_config.ini") || Directory.Exists(Path.Combine(folder,"BepInEx/core")) || Has(folder,".doorstop_version")))
            throw new IOException("Обнаружен другой или неполный загрузчик. Проверьте BepInEx и воспользуйтесь ручной установкой из ZIP.");
        if (installed && AssemblyName.GetAssemblyName(Path.Combine(folder,"BepInEx/core/BepInEx.dll")).Version.Major!=5)
            throw new IOException("Для этого мода нужен BepInEx 5.");
        string mods=Path.Combine(folder,Plugins);
        if (Directory.Exists(mods)) {
            var queue=new Stack<string>();queue.Push(mods);
            while(queue.Count>0) {
                var dir=queue.Pop();
                if ((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) throw new IOException("Проверьте ссылку "+dir);
                foreach(var sub in Directory.GetDirectories(dir)) queue.Push(sub);
                foreach(var file in Directory.GetFiles(dir,"*.dll")){
                    string name=Path.GetFileName(file).ToLowerInvariant();
                    if(name=="wkloc.dll") throw new IOException("Сначала перенесите WKLoc за пределы plugins.");
                    if(name=="whiteknuckleru.dll" || name=="perkru.dll" || name=="sapsru.dll") {
                        string target=Path.Combine(mods,name=="sapsru.dll"?"SapsRu":"WhiteKnuckleRu",name);
                        if(!Path.GetFullPath(target).Equals(Path.GetFullPath(file),StringComparison.OrdinalIgnoreCase))
                            throw new IOException("Обнаружен второй экземпляр мода. Перенесите его за пределы plugins.\n"+file);
                    }
                }
            }
        }
        return installed;
    }

    public static string Install(string folder,Action<int> progress) {
        string root=Path.GetFullPath(folder).TrimEnd('\\')+"\\";
        bool keep=Inspect(root);
        string backup=Path.Combine(root,"WK-RU-Backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
        var undo=new Stack<Action>();
        using(var stream=typeof(Setup).Assembly.GetManifestResourceStream("Payload.zip")) {
            if(Hash(stream)!=Payload.Digest)throw new IOException("Повреждён архив. Скачайте установщик заново.");
            stream.Position=0;
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)) {
                var entries=zip.Entries.Where(e=>e.FullName!="README-RU.txt" && (!keep || e.FullName.StartsWith(Plugins))).ToList();
                int index=0;
                try {
                    foreach(var e in entries) {
                        var rel=e.FullName;
                        var dest=Path.GetFullPath(Path.Combine(root,rel));
                        CheckPath(root,dest);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        string tmp=dest+"."+Guid.NewGuid().ToString("N")+".tmp";
                        try {
                            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))
                            using(var input=e.Open())input.CopyTo(output);
                            if(File.Exists(dest)) {
                                var saved=Path.Combine(backup,rel);
                                Directory.CreateDirectory(Path.GetDirectoryName(saved));
                                File.Replace(tmp,dest,saved);
                                undo.Push(()=>File.Replace(saved,dest,null));
                            } else {
                                File.Move(tmp,dest);
                                undo.Push(()=>File.Delete(dest));
                            }
                        } finally { if(File.Exists(tmp))File.Delete(tmp); }
                        progress(++index*100/entries.Count);
                    }
                } catch(Exception ex) {
                    bool ok=true;
                    while(undo.Count>0)try{undo.Pop()();}catch{ok=false;}
                    throw new IOException(ex.Message+"\n"+(ok?"Изменения файлов отменены.":"Проверьте резервные копии в "+backup));
                }
            }
        }
        return Directory.Exists(backup)?backup:"";
    }
    [STAThread] static void Main(){
        Application.EnableVisualStyles();
        try {
            if(Process.GetProcessesByName("White Knuckle").Length>0) throw new IOException("Сначала закройте White Knuckle и запустите установщик заново.");
            using(var choose=new OpenFileDialog()){
                choose.Title="Укажите White Knuckle.exe в папке установленной игры";
                choose.Filter="White Knuckle|White Knuckle.exe";
                choose.FileName="White Knuckle.exe";
                string steam=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;
                if(steam!=null)choose.InitialDirectory=Path.Combine(steam,@"steamapps\common");
                if(choose.ShowDialog()!=DialogResult.OK)return;
                string dir=Path.GetDirectoryName(choose.FileName);
                bool keep=Inspect(dir);
                string desc=keep?"Установленный BepInEx останется без изменений.":"Будет установлен BepInEx 5.4.23.5.";
                if(MessageBox.Show("Установить перевод, шрифты и озвучку SAPS в папку\n"+dir+"?\n\n"+desc+"\nПрежние версии заменяемых файлов сохранятся в WK-RU-Backup рядом с игрой.",Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                using(var window=new Form {Text=Title,Width=480,Height=125,StartPosition=FormStartPosition.CenterScreen,ControlBox=false,FormBorderStyle=FormBorderStyle.FixedDialog}){
                    var bar=new ProgressBar{Left=20,Top=48,Width=420};
                    window.Controls.Add(new Label{Text="Установка русской локализации…",Left=18,Top=17,AutoSize=true});
                    window.Controls.Add(bar);window.Show();window.Refresh();
                    string saved=Install(dir,i=>{bar.Value=i;bar.Refresh();});
                    window.Close();
                    MessageBox.Show("Готово. Запустите игру через Steam."+(saved==""?"":"\n\nРезервная копия\n"+saved),Title);
                }
            }
        } catch(Exception ex){MessageBox.Show(ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
