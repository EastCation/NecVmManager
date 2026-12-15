using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Kt600Manager.Services;

public sealed class ManagerSettings
{
    public string VmRoot { get; set; } = "VMs";
}

/// <summary>
/// 管理器的固定路径。模拟器运行时固定位于 Manager.exe 同级的 Runtime 目录。
/// </summary>
public static class AppPaths
{
    public const string ManagerTitle = "KT600 虚拟机管理器";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string AppRoot { get; } = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    public static string RuntimeDir => Path.Combine(AppRoot, "Runtime");
    public static string QemuExe => Path.Combine(RuntimeDir, "qemu-system-x86_64.exe");
    public static string QemuImgExe => Path.Combine(RuntimeDir, "qemu-img.exe");
    public static string PcBiosDir => Path.Combine(RuntimeDir, "pc-bios");
    public static string VoodooRom => Path.Combine(RuntimeDir, "3k12sd.rom");
    public static string SettingsFile => Path.Combine(AppRoot, "manager.json");
    public static string DefaultVmRoot => Path.Combine(AppRoot, "VMs");

    public static string VmRoot { get; private set; } = DefaultVmRoot;

    public static string BiosPath(string bios)
    {
        var name = string.IsNullOrWhiteSpace(bios) ? "bios.bin" : Path.GetFileName(bios);
        return Path.Combine(RuntimeDir, name);
    }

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
            // 错误会在状态栏中提示
        }
    }

    public static void SaveSettings()
    {
        try
        {
            var stored = VmRoot;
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

    private static string ResolveVmRoot(string root)
    {
        if (!Path.IsPathRooted(root))
        {
            root = Path.Combine(AppRoot, root);
        }
        return Path.GetFullPath(root);
    }
}
