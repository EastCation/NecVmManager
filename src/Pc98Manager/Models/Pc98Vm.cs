using System.IO;
namespace Pc98Manager.Models;

/// <summary>
/// 一台 PC-98 虚拟机的可编辑配置，保存在虚拟机目录下的 vm.json 中。
/// 磁盘路径在内存中始终为绝对路径；写入 vm.json 时会转换为相对路径（若位于虚拟机目录内）。
/// 默认值对齐已验证可运行 Windows 2000 的 NP21W 配置（PC-9801VX / 40 倍频 / 128 MB /
/// Cirrus GD5430 PCI / PC-9801-86 / LGY-98）。
/// </summary>
public sealed class Pc98Vm
{
    public const string AcceleratorWhpx = "whpx";
    public const string AcceleratorSoftware = "software";

    public string Name { get; set; } = "新建 PC-98 虚拟机";
    public string Folder { get; set; } = "";

    // ---- 基本硬件与 CPU ----

    /// <summary>PC-9801VX / PC-9801VM / EPSON (PC-286)</summary>
    public string Model { get; set; } = "VX";

    /// <summary>SYSIOMSK=ff00（NP21/W 默认开启）</summary>
    public bool UsePc9821Io { get; set; } = true;

    /// <summary>基准时钟（clk_base，单位 Hz）</summary>
    public int ClockBase { get; set; } = 2457600;

    /// <summary>CPU 倍频（clk_mult）</summary>
    public int ClockMultiple { get; set; } = 40;

    /// <summary>CPU 加速方式：whpx（64 位 WHPX 硬件加速，默认）或 software（32 位软件模拟）</summary>
    public string Accelerator { get; set; } = AcceleratorWhpx;

    public bool UsesWhpx => string.Equals(Accelerator, AcceleratorWhpx, StringComparison.OrdinalIgnoreCase);

    public static string NormalizeAccelerator(string? value) =>
        string.Equals(value, AcceleratorWhpx, StringComparison.OrdinalIgnoreCase)
            ? AcceleratorWhpx
            : AcceleratorSoftware;

    /// <summary>扩展内存（ExMemory，单位 MB）</summary>
    public int MemoryMb { get; set; } = 128;

    /// <summary>DIP 开关状态（DIPswtch，3 字节十六进制）</summary>
    public string DipSwitch { get; set; } = "3e 73 7b";

    /// <summary>内存开关状态（MEMswtch，8 字节十六进制）</summary>
    public string MemSwitch { get; set; } = "48 05 04 00 01 00 00 6e";

    public bool ItfWork { get; set; } = true;
    public bool TimerFix { get; set; } = true;
    public bool WinNtFix { get; set; } = false;
    public bool ConstTsc { get; set; } = true;
    public bool AsyncCpu { get; set; } = false;
    public int CpuSpeed { get; set; } = 100;
    public int CpuFamily { get; set; } = 6;
    public int CpuModel { get; set; } = 7;
    public int CpuStepping { get; set; } = 2;

    /// <summary>CPUID 特性位（cpu_feat，十六进制写法，例如 3888113）</summary>
    public string CpuFeature { get; set; } = "3888113";

    /// <summary>FPU 类型（0=Berkeley SoftFloat 80 位，1=DOSBox 64 位，2=DOSBox 64 位 + INT64）</summary>
    public int FpuType { get; set; } = 0;

    // ---- 显示与图形加速 ----

    /// <summary>是否启用 Cirrus GD5430 图形加速板（USEGD5430）</summary>
    public bool UseGd5430 { get; set; } = true;

    /// <summary>GD5430 型号编号（GD5430TYPE，十进制，160 = A0 = PCI CL-GD5446）</summary>
    public int Gd5430Type { get; set; } = 160;

    public bool Gd5430FakeCursor { get; set; } = false;

    /// <summary>GRCG_EGC：0=无，1=GRCG，2=GRCG+，3=EGC</summary>
    public int GrcgEgc { get; set; } = 2;

    public bool Color16 { get; set; } = true;
    public bool UsePegcPlane { get; set; } = true;
    public bool GdcOver80 { get; set; } = true;
    public bool DispSync { get; set; } = true;
    public bool TextScan { get; set; } = true;
    public int DspClock { get; set; } = 1;

    /// <summary>VRAM 等待状态（VRAMwait，6 字节十六进制）</summary>
    public string VramWait { get; set; } = "01 01 06 01 08 01";

    // ---- 声音 ----

    /// <summary>SNDboard 的十六进制值，例如 04 = PC-9801-86</summary>
    public string SoundBoard { get; set; } = "04";

    public int SampleRate { get; set; } = 44100;
    public int LatencyMs { get; set; } = 150;
    public int BeepVolume { get; set; } = 3;
    public bool UseFmgen { get; set; } = true;
    public bool Fmgen55k { get; set; } = true;
    public int FmgenTaps { get; set; } = 41;

    public bool UseMpu98 { get; set; } = true;

    /// <summary>MPU-98 选项字节（optMPU98，十六进制，默认 82）</summary>
    public string Mpu98Option { get; set; } = "82";

    // ---- IDE / 光驱兼容性 ----

    public bool IdeBios { get; set; } = false;
    public bool AutoIdeBios { get; set; } = true;
    public int IdeRWait { get; set; } = 0;
    public int IdeWWait { get; set; } = 0;
    public int IdeMWait { get; set; } = 0;
    public bool CdAsync { get; set; } = false;
    public bool CdTrayCmd { get; set; } = false;
    public bool CdEcc { get; set; } = true;

    /// <summary>启动时传递 -f 进入全屏</summary>
    public bool Fullscreen { get; set; }

    public string Fdd1 { get; set; } = "";
    public string Fdd2 { get; set; } = "";
    public string Fdd3 { get; set; } = "";
    public string Fdd4 { get; set; } = "";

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
    public bool UseLgy98 { get; set; } = true;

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
