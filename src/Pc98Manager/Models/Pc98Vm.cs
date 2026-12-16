using System.IO;
namespace Pc98Manager.Models;

/// <summary>
/// 一台 PC-98 虚拟机的可编辑配置，保存在虚拟机目录下的 vm.json 中。
/// 磁盘路径在内存中始终为绝对路径；写入 vm.json 时会转换为相对路径（若位于虚拟机目录内）。
/// </summary>
public sealed class Pc98Vm
{
    public const string AcceleratorWhpx = "whpx";
    public const string AcceleratorSoftware = "software";

    public string Name { get; set; } = "新建 PC-98 虚拟机";
    public string Folder { get; set; } = "";

    /// <summary>PC-9801VX / PC-9801VM / EPSON (PC-286)</summary>
    public string Model { get; set; } = "VX";

    /// <summary>SYSIOMSK=ff00（NP21/W 默认开启）</summary>
    public bool UsePc9821Io { get; set; } = true;

    public int ClockMultiple { get; set; } = 20;

    /// <summary>CPU 加速方式：whpx（64 位 WHPX 硬件加速，默认）或 software（32 位软件模拟）</summary>
    public string Accelerator { get; set; } = AcceleratorWhpx;

    public bool UsesWhpx => string.Equals(Accelerator, AcceleratorWhpx, StringComparison.OrdinalIgnoreCase);

    public static string NormalizeAccelerator(string? value) =>
        string.Equals(value, AcceleratorWhpx, StringComparison.OrdinalIgnoreCase)
            ? AcceleratorWhpx
            : AcceleratorSoftware;

    /// <summary>扩展内存（ExMemory，单位 MB）</summary>
    public int MemoryMb { get; set; } = 13;

    /// <summary>SNDboard 的十六进制值，例如 04 = PC-9801-86</summary>
    public string SoundBoard { get; set; } = "04";

    public int SampleRate { get; set; } = 44100;

    /// <summary>启动时传递 -f 进入全屏</summary>
    public bool Fullscreen { get; set; }

    public string Fdd1 { get; set; } = "";
    public string Fdd2 { get; set; } = "";

    /// <summary>IDE #0 硬盘（HDD1FILE）</summary>
    public string Hdd1 { get; set; } = "";

    /// <summary>IDE #1 硬盘（HDD2FILE）</summary>
    public string Hdd2 { get; set; } = "";

    /// <summary>IDE #3 硬盘（HDD4FILE）</summary>
    public string Hdd4 { get; set; } = "";

    /// <summary>IDE #2 光驱（CD3_FILE）</summary>
    public string Cdrom { get; set; } = "";

    /// <summary>SCSI #0 硬盘（SCSIHDD0）</summary>
    public string ScsiHdd0 { get; set; } = "";

    /// <summary>SCSI #1 硬盘（SCSIHDD1）</summary>
    public string ScsiHdd1 { get; set; } = "";

    /// <summary>SCSI #2 硬盘（SCSIHDD2）</summary>
    public string ScsiHdd2 { get; set; } = "";

    /// <summary>SCSI #3 硬盘（SCSIHDD3）</summary>
    public string ScsiHdd3 { get; set; } = "";

    /// <summary>是否启用 LGY-98 网卡（USELGY98）</summary>
    public bool UseLgy98 { get; set; }

    /// <summary>LGY-98 I/O 基址（十六进制字符串，例如 10D0）</summary>
    public string Lgy98Io { get; set; } = "10D0";

    /// <summary>LGY-98 IRQ（0-15，0 表示使用默认值）</summary>
    public string Lgy98Irq { get; set; } = "5";

    /// <summary>LGY-98 MAC 地址（6 字节十六进制）</summary>
    public string Lgy98Mac { get; set; } = "00 00 00 00 00 01";

    public Pc98Vm Clone()
    {
        return (Pc98Vm)MemberwiseClone();
    }

    public string GetConfigPath() => Path.Combine(Folder, "vm.np2cfg");
}
