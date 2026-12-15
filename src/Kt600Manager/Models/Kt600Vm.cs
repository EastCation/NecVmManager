using System.IO;
using System.Text.Json.Serialization;

namespace Kt600Manager.Models;

public sealed class SataDiskConfig
{
    public string Path { get; set; } = "";
    public string Format { get; set; } = "qcow2";

    public SataDiskConfig Clone() => new() { Path = Path, Format = Format };
}

/// <summary>
/// 一台 KT600 虚拟机（MoeRain C-KT600L）的配置，保存在虚拟机目录下的 vm.json 中。
/// 磁盘路径在内存中为绝对路径，写入 vm.json 时目录内的文件保存为相对路径。
/// </summary>
public sealed class Kt600Vm
{
    public string Name { get; set; } = "新建 KT600 虚拟机";
    public string Folder { get; set; } = "";

    public int MemoryMb { get; set; } = 512;

    /// <summary>athlon-xp / host / qemu32 / pentium3</summary>
    public string Cpu { get; set; } = "athlon-xp";

    /// <summary>tcg / whpx</summary>
    public string Accelerator { get; set; } = "tcg";

    /// <summary>bios.bin / OVMF-IA32.fd（Runtime 目录下的固件文件名）</summary>
    public string Bios { get; set; } = "bios.bin";

    /// <summary>std / voodoo3</summary>
    public string Vga { get; set; } = "std";

    /// <summary>sdl / gtk</summary>
    public string DisplayBackend { get; set; } = "sdl";

    /// <summary>sdl / dsound / none</summary>
    public string AudioBackend { get; set; } = "sdl";

    public bool Fullscreen { get; set; }

    public bool NetworkEnabled { get; set; } = true;

    /// <summary>VT8237 MC'97 占位 codec，关闭时使用 -M kt600,mc97=off</summary>
    public bool Mc97Enabled { get; set; } = true;

    public bool BatteryEnabled { get; set; } = true;
    public int BatteryCharge { get; set; } = 85;
    public bool BatteryCharging { get; set; } = true;

    public bool ModemEnabled { get; set; } = true;
    public string ModemComPort { get; set; } = "COM2";

    /// <summary>VT8237 内置 USB 控制器（关闭时使用 -M kt600,usb=off）及 USB 输入设备</summary>
    public bool UsbEnabled { get; set; } = true;
    public bool UsbTablet { get; set; } = true;
    public bool UsbMouse { get; set; }
    public bool UsbKeyboard { get; set; }

    /// <summary>Roland MPU-401 MIDI 接口（ISA，默认 0x330 / IRQ5）</summary>
    public bool Mpu401Enabled { get; set; }
    public int Mpu401Output { get; set; } = 0;

    /// <summary>VT8237 南桥内置 VT6420 SATA 控制器开关（关闭时使用 -M kt600,sata=off）</summary>
    public bool VtSataEnabled { get; set; } = true;
    /// <summary>VT8237 南桥内置 VT6420 SATA 控制器（id=sata）的 sata.0 / sata.1 两个端口</summary>
    public List<SataDiskConfig> VtSataDisks { get; set; } = CreateEmptyVtSata();

    /// <summary>Silicon Image SiI3114 4 口 SATA 控制器（id=sata2）</summary>
    public bool Sii3114Enabled { get; set; }
    /// <summary>可选的 SiI3114 启动 ROM（例如自备的 b5500.bin）</summary>
    public string Sii3114Rom { get; set; } = "";
    /// <summary>sata2.0 ~ sata2.3 四个 SATA 端口</summary>
    public List<SataDiskConfig> SataDisks { get; set; } = CreateEmptySata();

    /// <summary>utc / localtime / custom（指定日期时间）</summary>
    public string RtcBase { get; set; } = "localtime";

    /// <summary>RtcBase 为 custom 时使用的日期时间（yyyy-MM-ddTHH:mm:ss）</summary>
    public string RtcDateTime { get; set; } = "";

    /// <summary>host / rt / vm</summary>
    public string RtcClock { get; set; } = "host";

    /// <summary>slew / none</summary>
    public string RtcDriftfix { get; set; } = "slew";

    /// <summary>c = 硬盘优先，dc = 光驱优先</summary>
    public string BootOrder { get; set; } = "c";

    /// <summary>主硬盘（IDE #0）</summary>
    public string Hdd1 { get; set; } = "";
    public string Hdd1Format { get; set; } = "qcow2";

    /// <summary>第二硬盘（IDE #2）</summary>
    public string Hdd2 { get; set; } = "";
    public string Hdd2Format { get; set; } = "qcow2";

    /// <summary>光驱（IDE #1）</summary>
    public string Cdrom { get; set; } = "";

    public string ExtraArgs { get; set; } = "";

    public static List<SataDiskConfig> CreateEmptySata() =>
        Enumerable.Range(0, 4).Select(_ => new SataDiskConfig()).ToList();

    public static List<SataDiskConfig> CreateEmptyVtSata() =>
        Enumerable.Range(0, 2).Select(_ => new SataDiskConfig()).ToList();

    public void EnsureSataSlots()
    {
        SataDisks ??= CreateEmptySata();
        while (SataDisks.Count < 4)
        {
            SataDisks.Add(new SataDiskConfig());
        }
        if (SataDisks.Count > 4)
        {
            SataDisks.RemoveRange(4, SataDisks.Count - 4);
        }
    }

    public void EnsureVtSataSlots()
    {
        VtSataDisks ??= CreateEmptyVtSata();
        while (VtSataDisks.Count < 2)
        {
            VtSataDisks.Add(new SataDiskConfig());
        }
        if (VtSataDisks.Count > 2)
        {
            VtSataDisks.RemoveRange(2, VtSataDisks.Count - 2);
        }
    }

    [JsonIgnore]
    public bool AnySataDisk => SataDisks != null && SataDisks.Any(d => !string.IsNullOrWhiteSpace(d.Path));

    [JsonIgnore]
    public bool AnyVtSataDisk => VtSataDisks != null && VtSataDisks.Any(d => !string.IsNullOrWhiteSpace(d.Path));

    public Kt600Vm Clone()
    {
        var copy = (Kt600Vm)MemberwiseClone();
        copy.SataDisks = (SataDisks ?? CreateEmptySata()).Select(d => d.Clone()).ToList();
        copy.EnsureSataSlots();
        copy.VtSataDisks = (VtSataDisks ?? CreateEmptyVtSata()).Select(d => d.Clone()).ToList();
        copy.EnsureVtSataSlots();
        return copy;
    }
}
