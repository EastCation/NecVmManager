using System.IO;
using System.Text;
using Pc98Manager.Models;

namespace Pc98Manager.Services;

/// <summary>
/// 生成 Neko Project 21/W 的配置文件（UTF-16LE + BOM）。
/// NP21W 在退出时会重写该文件并保留未知键，因此每次启动前都从 vm.json 完整重建。
/// </summary>
public static class Np21Config
{
    public static string Build(Pc98Vm vm)
    {
        var sb = new StringBuilder();
        void Line(string key, string value) => sb.Append(key).Append('=').Append(value).Append("\r\n");

        sb.Append("[NekoProject21]\r\n");
        Line("pc_model", string.IsNullOrWhiteSpace(vm.Model) ? "VX" : vm.Model);
        Line("clk_base", "2457600");
        Line("clk_mult", Math.Clamp(vm.ClockMultiple, 1, 100).ToString());
        Line("ExMemory", Math.Clamp(vm.MemoryMb, 1, 230).ToString());
        Line("SYSIOMSK", vm.UsePc9821Io ? "ff00" : "0000");
        Line("FDD1FILE", vm.Fdd1 ?? "");
        Line("FDD2FILE", vm.Fdd2 ?? "");
        Line("HDD1FILE", vm.Hdd1 ?? "");
        Line("HDD2FILE", vm.Hdd2 ?? "");
        Line("HDD4FILE", vm.Hdd4 ?? "");
        Line("CD3_FILE", vm.Cdrom ?? "");
        Line("SCSIHDD0", vm.ScsiHdd0 ?? "");
        Line("SCSIHDD1", vm.ScsiHdd1 ?? "");
        Line("SCSIHDD2", vm.ScsiHdd2 ?? "");
        Line("SCSIHDD3", vm.ScsiHdd3 ?? "");
        Line("IDE1TYPE", "1");
        Line("IDE2TYPE", "1");
        Line("IDE3TYPE", "2");
        Line("IDE4TYPE", "1");
        Line("USELGY98", vm.UseLgy98 ? "true" : "false");
        if (vm.UseLgy98)
        {
            Line("LGY98_IO", ParseHexWord(vm.Lgy98Io, 0x10D0).ToString());
            Line("LGY98IRQ", Math.Clamp(ParseDec(vm.Lgy98Irq, 5), 0, 15).ToString());
            Line("LGY98MAC", NormalizeMac(vm.Lgy98Mac));
        }
        Line("SNDboard", NormalizeSoundBoard(vm.SoundBoard));
        Line("SampleHz", Math.Clamp(vm.SampleRate, 8000, 192000).ToString());
        Line("Latencys", "150");
        Line("USE_BIOS", "true");
        Line("SVFDFILE", "false");
        Line("SVHDDFILE", "false");
        Line("SVCDFILE", "false");
        return sb.ToString();
    }

    public static void Write(Pc98Vm vm, string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        File.WriteAllText(path, Build(vm), new UnicodeEncoding(bigEndian: false, byteOrderMark: true));
    }

    private static string NormalizeSoundBoard(string? value)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }
        if (int.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var v))
        {
            return (v & 0xff).ToString("x2");
        }
        return "04";
    }

    /// <summary>把 0x10D0、10D0 等写法解析为 16 位十六进制数。</summary>
    public static int ParseHexWord(string? value, int defaultValue)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }
        return int.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var v)
            ? (v & 0xffff)
            : defaultValue;
    }

    public static int ParseDec(string? value, int defaultValue)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return int.TryParse(text[2..], System.Globalization.NumberStyles.HexNumber, null, out var hx) ? hx : defaultValue;
        }
        return int.TryParse(text, out var v) ? v : defaultValue;
    }

    /// <summary>
    /// 将 MAC 地址规范化为 NP21W 配置文件使用的空格分隔十六进制字节，例如 "00 00 00 00 00 01"。
    /// </summary>
    public static bool TryNormalizeMac(string? value, out string normalized)
    {
        var hex = new StringBuilder();
        foreach (var c in (value ?? ""))
        {
            if (Uri.IsHexDigit(c))
            {
                hex.Append(c);
            }
            else if (c != ' ' && c != ':' && c != '-' && c != '.')
            {
                normalized = "";
                return false;
            }
        }
        if (hex.Length != 12)
        {
            normalized = "";
            return false;
        }
        var bytes = new List<string>();
        for (var i = 0; i < 12; i += 2)
        {
            bytes.Add(hex.ToString(i, 2).ToLowerInvariant());
        }
        normalized = string.Join(' ', bytes);
        return true;
    }

    public static string NormalizeMac(string? value)
    {
        return TryNormalizeMac(value, out var normalized) ? normalized : "00 00 00 00 00 01";
    }

    public static IReadOnlyList<(string Value, string Label)> SoundBoardOptions { get; } = new List<(string, string)>
    {
        ("00", "无声"),
        ("01", "PC-9801-14"),
        ("02", "PC-9801-26K"),
        ("04", "PC-9801-86（默认）"),
        ("06", "PC-9801-26K + 86"),
        ("08", "PC-9801-118"),
        ("14", "PC-9801-86 + Chibi-oto"),
        ("20", "Speak Board"),
        ("40", "Spark Board"),
        ("41", "Sound Blaster 16"),
        ("44", "PC-9801-86 + SB16"),
        ("47", "PC-9801-26K + SB16"),
        ("60", "Mate-X PCM"),
    };

    public static IReadOnlyList<(string Value, string Label)> ModelOptions { get; } = new List<(string, string)>
    {
        ("VX", "PC-9801VX（默认）"),
        ("VM", "PC-9801VM"),
        ("EPSON", "EPSON PC-286"),
    };

    public static IReadOnlyList<(string Value, string Label)> AcceleratorOptions { get; } = new List<(string, string)>
    {
        (Pc98Vm.AcceleratorWhpx, "WHPX 硬件加速（64 位，推荐）"),
        (Pc98Vm.AcceleratorSoftware, "软件模拟（32 位，兼容模式）"),
    };
}
