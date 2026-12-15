namespace Kt600Manager.Services;

public static class QemuOptions
{
    public static IReadOnlyList<(string Value, string Label)> CpuOptions { get; } = new List<(string, string)>
    {
        ("athlon-xp", "AMD Athlon XP 2500+（默认，TCG 推荐）"),
        ("host", "宿主 CPU（仅 WHPX 可用）"),
        ("qemu32", "QEMU32 通用 x86"),
        ("pentium3", "Pentium III"),
    };

    public static IReadOnlyList<(string Value, string Label)> AcceleratorOptions { get; } = new List<(string, string)>
    {
        ("tcg", "TCG 软件模拟（兼容性最好，默认）"),
        ("whpx", "WHPX 硬件加速（需要系统支持）"),
    };

    public static IReadOnlyList<(string Value, string Label)> BiosOptions { get; } = new List<(string, string)>
    {
        ("bios.bin", "传统 BIOS（bios.bin，推荐用于 Windows 2000/XP）"),
        ("OVMF-IA32.fd", "32 位 UEFI（OVMF-IA32.fd，用于 Linux EFI）"),
    };

    public static IReadOnlyList<(string Value, string Label)> VgaOptions { get; } = new List<(string, string)>
    {
        ("std", "标准 VGA（默认）"),
        ("voodoo3", "3dfx Voodoo3（使用 3k12sd.rom）"),
    };

    public static IReadOnlyList<(string Value, string Label)> DisplayOptions { get; } = new List<(string, string)>
    {
        ("sdl", "SDL（兼容性最好，默认）"),
        ("gtk", "GTK（刷新更平滑）"),
    };

    public static IReadOnlyList<(string Value, string Label)> AudioOptions { get; } = new List<(string, string)>
    {
        ("sdl", "SDL（默认）"),
        ("dsound", "DirectSound"),
        ("none", "无声（关闭音频输出）"),
    };

    public static IReadOnlyList<(string Value, string Label)> BootOptions { get; } = new List<(string, string)>
    {
        ("c", "硬盘优先 (c)"),
        ("dc", "光驱优先 (dc)，安装系统时使用"),
    };

    public static IReadOnlyList<(string Value, string Label)> RtcBaseOptions { get; } = new List<(string, string)>
    {
        ("localtime", "本地时间（跟随宿主，Windows 推荐）"),
        ("utc", "UTC 时间（跟随宿主）"),
        ("custom", "指定日期时间（base=<日期时间>）"),
    };

    public static IReadOnlyList<(string Value, string Label)> RtcClockOptions { get; } = new List<(string, string)>
    {
        ("host", "宿主系统时间 (host)"),
        ("rt", "宿主单调时钟 (rt)"),
        ("vm", "虚拟时钟 (vm)"),
    };

    public static IReadOnlyList<(string Value, string Label)> RtcDriftfixOptions { get; } = new List<(string, string)>
    {
        ("slew", "平滑追回漂移 (slew，推荐)"),
        ("none", "不修正 (none)"),
    };

    public static IReadOnlyList<string> ModemPorts { get; } = new List<string> { "COM1", "COM2", "COM3", "COM4" };

    public static IReadOnlyList<(string Value, string Label)> DiskFormatOptions { get; } = new List<(string, string)>
    {
        ("qcow2", "qcow2（动态增长，推荐）"),
        ("vpc", "VPC / VHD（动态增长）"),
        ("raw", "raw（固定大小）"),
    };

    public static IReadOnlyList<int> MemoryOptions { get; } = new List<int> { 128, 256, 384, 512, 768, 1024, 1536, 2048, 3072, 4096 };

    public static string LabelOf(IReadOnlyList<(string Value, string Label)> options, string? value)
    {
        foreach (var option in options)
        {
            if (string.Equals(option.Value, value, StringComparison.OrdinalIgnoreCase))
            {
                return option.Label;
            }
        }
        return value ?? "";
    }
}
