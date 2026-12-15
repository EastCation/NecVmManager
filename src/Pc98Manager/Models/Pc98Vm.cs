using System.IO;
namespace Pc98Manager.Models;

/// <summary>
/// 一台 PC-98 虚拟机的可编辑配置，保存在虚拟机目录下的 vm.json 中。
/// 磁盘路径在内存中始终为绝对路径；写入 vm.json 时会转换为相对路径（若位于虚拟机目录内）。
/// </summary>
public sealed class Pc98Vm
{
    public string Name { get; set; } = "新建 PC-98 虚拟机";
    public string Folder { get; set; } = "";

    /// <summary>PC-9801VX / PC-9801VM / EPSON (PC-286)</summary>
    public string Model { get; set; } = "VX";

    /// <summary>SYSIOMSK=ff00（NP21/W 默认开启）</summary>
    public bool UsePc9821Io { get; set; } = true;

    public int ClockMultiple { get; set; } = 20;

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

    public Pc98Vm Clone()
    {
        return (Pc98Vm)MemberwiseClone();
    }

    public string GetConfigPath() => Path.Combine(Folder, "vm.np2cfg");
}
