using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class Toolbox : Form
{
    private const string Marker = "Jx3 Desktop Toolbox";
    private const string LegacyMarker = "Jx3 只读文件 - 由 Jx3 目录管理工具创建";
    private readonly TextBox log = new TextBox();
    private readonly Button restart;
    private event Action RefreshGamePanels;
    private const string SettingsKey = @"HKEY_CURRENT_USER\Software\DesktopToolbox";
    private bool busy;

    [STAThread]
    private static void Main()
    {
        bool firstInstance;
        using (var instance = new Mutex(true, @"Local\DesktopToolbox_ef98c0d0_0fef_45a3_aa1c_67fcbc9b87aa", out firstInstance))
        {
            if (!firstInstance) return;

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Toolbox());
            }
            finally
            {
                instance.ReleaseMutex();
            }
        }
    }

    private Toolbox()
    {
        Text = "桌面工具箱";
        ClientSize = new Size(610, 600);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        Font = new Font("Microsoft YaHei UI", 10);
        BackColor = Color.FromArgb(241, 245, 249);

        var hub = new GroupBox { Text = "罗技 G HUB", Location = new Point(18, 12), Size = new Size(574, 106) };
        restart = MakeButton(hub, "重启 G HUB", 15, 62, 145);
        var hubInput = AddDirectoryInput(hub, "HubDirectory", DefaultHubDirectory(), ResolveHubDirectory);
        hubInput.TextChanged += delegate { RefreshStatus(); };
        RefreshGamePanels += delegate { restart.Enabled = !busy && ResolveHubDirectory(hubInput.Text) != null; };
        restart.Click += async delegate
        {
            string folder = ResolveHubDirectory(hubInput.Text);
            await Run("重启 G HUB", () => RestartHub(folder));
        };
        Controls.Add(hub);

        AddGamePanel("剑网三", Path.Combine(Path.GetTempPath(), "Jx3"), 126, true);
        AddGamePanel("剑网三无界", "", 274, false);

        Controls.Add(new Label { Text = "操作日志", AutoSize = true, Location = new Point(18, 426) });
        log.SetBounds(18, 453, 574, 128);
        log.Multiline = true;
        log.ReadOnly = true;
        log.ScrollBars = ScrollBars.Vertical;
        log.BackColor = Color.White;
        Controls.Add(log);

        FormClosing += delegate(object sender, FormClosingEventArgs args) { args.Cancel = busy; };
        RefreshStatus();
    }

    private void AddGamePanel(string name, string target, int top, bool allowLegacy)
    {
        var game = new GroupBox { Text = name + "开屏广告", Location = new Point(18, top), Size = new Size(574, 134) };
        Func<string, string> resolve = allowLegacy
            ? (Func<string, string>)ResolveDesktopTarget : ResolveWujieTarget;
        var directoryInput = AddDirectoryInput(game, allowLegacy ? "Jx3Directory" : "WujieDirectory",
            target, input =>
            {
                string resolved = resolve(input);
                return resolved != null && Directory.Exists(Path.GetDirectoryName(resolved)) ? resolved : null;
            });
        var status = new Label { Location = new Point(15, 55), Size = new Size(540, 22), AutoEllipsis = true };
        game.Controls.Add(status);
        var enable = MakeButton(game, "阻止开屏广告", 15, 87, 145);
        var restore = MakeButton(game, "恢复默认行为", 171, 87, 145);
        MakeButton(game, "刷新状态", 327, 87, 110).Click += delegate { RefreshStatus(); };
        directoryInput.TextChanged += delegate { RefreshStatus(); };
        Func<string> selectedTarget = () => resolve(directoryInput.Text);
        enable.Click += async delegate
        {
            string selected = selectedTarget();
            await Run(name + " · 阻止开屏广告", () => EnableBlock(selected, allowLegacy));
        };
        restore.Click += async delegate
        {
            string selected = selectedTarget();
            await Run(name + " · 恢复默认行为", () => Restore(selected, allowLegacy));
        };
        RefreshGamePanels += () => RefreshGamePanel(selectedTarget(), allowLegacy, status, enable, restore);
        Controls.Add(game);
    }

    private TextBox AddDirectoryInput(Control panel, string key, string defaultPath, Func<string, string> validate)
    {
        var input = new TextBox { Location = new Point(15, 26), Size = new Size(429, 25),
            AccessibleName = panel.Text + "目录", Text = defaultPath };
        try { input.Text = Registry.GetValue(SettingsKey, key, defaultPath) as string ?? defaultPath; }
        catch (Exception error) { Append("无法读取已保存目录。 " + error.Message); }
        panel.Controls.Add(input);

        var save = MakeButton(panel, "保存目录", 453, 23, 102);
        save.Height = 30;
        save.Click += delegate
        {
            string resolved = validate(input.Text);
            if (resolved == null)
            {
                Append("目录无效或缺少所需文件。 " + input.Text);
                return;
            }
            try
            {
                Registry.SetValue(SettingsKey, key, resolved);
                input.Text = resolved;
                Append("已保存目录。 " + resolved);
            }
            catch (Exception error) { Append("保存目录失败。 " + error.Message); }
        };
        RefreshGamePanels += delegate { input.Enabled = save.Enabled = !busy; };
        return input;
    }

    private static string NormalizeDirectory(string input)
    {
        string path = input.Trim().Trim('"').Trim();
        if (path.Length < 3 || !char.IsLetter(path[0]) || path[1] != ':' ||
            (path[2] != Path.DirectorySeparatorChar && path[2] != '/'))
            return null;

        try
        {
            path = Path.GetFullPath(path);
            return path.Length == Path.GetPathRoot(path).Length ? path : path.TrimEnd(Path.DirectorySeparatorChar, '/');
        }
        catch (ArgumentException) { }
        catch (IOException) { }
        catch (NotSupportedException) { }
        return null;
    }

    private static string ResolveHubDirectory(string input)
    {
        string path = NormalizeDirectory(input);
        return path != null && File.Exists(Path.Combine(path, "lghub.exe")) ? path : null;
    }

    private static string ResolveDesktopTarget(string input)
    {
        string path = NormalizeDirectory(input);
        if (path == null) return null;
        return string.Equals(Path.GetFileName(path), "Jx3", StringComparison.OrdinalIgnoreCase)
            ? path : Path.Combine(path, "Jx3");
    }

    private static string ResolveWujieTarget(string input)
    {
        string path = NormalizeDirectory(input);
        if (path == null) return null;
        if (string.Equals(Path.GetFileName(path), "vk_mb", StringComparison.OrdinalIgnoreCase))
            return Path.Combine(path, "temp");
        if (string.Equals(Path.GetFileName(path), "temp", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Path.GetFileName(Path.GetDirectoryName(path)), "vk_mb", StringComparison.OrdinalIgnoreCase))
            return path;
        return null;
    }

    private static Button MakeButton(Control parent, string title, int x, int y, int width)
    {
        var button = new Button { Text = title, Location = new Point(x, y), Size = new Size(width, 34) };
        parent.Controls.Add(button);
        return button;
    }

    private async Task Run(string action, Action operation)
    {
        if (busy) return;
        busy = true;
        RefreshStatus();
        Append(action + "…");
        try
        {
            await Task.Run(operation);
            Append(action + "完成。");
        }
        catch (Exception error) { Append("操作未完成。 " + error.Message); }
        finally
        {
            busy = false;
            RefreshStatus();
        }
    }

    private void Append(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action<string>(Append), message);
            return;
        }
        log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
    }

    private static bool IsBlockFile(string target, bool allowLegacy)
    {
        if (!File.Exists(target)) return false;
        var attributes = File.GetAttributes(target);
        if ((attributes & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != FileAttributes.ReadOnly)
            return false;
        using (var reader = new StreamReader(target, Encoding.UTF8))
        {
            var prefix = new char[LegacyMarker.Length];
            int count = reader.ReadBlock(prefix, 0, prefix.Length);
            string text = new string(prefix, 0, count);
            return text == Marker || (allowLegacy && text == LegacyMarker);
        }
    }

    private void RefreshStatus()
    {
        RefreshGamePanels();
    }

    private void RefreshGamePanel(string target, bool allowLegacy, Label status, Button enable, Button restore)
    {
        enable.Enabled = restore.Enabled = false;
        if (busy) return;
        try
        {
            if (target == null)
            {
                status.Text = allowLegacy ? "请输入临时目录或 Jx3 的完整路径" : "请输入 vk_mb 或其下 temp 的完整路径";
                return;
            }
            if (!Directory.Exists(Path.GetDirectoryName(target)))
            {
                status.Text = "找不到目标所在目录";
                return;
            }
            string backup = target + ".ToolboxBackup";
            bool blocked = IsBlockFile(target, allowLegacy);
            bool file = File.Exists(target);
            bool directory = Directory.Exists(target);
            bool hasBackup = Directory.Exists(backup);
            status.Text = blocked ? "已启用广告拦截" : file ? "存在未识别的同名文件" :
                directory ? "检测到广告缓存目录" : "广告拦截未启用";
            if (hasBackup) status.Text += " · 已有缓存备份";
            enable.Enabled = !file && !(directory && hasBackup);
            restore.Enabled = blocked || (hasBackup && !file && !directory);
        }
        catch (Exception error) { status.Text = "读取状态失败。 " + error.Message; }
    }

    private void EnableBlock(string target, bool allowLegacy)
    {
        string backup = target + ".ToolboxBackup";
        if (IsBlockFile(target, allowLegacy)) return;
        if (File.Exists(target)) throw new IOException("Jx3 路径已有同名文件。");
        bool moved = false;
        bool created = false;
        try
        {
            if (Directory.Exists(target))
            {
                if ((File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Jx3 缓存路径指向另一个位置。");
                Directory.Move(target, backup);
                moved = true;
                Append("已备份原缓存目录。");
            }
            using (var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                byte[] content = Encoding.UTF8.GetBytes(Marker);
                stream.Write(content, 0, content.Length);
            }
            File.SetAttributes(target, File.GetAttributes(target) | FileAttributes.ReadOnly);
            if (!IsBlockFile(target, allowLegacy)) throw new IOException("无法确认只读占位文件。");
        }
        catch
        {
            if (created && File.Exists(target))
            {
                File.SetAttributes(target, File.GetAttributes(target) & ~FileAttributes.ReadOnly);
                File.Delete(target);
            }
            if (moved && !File.Exists(target) && !Directory.Exists(target))
                Directory.Move(backup, target);
            throw;
        }
    }

    private void Restore(string target, bool allowLegacy)
    {
        string backup = target + ".ToolboxBackup";
        if (IsBlockFile(target, allowLegacy))
        {
            var attributes = File.GetAttributes(target);
            File.SetAttributes(target, attributes & ~FileAttributes.ReadOnly);
            try { File.Delete(target); }
            catch
            {
                if (File.Exists(target)) File.SetAttributes(target, attributes);
                throw;
            }
            Append("已移除只读占位文件。");
        }
        if (Directory.Exists(backup))
        {
            Directory.Move(backup, target);
            Append("已恢复原缓存目录。");
        }
    }

    private static string DefaultHubDirectory()
    {
        string programFiles = Environment.GetEnvironmentVariable("ProgramW6432") ??
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return Path.Combine(programFiles, "LGHUB");
    }

    private void RestartHub(string folder)
    {
        if (folder == null)
            throw new DirectoryNotFoundException("请输入包含 lghub.exe 的安装目录。");
        if (!File.Exists(Path.Combine(folder, "lghub.exe")))
            throw new FileNotFoundException("未在所选目录找到 G HUB。 " + folder);

        string[] names = { "lghub", "lghub_agent", "lghub_updater" };
        foreach (string name in names)
        {
            using (var kill = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                Arguments = "/F /T /IM " + name + ".exe",
                UseShellExecute = false,
                CreateNoWindow = true
            }))
            {
                kill.WaitForExit();
                if (kill.ExitCode == 0) Append("已关闭 " + name + ".exe");
                else
                {
                    var remaining = Process.GetProcessesByName(name);
                    foreach (var process in remaining) process.Dispose();
                    if (remaining.Length > 0) throw new InvalidOperationException("无法关闭 " + name + ".exe。请检查运行权限。");
                }
            }
        }

        Thread.Sleep(1000);
        StartHubPart(folder, "lghub_updater.exe");
        Thread.Sleep(2000);
        StartHubPart(folder, "lghub_agent.exe");
        Thread.Sleep(3000);
        StartHubPart(folder, "lghub.exe");
    }

    private void StartHubPart(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        if (!File.Exists(path))
        {
            if (name == "lghub.exe") throw new FileNotFoundException("找不到 " + path);
            Append("找不到 " + name + "，已跳过。");
            return;
        }
        using (Process.Start(new ProcessStartInfo { FileName = path, WorkingDirectory = folder, UseShellExecute = true })) { }
        Append("已请求启动 " + name);
    }
}
