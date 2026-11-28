// Sarı Dolmuş setup program. Compiled by tools/make-installer.ps1 with the .NET Framework csc.exe that ships with
// Windows (C# 5: no string interpolation, no ?. operator). The game is embedded as the resource "game.zip".
//   SariDolmus_Kurulum_x.y.z.exe        window with a progress bar, then "start now?"
//   SariDolmus_Kurulum_x.y.z.exe /Q     silent (in-game updater): install, then start the game
//   SariDolmus_Kurulum_x.y.z.exe /QN    silent, without starting the game
// Installs per user (no admin): %LOCALAPPDATA%\Programs\SariDolmus, desktop + Start Menu shortcuts,
// an "Apps & features" entry whose uninstaller (UNINST.PS1) keeps the save (till and purchases).
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Setup
{
    const string Version = "__VERSION__";
    const int SizeKb = __SIZEKB__;
    const string App = "Sarı Dolmuş";

    static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\SariDolmus"); } }
    static string Exe { get { return Path.Combine(Dir, "SariDolmus.exe"); } }

    [STAThread]
    static int Main(string[] args)
    {
        bool quiet = false, noStart = false;
        foreach (var a in args)
        {
            if (a.Equals("/Q", StringComparison.OrdinalIgnoreCase) || a.Equals("/quiet", StringComparison.OrdinalIgnoreCase)) quiet = true;
            if (a.Equals("/QN", StringComparison.OrdinalIgnoreCase)) { quiet = true; noStart = true; }   // silent, do not start the game
        }
        if (quiet)
        {
            try { Install(null); if (!noStart) Process.Start(new ProcessStartInfo(Exe) { WorkingDirectory = Dir }); return 0; }
            catch (Exception e) { File.WriteAllText(Path.Combine(Path.GetTempPath(), "SariDolmus_kurulum_hata.txt"), e.ToString()); return 1; }
        }

        Application.EnableVisualStyles();
        var form = new Form { Text = App + " " + Version + " Kurulum", Width = 460, Height = 170, FormBorderStyle = FormBorderStyle.FixedDialog,
                              MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterScreen };
        try { form.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        var label = new Label { Text = App + " kuruluyor, lütfen bekle...", Left = 20, Top = 20, Width = 400 };
        var bar = new ProgressBar { Left = 20, Top = 55, Width = 400, Height = 22, Minimum = 0, Maximum = 100 };
        form.Controls.Add(label); form.Controls.Add(bar);
        Exception error = null;
        form.Shown += delegate
        {
            var t = new Thread(() =>
            {
                try { Install(p => form.BeginInvoke((Action)(() => bar.Value = Math.Min(100, p)))); }
                catch (Exception e) { error = e; }
                form.BeginInvoke((Action)(() => form.Close()));
            });
            t.IsBackground = true; t.Start();
        };
        Application.Run(form);

        if (error != null)
        {
            MessageBox.Show("Kurulum tamamlanamadı:\n" + error.Message, App + " Kurulum", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        var r = MessageBox.Show(App + " " + Version + " kuruldu.\nMasaüstündeki ve Başlat menüsündeki kısayolla oynayabilirsin.\n\nOyun şimdi başlatılsın mı?",
                                App + " Kurulum", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (r == DialogResult.Yes) Process.Start(new ProcessStartInfo(Exe) { WorkingDirectory = Dir });
        return 0;
    }

    static void Install(Action<int> progress)
    {
        // a running game (e.g. the updater just closed it) must be gone before files are replaced
        foreach (var p in Process.GetProcessesByName("SariDolmus"))
        {
            try { p.CloseMainWindow(); if (!p.WaitForExit(5000)) p.Kill(); p.WaitForExit(5000); } catch { }
        }
        if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
        Directory.CreateDirectory(Dir);

        using (var zipStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("game.zip"))
        using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Read))
        {
            int n = zip.Entries.Count, i = 0;
            foreach (var e in zip.Entries)
            {
                string dest = Path.GetFullPath(Path.Combine(Dir, e.FullName));
                if (!dest.StartsWith(Dir, StringComparison.OrdinalIgnoreCase)) continue;   // no paths outside the folder
                if (e.FullName.EndsWith("/") || e.FullName.EndsWith("\\")) Directory.CreateDirectory(dest);
                else { Directory.CreateDirectory(Path.GetDirectoryName(dest)); e.ExtractToFile(dest, true); }
                i++;
                if (progress != null && i % 20 == 0) progress(i * 95 / n);
            }
        }

        File.WriteAllText(Path.Combine(Dir, "UNINST.PS1"), Uninstaller, new UTF8Encoding(true));
        Shortcut(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Shortcut(Environment.GetFolderPath(Environment.SpecialFolder.Programs));

        using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SariDolmus"))
        {
            key.SetValue("DisplayName", App);
            key.SetValue("DisplayVersion", Version);
            key.SetValue("Publisher", App);
            key.SetValue("DisplayIcon", Exe + ",0");
            key.SetValue("InstallLocation", Dir);
            key.SetValue("UninstallString", "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + Path.Combine(Dir, "UNINST.PS1") + "\"");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", SizeKb, RegistryValueKind.DWord);
        }
        if (progress != null) progress(100);
    }

    static void Shortcut(string folder)
    {
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        dynamic shell = Activator.CreateInstance(t);
        dynamic lnk = shell.CreateShortcut(Path.Combine(folder, App + ".lnk"));
        lnk.TargetPath = Exe; lnk.WorkingDirectory = Dir; lnk.IconLocation = Exe + ",0"; lnk.Description = App;
        lnk.Save();
    }

    const string Uninstaller = @"Add-Type -AssemblyName System.Windows.Forms
$app = 'Sarı Dolmuş'; $dir = $PSScriptRoot
$r = [Windows.Forms.MessageBox]::Show(""$app kaldırılsın mı?`n(Kasadaki para ve satın alımların silinmez.)"", $app, 'YesNo', 'Question')
if ($r -ne 'Yes') { exit 0 }
Get-Process SariDolmus -ErrorAction SilentlyContinue | Stop-Process -Force
foreach ($folder in @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs'))) {
    Remove-Item (Join-Path $folder ""$app.lnk"") -Force -ErrorAction SilentlyContinue
}
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\SariDolmus' -Recurse -Force -ErrorAction SilentlyContinue
Start-Process cmd.exe -ArgumentList ""/c timeout /t 2 /nobreak >nul & rmdir /s /q `""$dir`"""" -WindowStyle Hidden
[Windows.Forms.MessageBox]::Show(""$app kaldırıldı."", $app, 'OK', 'Information') | Out-Null
";
}
