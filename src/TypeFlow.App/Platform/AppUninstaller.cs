using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using TypeFlow.App.UI;
using TypeFlow.Core.Models;

namespace TypeFlow.App.Platform;

internal static class AppUninstaller
{
    public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TypeFlow";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Type Flow";

    public static void Run(string[] args)
    {
        bool quiet = args.Any(a => string.Equals(a, "--quiet", StringComparison.OrdinalIgnoreCase));
        bool purgeData = args.Any(a => string.Equals(a, "--purge-data", StringComparison.OrdinalIgnoreCase));

        if (!quiet)
        {
            StudioTheme.ApplyPreference(ThemePreference.SystemDefault);
            using var dialog = new UninstallConfirmForm();
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            purgeData |= dialog.PurgeUserData;
        }

        string installDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "Type Flow");
        string startMenuShortcut = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            "Type Flow.lnk");
        string desktopShortcut = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "Type Flow.lnk");
        string userDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Type Flow");

        StopOtherInstances(installDir);
        RemoveRegistryCleanup();

        DeleteFileIfExists(startMenuShortcut);
        DeleteFileIfExists(desktopShortcut);

        if (purgeData)
        {
            TryDeleteDirectory(userDataDir);
        }

        string? currentBase = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        string targetDir = Path.TrimEndingDirectorySeparator(installDir);
        if (!string.IsNullOrEmpty(currentBase) &&
            string.Equals(currentBase, targetDir, StringComparison.OrdinalIgnoreCase))
        {
            ScheduleSelfDelete(targetDir);
        }
        else
        {
            TryDeleteDirectory(targetDir);
        }

        if (!quiet)
        {
            MessageBox.Show(
                "Type Flow has been uninstalled from your PC.",
                "Type Flow Uninstall",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    private static void StopOtherInstances(string installDir)
    {
        int currentPid = Environment.ProcessId;
        string targetExe = Path.Combine(installDir, "Type Flow.exe");

        foreach (var proc in Process.GetProcessesByName("Type Flow"))
        {
            try
            {
                if (proc.Id == currentPid) continue;
                string? procPath = null;
                try { procPath = proc.MainModule?.FileName; } catch { }
                if (procPath is null || string.Equals(procPath, targetExe, StringComparison.OrdinalIgnoreCase))
                {
                    proc.Kill();
                    proc.WaitForExit(3000);
                }
            }
            catch
            {
            }
            finally
            {
                proc.Dispose();
            }
        }
    }

    private static void RemoveRegistryCleanup()
    {
        try
        {
            using var runKey = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            runKey?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch
        {
        }

        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
        }
        catch
        {
        }
    }

    private static void DeleteFileIfExists(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
        }
    }

    private static void ScheduleSelfDelete(string targetDir)
    {
        try
        {
            string escaped = targetDir.Replace("\"", string.Empty);
            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c ping -n 2 127.0.0.1 >nul & rmdir /s /q \"{escaped}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            });
        }
        catch
        {
        }
    }

    private sealed class UninstallConfirmForm : Form
    {
        private readonly CheckBox _chkPurge;
        public bool PurgeUserData => _chkPurge.Checked;

        public UninstallConfirmForm()
        {
            Text = "Uninstall Type Flow";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(468, 250);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = StudioTheme.Bg;
            ForeColor = StudioTheme.Ink;
            Icon = TrayIconFactory.CreateIcon(TrayIconFactory.TrayVisualState.Ready);
            Padding = new Padding(18);
            DoubleBuffered = true;
            Paint += (_, e) => StudioTheme.PaintBackdrop(this, e.Graphics);

            var card = new StudioCard
            {
                Dock = DockStyle.Fill,
                Margin = Padding.Empty,
                Padding = new Padding(22),
                CornerRadius = 14f
            };

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = StudioTheme.CardBg
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var title = StudioTheme.CreateLabel("Uninstall Type Flow?", false, 17f, FontStyle.Bold, wrap: true);
            title.Font = StudioTheme.Display(17f, FontStyle.Bold);
            title.Margin = new Padding(0, 0, 0, 8);

            var desc = StudioTheme.CreateLabel(
                "This will close Type Flow, remove the application files, and delete its Start Menu and startup entries.",
                true, 9.1f, wrap: true);

            _chkPurge = new CheckBox
            {
                Text = "Also delete saved settings, API keys, history, and offline voice packs",
                ForeColor = StudioTheme.Ink2,
                BackColor = StudioTheme.CardBg,
                Font = StudioTheme.Ui(8.7f),
                AutoSize = true,
                Margin = new Padding(0, 8, 0, 12)
            };

            var btnRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                BackColor = StudioTheme.CardBg,
                Margin = Padding.Empty
            };

            var btnCancel = new StudioButton("Cancel") { Size = new Size(104, 36), Margin = Padding.Empty };
            btnCancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };

            var btnUninstall = new StudioButton("Uninstall", danger: true) { Size = new Size(124, 36), Margin = new Padding(0, 0, 10, 0) };
            btnUninstall.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };

            btnRow.Controls.Add(btnCancel);
            btnRow.Controls.Add(btnUninstall);

            stack.Controls.Add(title, 0, 0);
            stack.Controls.Add(desc, 0, 1);
            stack.Controls.Add(_chkPurge, 0, 2);
            stack.Controls.Add(btnRow, 0, 3);
            card.Controls.Add(stack);
            Controls.Add(card);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            StudioTheme.ApplyWindowChrome(this);
        }
    }
}
