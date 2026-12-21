using System;
using System.IO;
using System.Threading;

namespace MixMic;

// The helper, old executable and simulated update are all copies of this
// test binary in an isolated temporary directory. Never run the actual app.
internal static class UpdateRecoveryTests
{
    static int Main(string[] args)
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        if (Path.GetFileName(typeof(UpdateRecoveryTests).Assembly.Location) == "MixMic.exe")
        {
            if (Array.IndexOf(args, "--updated") >= 0)
                return File.ReadAllText(Path.Combine(root, "README.txt")) == "crash" ? 9 : 0;
            File.WriteAllText(Path.Combine(root, "restarted.txt"), "ok");
            return 0;
        }
        L.Set("en");
        string staged = Path.Combine(root, "files");
        Directory.CreateDirectory(Path.Combine(staged, "model"));
        string exe = typeof(UpdateRecoveryTests).Assembly.Location;
        foreach (string scenario in new[] { "crash", "clean" })
        {
            string target = Path.Combine(root, scenario);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(target, "README.txt"), "old");
            File.Copy(exe, Path.Combine(target, "MixMic.exe"));
            File.Copy(exe, Path.Combine(staged, "MixMic.exe"), true);
            File.WriteAllText(Path.Combine(staged, "MixMic.exe.config"), "<configuration/>");
            File.WriteAllText(Path.Combine(staged, "model", "fastenhancer_b_spec.onnx"), "sample");
            File.WriteAllText(Path.Combine(staged, "README.txt"), scenario);
            string error = null;
            int result = UpdateInstaller.Run(new[] { "--apply-update", int.MaxValue.ToString(), staged, target }, s => error = s);
            bool crash = scenario == "crash";
            if (result != (crash ? 1 : 0) || (error != null) != crash ||
                File.ReadAllText(Path.Combine(target, "README.txt")) != (crash ? "old" : "clean") ||
                File.Exists(Path.Combine(target, "MixMic.exe.config")) == crash ||
                (crash && !SpinWait.SpinUntil(() => File.Exists(Path.Combine(target, "restarted.txt")), 5000)))
                throw new Exception("Recovery failed for " + scenario + " " + error);
            Console.WriteLine("Update test passed: " + scenario);
        }
        return 0;
    }
}
