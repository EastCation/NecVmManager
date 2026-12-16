using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Pc98Manager.Services;

public sealed class ManagerSettings
{
    public string VmRoot { get; set; } = "VMs";
}

/// <summary>
/// 管理器的固定路径。运行时目录固定为 Manager.exe 同级的 Runtime 目录。
/// </summary>
public static class AppPaths
{
    public const string ManagerTitle = "PC-98 虚拟机管理器";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string AppRoot { get; } = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    public static string RuntimeDir => Path.Combine(AppRoot, "Runtime");
    /// <summary>32 位软件模拟版 NP21W</summary>
    public static string RuntimeExe => Path.Combine(RuntimeDir, "np21w.exe");
    /// <summary>64 位 WHPX 加速版 NP21W 所在目录（同目录放置 64 位 NVL.DLL）</summary>
    public static string RuntimeX64Dir => Path.Combine(RuntimeDir, "x64");
    public static string RuntimeWhpxExe => Path.Combine(RuntimeX64Dir, "np21w.exe");
    public static string SettingsFile => Path.Combine(AppRoot, "manager.json");
    public static string DefaultVmRoot => Path.Combine(AppRoot, "VMs");

    public static string VmRoot { get; private set; } = DefaultVmRoot;

    public static void LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsFile))
            {
                var settings = JsonSerializer.Deserialize<ManagerSettings>(File.ReadAllText(SettingsFile), JsonOptions);
                if (settings != null && !string.IsNullOrWhiteSpace(settings.VmRoot))
                {
                    VmRoot = ResolveVmRoot(settings.VmRoot);
                }
            }
        }
        catch
        {
            VmRoot = DefaultVmRoot;
        }

        try
        {
            Directory.CreateDirectory(VmRoot);
        }
        catch
        {
            // 错误会在界面状态栏中提示
        }
    }

    public static void SaveSettings()
    {
        try
        {
            var stored = VmRoot;
            // 默认位置使用相对路径，便于整体移动应用目录
            if (string.Equals(Path.GetFullPath(VmRoot), Path.GetFullPath(DefaultVmRoot), StringComparison.OrdinalIgnoreCase))
            {
                stored = "VMs";
            }
            var settings = new ManagerSettings { VmRoot = stored };
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(settings, JsonOptions), new UTF8Encoding(false));
        }
        catch
        {
            // 设置写入失败不影响使用
        }
    }

    public static void SetVmRoot(string path)
    {
        VmRoot = ResolveVmRoot(path);
        Directory.CreateDirectory(VmRoot);
        SaveSettings();
    }

    private static string ResolveVmRoot(string root)
    {
        if (!Path.IsPathRooted(root))
        {
            root = Path.Combine(AppRoot, root);
        }
        return Path.GetFullPath(root);
    }
}
