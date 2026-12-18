using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace MixMic;

// The helper runs from a private temporary directory so the installed executable
// is no longer locked when it is replaced.
internal static class UpdateInstaller
{
	private static readonly string[] PackageFiles =
	{
		"MixMic.exe.config", @"model\fastenhancer_b_spec.onnx",
		"LICENSE.txt", "THIRD-PARTY-NOTICES.txt", "README.txt", "MixMic.exe"
	};

	private static string Quote(string value)
	{
		// Windows command line quoting, including trailing backslashes.
		int trailing = value.Length - value.TrimEnd('\\').Length;
		return "\"" + value.Replace("\"", "\\\"") + new string('\\', trailing) + "\"";
	}

	public static void Start(string staged, string target, bool tray, bool vr)
	{
		string root = Directory.GetParent(staged).FullName;
		string helper = Path.Combine(root, "MixMicInstaller.exe");
		File.Copy(Path.Combine(target, "MixMic.exe"), helper, false);
		string config = Path.Combine(target, "MixMic.exe.config");
		if (File.Exists(config)) File.Copy(config, helper + ".config", false);
		var info = new ProcessStartInfo(helper,
			"--apply-update " + Process.GetCurrentProcess().Id + " " + Quote(staged) + " " + Quote(target)
			+ (tray ? " --tray" : "") + (vr ? " --vr" : ""))
		{
			UseShellExecute = false,
			WorkingDirectory = root,
			CreateNoWindow = true
		};
		if (Process.Start(info) == null) throw new IOException("Unable to start update helper.");
	}

	public static int Run(string[] args)
	{
		string target = null;
		bool tray = Array.IndexOf(args, "--tray") >= 0;
		bool vr = Array.IndexOf(args, "--vr") >= 0;
		string backup = null;
		bool parentClosed = false;
		var replaced = new List<string>();
		var added = new List<string>();
		try
		{
			int index = Array.IndexOf(args, "--apply-update");
			if (index < 0 || index + 3 >= args.Length || !int.TryParse(args[index + 1], out int pid))
				throw new IOException("Invalid update arguments.");
			string staged = Path.GetFullPath(args[index + 2]);
			target = Path.GetFullPath(args[index + 3]);
			string helperDir = Path.GetDirectoryName(typeof(UpdateInstaller).Assembly.Location);
			string tempRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\') + "\\";
			if (!helperDir.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase)
				|| !Path.GetFileName(helperDir).StartsWith("MixMic-update-", StringComparison.Ordinal)
				|| !string.Equals(staged, Path.Combine(helperDir, "files"), StringComparison.OrdinalIgnoreCase)
				|| !File.Exists(Path.Combine(target, "MixMic.exe")))
				throw new IOException("Invalid update location.");
			foreach (string name in new[] { "MixMic.exe", "MixMic.exe.config", @"model\fastenhancer_b_spec.onnx" })
				if (!File.Exists(Path.Combine(staged, name))) throw new IOException("Incomplete update.");

			// Wait for the process that requested the update to release its files.
			try
			{
				using (Process parent = Process.GetProcessById(pid))
				{
					if (!string.Equals(parent.MainModule.FileName, Path.Combine(target, "MixMic.exe"), StringComparison.OrdinalIgnoreCase))
						throw new IOException("Unexpected parent process.");
					if (!parent.WaitForExit(60000)) throw new IOException("MixMic did not close in time.");
				}
			}
			catch (ArgumentException) { }
			parentClosed = true;

			backup = Path.Combine(target, ".mixmic-update-" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(backup);
			// Replace the executable last. Backup files stay on the same volume.
			foreach (string name in PackageFiles)
			{
				string source = Path.Combine(staged, name);
				if (!File.Exists(source)) continue;
				string dest = Path.Combine(target, name);
				string saved = Path.Combine(backup, name);
				Directory.CreateDirectory(Path.GetDirectoryName(dest));
				if (File.Exists(dest))
				{
					Directory.CreateDirectory(Path.GetDirectoryName(saved));
					File.Move(dest, saved);
					replaced.Add(name);
				}
				else added.Add(name);
				File.Copy(source, dest, false);
			}
			Process.Start(new ProcessStartInfo(Path.Combine(target, "MixMic.exe"),
				"--updated" + (tray ? " --tray" : "") + (vr ? " --vr" : ""))
			{ UseShellExecute = false, WorkingDirectory = target });
			try { Directory.Delete(backup, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
			return 0;
		}
		catch (Exception ex)
		{
			var rollbackErrors = new List<string>();
			if (backup != null && target != null)
			{
				foreach (string name in added)
				{
					try { File.Delete(Path.Combine(target, name)); }
					catch (Exception e) { rollbackErrors.Add(e.Message); }
				}
				foreach (string name in replaced)
				{
					try
					{
						string dest = Path.Combine(target, name);
						if (File.Exists(dest)) File.Delete(dest);
						File.Move(Path.Combine(backup, name), dest);
					}
					catch (Exception e) { rollbackErrors.Add(e.Message); }
				}
			}
			string details = rollbackErrors.Count == 0 ? "" : "\n" + L.T("Sauvegarde", "Backup") + " " + backup + "\n" + string.Join("\n", rollbackErrors);
			MessageBox.Show(L.T("La mise à jour a échoué.", "The update failed.") + "\n" + ex.Message + details,
				"MixMic", MessageBoxButtons.OK, MessageBoxIcon.Error);
			if (parentClosed && target != null && File.Exists(Path.Combine(target, "MixMic.exe")))
			{
				try { Process.Start(new ProcessStartInfo(Path.Combine(target, "MixMic.exe"), (tray ? "--tray " : "") + (vr ? "--vr" : ""))
					{ UseShellExecute = false, WorkingDirectory = target }); }
				catch (Exception) { }
			}
			return 1;
		}
	}
}
