using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;

[assembly: AssemblyTitle("Wrist Lab")]
[assembly: AssemblyProduct("MixMic Wrist Lab")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace WristLab;

internal static class Program
{
    // Only auto-open the exact development binary packaged with this build
    // of the lab. Any other version is an explicit choice by the developer.
    static string DefaultTarget()
    {
        using var id=typeof(Program).Assembly.GetManifestResourceStream("LocalBuild");
        if(id==null)return null;
        using var reader=new StreamReader(id);
        var hash=reader.ReadToEnd().Trim();
        foreach(string relative in new[]{@"..\MixMic.exe",@"..\MixMic\MixMic.exe",@"..\MixMic-source\out\MixMic\MixMic.exe",@"MixMic\MixMic.exe"})
        {
            string path=Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,relative));
            if(!File.Exists(path))continue;
            using var sha=SHA256.Create();
            using var file=File.OpenRead(path);
            if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")==hash)return path;
        }
        return null;
    }
    internal static string Choose(IWin32Window owner)
    {
        using var dialog=new OpenFileDialog {
            Title="Choisis une version de MixMic de confiance",
            Filter="MixMic.exe ou archive de version|MixMic.exe;*.zip|MixMic.exe|MixMic.exe|Archives de version|*.zip",
            RestoreDirectory=true,CheckFileExists=true };
        return dialog.ShowDialog(owner)==DialogResult.OK?dialog.FileName:null;
    }

    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        bool preview=Array.IndexOf(args,"--preview")>=0;
        string target=Array.Find(args,arg=>arg!="--preview");
        if(target==null)try {target=DefaultTarget();} catch(IOException){}catch(UnauthorizedAccessException){}
        target??=Choose(null);
        while(!string.IsNullOrEmpty(target))
        {
            // Keep each version's static settings, caches and types separate.
            var domain=AppDomain.CreateDomain("MixMic watch "+Guid.NewGuid().ToString("N"));
            string error=null;
            try
            {
                var app=(LabSession)domain.CreateInstanceFromAndUnwrap(
                    typeof(LabSession).Assembly.Location,typeof(LabSession).FullName);
                target=app.Run(target,out error,preview);
                preview=false;
            }
            finally {AppDomain.Unload(domain);}
            if(error==null)continue;
            MessageBox.Show("Impossible d’utiliser cette version.\n\n"+error+"\n\nChoisis un autre MixMic.exe ou ZIP.",
                "Wrist Lab",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            target=Choose(null);
        }
    }
}

public sealed class LabSession : MarshalByRefObject
{
    public override object InitializeLifetimeService()=>null;
    public string Run(string file,out string error,bool preview=false)
    {
        error=null;
        try
        {
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            using var runtime=new WatchRuntime(file,live:true);
            if(preview)runtime.Action(runtime.Entrance?"wake":"home");
            using var form=new LabForm(runtime);
#if LAB_TEST
            LabTests.ExerciseWindow(form);
#endif
            Application.Run(form);
            return form.Next;
        }
        catch(Exception ex)
        {
            error=ex.GetBaseException().Message;
            return null;
        }
    }
}
