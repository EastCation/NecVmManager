using System.Globalization;
using System.IO;
using System.Text;
using Pc98Manager.Models;

namespace Pc98Manager.Services;

/// <summary>
/// 生成并导入 Neko Project 21/W 的配置文件（UTF-16LE + BOM）。
/// 管理器每次启动前都从 vm.json 完整重建配置文件，并显式写出主要硬件与兼容性选项，
/// 避免依赖 NP21W 编译时的内置默认值。
/// </summary>
public static class Np21Config
{
    private const string SectionName = "NekoProject21";
    private const string DefaultDipSwitch = "3e 73 7b";
    private const string DefaultMemSwitch = "48 05 04 00 01 00 00 6e";
    private const string DefaultVramWait = "01 01 06 01 08 01";

    public static string Build(Pc98Vm vm)
    {
        var sb = new StringBuilder();
        void Line(string key, string value) => sb.Append(key).Append('=').Append(value).Append("\r\n");
        static string B(bool value) => value ? "true" : "false";
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

        sb.Append("[NekoProject21]\r\n");

        // 宿主驱动器与基本机型
        Line("use_hdrv", "true");
        Line("hdrvroot", "");
        Line("hdrv_acc", "0");
        Line("usehdrvn", "false");
        Line("pc_model", string.IsNullOrWhiteSpace(vm.Model) ? "VX" : vm.Model.Trim());
        Line("clk_base", N(Math.Clamp(vm.ClockBase, 1, 100_000_000)));
        Line("clk_mult", N(Math.Clamp(vm.ClockMultiple, 1, 100)));
        Line("DIPswtch", NormalizeByteList(vm.DipSwitch, 3, DefaultDipSwitch));
        Line("MEMswtch", NormalizeByteList(vm.MemSwitch, 8, DefaultMemSwitch));
        Line("ExMemory", N(Math.Clamp(vm.MemoryMb, 1, 230)));
        Line("ITF_WORK", B(vm.ItfWork));
        Line("USE_BIOS", "true");
        Line("SVFDFILE", "false");

        // 软驱、硬盘与光驱
        Line("FDD1FILE", vm.Fdd1 ?? "");
        Line("FDD2FILE", vm.Fdd2 ?? "");
        Line("FDD3FILE", vm.Fdd3 ?? "");
        Line("FDD4FILE", vm.Fdd4 ?? "");
        Line("HDD1FILE", vm.Hdd1 ?? "");
        Line("HDD2FILE", vm.Hdd2 ?? "");
        Line("HDD3FILE", "");
        Line("HDD4FILE", vm.Hdd4 ?? "");
        Line("SCSIHDD0", vm.ScsiHdd0 ?? "");
        Line("SCSIHDD1", vm.ScsiHdd1 ?? "");
        Line("SCSIHDD2", vm.ScsiHdd2 ?? "");
        Line("SCSIHDD3", vm.ScsiHdd3 ?? "");
        Line("IDE1TYPE", "1");
        Line("IDE2TYPE", "1");
        Line("IDE3TYPE", "2");
        Line("IDE4TYPE", "1");
        Line("IDE_BIOS", B(vm.IdeBios));
        Line("AIDEBIOS", B(vm.AutoIdeBios));
        Line("IDERWAIT", N(Math.Clamp(vm.IdeRWait, 0, 100_000_000)));
        Line("IDEWWAIT", N(Math.Clamp(vm.IdeWWait, 0, 100_000_000)));
        Line("IDEMWAIT", N(Math.Clamp(vm.IdeMWait, 0, 100_000_000)));
        Line("CD_ASYNC", B(vm.CdAsync));
        Line("CDTRAYOP", B(vm.CdTrayCmd));
        Line("SVCDFILE", "false");
        Line("CD1_FILE", "");
        Line("CD2_FILE", "");
        Line("CD3_FILE", vm.Cdrom ?? "");
        Line("CD4_FILE", "");

        // 声音
        Line("SampleHz", N(Math.Clamp(vm.SampleRate, 8000, 192000)));
        Line("Latencys", N(Math.Clamp(vm.LatencyMs, 0, 10000)));
        Line("SNDboard", FormatHexByteCompact(vm.SoundBoard, "04"));
        Line("BEEP_vol", N(Math.Clamp(vm.BeepVolume, 0, 3)));
        Line("SND14vol", "0c 0c 08 06 03 0c");
        Line("opt26BRD", "d1");
        Line("opt86BRD", "7f");
        Line("optSPBRD", "d1");
        Line("optSPBVR", "0");
        Line("optSPBVL", "0");
        Line("optSPB_X", "true");
        Line("USEMPU98", B(vm.UseMpu98));
        Line("optMPU98", FormatHexByteCompact(vm.Mpu98Option, "82"));
        Line("optMPUAT", "false");
        Line("USE_SMPU", "false");
        Line("opt_SMPU", "82");
        Line("SMPUMUTB", "false");
        Line("opt118io", "188");
        Line("opt118id", "80");
        Line("opt118dm", "3");
        Line("opt118if", "12");
        Line("opt118ip", "12");
        Line("opt118im", "255");
        Line("opt118ro", "0");
        Line("optwssid", "70");
        Line("optwssdm", "1");
        Line("optwssip", "3");
        Line("optwsio", "188");
        Line("optwsdm", "3");
        Line("optwsirq", "12");
        Line("optwspnp", "true");
        Line("optwspcm", "true");
        Line("optsb16p", "d2");
        Line("optsb16d", "3");
        Line("optsb16i", "5");
        Line("optsb16A", "false");
        Line("volume_M", "100");
        Line("volume_F", "64");
        Line("volume_S", "64");
        Line("volume_A", "64");
        Line("volume_P", "64");
        Line("volume_R", "128");
        Line("volume_V", "128");
        Line("Seek_Snd", "false");
        Line("Seek_Vol", "50");
        Line("FDDSndDev", "");
        Line("FDDSndVol", "100");
        Line("BrdSndDev", "");
        Line("BrdSndVol", "100");

        // 输入与显示
        Line("btnRAPID", "false");
        Line("btn_MODE", "false");
        Line("Mouse_sw", "false");
        Line("MS_RAPID", "false");
        Line("backgrnd", "0");
        Line("VRAMwait", NormalizeByteList(vm.VramWait, 6, DefaultVramWait));
        Line("DspClock", N(Math.Clamp(vm.DspClock, 0, 3)));
        Line("DispSync", B(vm.DispSync));
        Line("ScanMode", "0");
        Line("TextScan", B(vm.TextScan));
        Line("RPal_tim", "32");
        Line("s_NOWAIT", "false");
        Line("SkpFrame", "1");
        Line("uPD72020", "false");
        Line("GRCG_EGC", N(Math.Clamp(vm.GrcgEgc, 0, 3)));
        Line("color16b", B(vm.Color16));
        Line("skipline", "false");
        Line("skplight", "64");
        Line("LCD_MODE", "0");
        Line("pc9861_e", "false");
        Line("pc9861_s", "17 04 1f");
        Line("pc9861_j", "0c 0c 02 10 3f 3f");
        Line("USEFMGEN", B(vm.UseFmgen));
        Line("FMGEN55K", B(vm.Fmgen55k));
        Line("FMGENTAP", N(Math.Clamp(vm.FmgenTaps, 0, 255)));
        Line("calendar", "false");
        Line("USE144FD", "false");

        // 网卡
        Line("NP2NETTAP", "");
        Line("NP2NETPMM", "false");
        Line("USELGY98", B(vm.UseLgy98));
        if (vm.UseLgy98)
        {
            Line("LGY98_IO", N(ParseHexWord(vm.Lgy98Io, 0x10D0)));
            Line("LGY98IRQ", N(Math.Clamp(ParseDec(vm.Lgy98Irq, 5), 0, 15)));
            Line("LGY98MAC", NormalizeMac(vm.Lgy98Mac));
        }

        // 图形加速板（Cirrus GD5430 系列）与其他 PC-9821 选项
        Line("WAB_ANSW", "0");
        Line("USEGD5430", B(vm.UseGd5430));
        Line("GD5430TYPE", N(Math.Clamp(vm.Gd5430Type, 0, 65535)));
        Line("GD5430FCUR", B(vm.Gd5430FakeCursor));
        Line("GDMELOFS", "0");
        Line("GANBBSEX", "false");
        Line("USENPDSP", "false");
        Line("NPDSPACC", "2");
        Line("NPDTNLEN", "true");
        Line("NPDTNLFT", "false");
        Line("NPD3DQLT", "0");
        Line("USEGADSP", "false");
        Line("USEMODEX", "false");
        Line("USE_GPIB", "false");
        Line("GPIB_IRQ", "12");
        Line("GPIBMODE", "1");
        Line("GPIBADDR", "0");
        Line("GPIBEXIO", "0");
        Line("USE98PCI", "false");
        Line("P_BIOS32", "false");
        Line("PCI_PCMC", "0");
        Line("DAVOLUME", "128");
        Line("MODELNUM", "0");

        // CPU、兼容性与时序
        Line("TIMERFIX", B(vm.TimerFix));
        Line("WINNTFIX", B(vm.WinNtFix));
        Line("SYSIOMSK", vm.UsePc9821Io ? "ff00" : "0000");
        Line("MEMCHKMX", "0");
        Line("SBEEPLEN", "0");
        Line("SBEEPADJ", "false");
        Line("BIOSIOEM", "true");
        Line("cpu_nkvd", "0");
        Line("cpu_fami", N(Math.Clamp(vm.CpuFamily, 0, 255)));
        Line("cpu_mode", N(Math.Clamp(vm.CpuModel, 0, 255)));
        Line("cpu_step", N(Math.Clamp(vm.CpuStepping, 0, 255)));
        Line("cpu_feat", NormalizeHexToken(vm.CpuFeature, "3888113"));
        Line("cpu_f_ex", "0");
        Line("cpu_brid", "ffffffff");
        Line("cpu_fecx", "0");
        Line("cpu_fxcx", "0");
        Line("cpu_eflg", "0");
        Line("FPU_TYPE", N(Math.Clamp(vm.FpuType, 0, 255)));
        Line("memckspd", "1");
        Line("USERAM_D", "false");
        Line("USEPEGCP", B(vm.UsePegcPlane));
        Line("USECDECC", B(vm.CdEcc));
        Line("CDDTSKIP", "false");
        Line("ASYNCCPU", B(vm.AsyncCpu));
        Line("ASYNCLVL", "0");
        Line("CONSTTSC", B(vm.ConstTsc));
        Line("GAMEPORT", "false");
        Line("ANLG_JOY", "false");
        Line("NBEEPOFS", "false");
        Line("CAL_VOFS", "0");
        Line("CPUSPEED", N(Math.Clamp(vm.CpuSpeed, 1, 10000)));
        Line("SLOWMOUS", "false");
        Line("GDCWOVRG", B(vm.GdcOver80));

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

    /// <summary>
    /// 读取 NP21W 配置文件中的 [NekoProject21] 节。支持 UTF-16LE（带 BOM）与 UTF-8。
    /// </summary>
    public static Dictionary<string, string> ReadProfile(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var section = "";
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith(';') || trimmed.StartsWith('#'))
            {
                continue;
            }
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                section = trimmed[1..^1].Trim();
                continue;
            }
            if (!section.Equals(SectionName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var idx = trimmed.IndexOf('=');
            if (idx <= 0)
            {
                continue;
            }
            var key = trimmed[..idx].Trim();
            var value = trimmed[(idx + 1)..].Trim();
            if (key.Length > 0)
            {
                result[key] = value;
            }
        }
        return result;
    }

    /// <summary>
    /// 从 NP21W 配置文件（.npcfg / .ini）导入管理器支持的硬件与兼容性选项。
    /// 不修改虚拟机名称、目录和加速方式；相对路径按配置文件所在目录解析。
    /// </summary>
    public static int Import(Pc98Vm vm, string path)
    {
        var values = ReadProfile(path);
        if (values.Count == 0)
        {
            throw new InvalidDataException("配置文件中没有找到 [NekoProject21] 设置节。");
        }
        var baseDir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? vm.Folder;
        ApplyProfile(vm, values, baseDir);
        return values.Count;
    }

    public static void ApplyProfile(Pc98Vm vm, IReadOnlyDictionary<string, string> values, string baseDir)
    {
        bool TryGet(string key, out string value)
        {
            if (values.TryGetValue(key, out var raw))
            {
                value = raw;
                return true;
            }
            value = "";
            return false;
        }

        if (TryGet("pc_model", out var text) && !string.IsNullOrWhiteSpace(text))
        {
            vm.Model = text.Trim().ToUpperInvariant();
        }
        if (TryGet("clk_base", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var clockBase))
        {
            vm.ClockBase = Math.Clamp(clockBase, 1, 100_000_000);
        }
        if (TryGet("clk_mult", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var clockMult))
        {
            vm.ClockMultiple = Math.Clamp(clockMult, 1, 100);
        }
        if (TryGet("DIPswtch", out text))
        {
            vm.DipSwitch = NormalizeByteList(text, 3, vm.DipSwitch);
        }
        if (TryGet("MEMswtch", out text))
        {
            vm.MemSwitch = NormalizeByteList(text, 8, vm.MemSwitch);
        }
        if (TryGet("ExMemory", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var memory))
        {
            vm.MemoryMb = Math.Clamp(memory, 1, 230);
        }
        if (TryGet("ITF_WORK", out text) && TryParseBool(text, out var b))
        {
            vm.ItfWork = b;
        }
        if (TryGet("SYSIOMSK", out text))
        {
            var mask = ParseHexWord(text, -1);
            if (mask >= 0)
            {
                vm.UsePc9821Io = mask == 0xff00;
            }
        }

        // 驱动器映像
        if (TryGet("FDD1FILE", out text)) vm.Fdd1 = ImportPath(text, baseDir);
        if (TryGet("FDD2FILE", out text)) vm.Fdd2 = ImportPath(text, baseDir);
        if (TryGet("FDD3FILE", out text)) vm.Fdd3 = ImportPath(text, baseDir);
        if (TryGet("FDD4FILE", out text)) vm.Fdd4 = ImportPath(text, baseDir);
        if (TryGet("HDD1FILE", out text)) vm.Hdd1 = ImportPath(text, baseDir);
        if (TryGet("HDD2FILE", out text)) vm.Hdd2 = ImportPath(text, baseDir);
        if (TryGet("HDD4FILE", out text)) vm.Hdd4 = ImportPath(text, baseDir);
        if (TryGet("CD3_FILE", out text)) vm.Cdrom = ImportPath(text, baseDir);
        if (TryGet("SCSIHDD0", out text)) vm.ScsiHdd0 = ImportPath(text, baseDir);
        if (TryGet("SCSIHDD1", out text)) vm.ScsiHdd1 = ImportPath(text, baseDir);
        if (TryGet("SCSIHDD2", out text)) vm.ScsiHdd2 = ImportPath(text, baseDir);
        if (TryGet("SCSIHDD3", out text)) vm.ScsiHdd3 = ImportPath(text, baseDir);

        // IDE / 光驱兼容性
        if (TryGet("IDE_BIOS", out text) && TryParseBool(text, out b)) vm.IdeBios = b;
        if (TryGet("AIDEBIOS", out text) && TryParseBool(text, out b)) vm.AutoIdeBios = b;
        if (TryGet("IDERWAIT", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wait))
        {
            vm.IdeRWait = Math.Clamp(wait, 0, 100_000_000);
        }
        if (TryGet("IDEWWAIT", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out wait))
        {
            vm.IdeWWait = Math.Clamp(wait, 0, 100_000_000);
        }
        if (TryGet("IDEMWAIT", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out wait))
        {
            vm.IdeMWait = Math.Clamp(wait, 0, 100_000_000);
        }
        if (TryGet("CD_ASYNC", out text) && TryParseBool(text, out b)) vm.CdAsync = b;
        if (TryGet("CDTRAYOP", out text) && TryParseBool(text, out b)) vm.CdTrayCmd = b;
        if (TryGet("USECDECC", out text) && TryParseBool(text, out b)) vm.CdEcc = b;

        // 声音
        if (TryGet("SampleHz", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rate))
        {
            vm.SampleRate = Math.Clamp(rate, 8000, 192000);
        }
        if (TryGet("Latencys", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var latency))
        {
            vm.LatencyMs = Math.Clamp(latency, 0, 10000);
        }
        if (TryGet("SNDboard", out text))
        {
            vm.SoundBoard = NormalizeSoundBoard(text);
        }
        if (TryGet("BEEP_vol", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var beep))
        {
            vm.BeepVolume = Math.Clamp(beep, 0, 3);
        }
        if (TryGet("USEMPU98", out text) && TryParseBool(text, out b)) vm.UseMpu98 = b;
        if (TryGet("optMPU98", out text)) vm.Mpu98Option = NormalizeHex8(text, vm.Mpu98Option);
        if (TryGet("USEFMGEN", out text) && TryParseBool(text, out b)) vm.UseFmgen = b;
        if (TryGet("FMGEN55K", out text) && TryParseBool(text, out b)) vm.Fmgen55k = b;
        if (TryGet("FMGENTAP", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var taps))
        {
            vm.FmgenTaps = Math.Clamp(taps, 0, 255);
        }

        // 显示与图形
        if (TryGet("USEGD5430", out text) && TryParseBool(text, out b)) vm.UseGd5430 = b;
        if (TryGet("GD5430TYPE", out text) && TryParseIntFlexible(text, out var wabType))
        {
            vm.Gd5430Type = Math.Clamp(wabType, 0, 65535);
        }
        if (TryGet("GD5430FCUR", out text) && TryParseBool(text, out b)) vm.Gd5430FakeCursor = b;
        if (TryGet("GRCG_EGC", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var grcg))
        {
            vm.GrcgEgc = Math.Clamp(grcg, 0, 3);
        }
        if (TryGet("color16b", out text) && TryParseBool(text, out b)) vm.Color16 = b;
        if (TryGet("USEPEGCP", out text) && TryParseBool(text, out b)) vm.UsePegcPlane = b;
        if (TryGet("GDCWOVRG", out text) && TryParseBool(text, out b)) vm.GdcOver80 = b;
        if (TryGet("DispSync", out text) && TryParseBool(text, out b)) vm.DispSync = b;
        if (TryGet("TextScan", out text) && TryParseBool(text, out b)) vm.TextScan = b;
        if (TryGet("DspClock", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var dspClock))
        {
            vm.DspClock = Math.Clamp(dspClock, 0, 3);
        }
        if (TryGet("VRAMwait", out text)) vm.VramWait = NormalizeByteList(text, 6, vm.VramWait);

        // 网卡
        if (TryGet("USELGY98", out text) && TryParseBool(text, out b)) vm.UseLgy98 = b;
        if (TryGet("LGY98_IO", out text) && TryParseIntFlexible(text, out var io) && io >= 0 && io <= 0xffff)
        {
            vm.Lgy98Io = io.ToString("X4", CultureInfo.InvariantCulture);
        }
        if (TryGet("LGY98IRQ", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var irq))
        {
            vm.Lgy98Irq = Math.Clamp(irq, 0, 15).ToString(CultureInfo.InvariantCulture);
        }
        if (TryGet("LGY98MAC", out text) && TryNormalizeMac(text, out var mac))
        {
            vm.Lgy98Mac = mac;
        }

        // CPU / 兼容性 / 时序
        if (TryGet("TIMERFIX", out text) && TryParseBool(text, out b)) vm.TimerFix = b;
        if (TryGet("WINNTFIX", out text) && TryParseBool(text, out b)) vm.WinNtFix = b;
        if (TryGet("CONSTTSC", out text) && TryParseBool(text, out b)) vm.ConstTsc = b;
        if (TryGet("ASYNCCPU", out text) && TryParseBool(text, out b)) vm.AsyncCpu = b;
        if (TryGet("CPUSPEED", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var speed))
        {
            vm.CpuSpeed = Math.Clamp(speed, 1, 10000);
        }
        if (TryGet("FPU_TYPE", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var fpu))
        {
            vm.FpuType = Math.Clamp(fpu, 0, 255);
        }
        if (TryGet("cpu_fami", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var family))
        {
            vm.CpuFamily = Math.Clamp(family, 0, 255);
        }
        if (TryGet("cpu_mode", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var model))
        {
            vm.CpuModel = Math.Clamp(model, 0, 255);
        }
        if (TryGet("cpu_step", out text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var stepping))
        {
            vm.CpuStepping = Math.Clamp(stepping, 0, 255);
        }
        if (TryGet("cpu_feat", out text))
        {
            vm.CpuFeature = NormalizeHexToken(text, vm.CpuFeature);
        }
    }

    private static string ImportPath(string? value, string baseDir)
    {
        var text = (value ?? "").Trim().Trim('"');
        if (text.Length == 0)
        {
            return "";
        }
        return PathUtil.Resolve(baseDir, text);
    }

    private static bool TryParseBool(string? value, out bool result)
    {
        var text = (value ?? "").Trim();
        if (text.Equals("true", StringComparison.OrdinalIgnoreCase) || text == "1")
        {
            result = true;
            return true;
        }
        if (text.Equals("false", StringComparison.OrdinalIgnoreCase) || text == "0")
        {
            result = false;
            return true;
        }
        result = false;
        return false;
    }

    private static bool TryParseIntFlexible(string? value, out int result)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return int.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out result);
        }
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
        {
            return true;
        }
        return int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out result);
    }

    public static string NormalizeSoundBoard(string? value) => NormalizeHex8(value, "04");

    private static string NormalizeHex8(string? value, string fallback)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }
        if (text.Length == 0 || !byte.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
        {
            return fallback;
        }
        return v.ToString("x2", CultureInfo.InvariantCulture);
    }

    private static string FormatHexByteCompact(string? value, string fallback)
    {
        var normalized = NormalizeHex8(value, fallback);
        var compact = normalized.TrimStart('0');
        return compact.Length == 0 ? "0" : compact;
    }

    private static string NormalizeHexToken(string? value, string fallback)
    {
        return TryNormalizeHexToken(value, out var normalized) ? normalized : fallback;
    }

    /// <summary>把 cpu_feat 等十六进制值规范化为不带 0x 前缀的小写十六进制字符串。</summary>
    public static bool TryNormalizeHexToken(string? value, out string normalized)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }
        if (text.Length == 0 || !uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
        {
            normalized = "";
            return false;
        }
        normalized = v.ToString("x", CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>校验并规范化单字节十六进制值（例如 MPU-98 选项 82），输出两位小写十六进制。</summary>
    public static bool TryNormalizeHexByte(string? value, out string normalized)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }
        if (text.Length == 0 || text.Length > 2 ||
            !byte.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
        {
            normalized = "";
            return false;
        }
        normalized = v.ToString("x2", CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>校验并规范化指定数量的空格分隔十六进制字节（例如 VRAMwait 的 6 个字节）。</summary>
    public static bool TryNormalizeByteList(string? value, int count, out string normalized)
    {
        var parts = (value ?? "").Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != count)
        {
            normalized = "";
            return false;
        }
        var bytes = new List<string>(count);
        foreach (var part in parts)
        {
            var text = part.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                text = text[2..];
            }
            if (text.Length == 0 || text.Length > 2 ||
                !byte.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            {
                normalized = "";
                return false;
            }
            bytes.Add(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        normalized = string.Join(' ', bytes);
        return true;
    }

    public static string NormalizeByteList(string? value, int count, string fallback)
    {
        var parts = (value ?? "").Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != count)
        {
            return fallback;
        }
        var bytes = new List<string>(count);
        foreach (var part in parts)
        {
            var text = part.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                text = text[2..];
            }
            if (!byte.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            {
                return fallback;
            }
            bytes.Add(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        return string.Join(' ', bytes);
    }

    /// <summary>把 0x10D0、10D0 等写法解析为 16 位十六进制数。</summary>
    public static int ParseHexWord(string? value, int defaultValue)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }
        return int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
            ? (v & 0xffff)
            : defaultValue;
    }

    public static int ParseDec(string? value, int defaultValue)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return int.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hx) ? hx : defaultValue;
        }
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : defaultValue;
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

    public static string GetGd5430TypeLabel(int type)
    {
        var value = type.ToString(CultureInfo.InvariantCulture);
        return Gd5430TypeOptions.FirstOrDefault(o => o.Value == value).Label ?? $"自定义类型（{type}）";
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

    public static IReadOnlyList<(string Value, string Label)> Gd5430TypeOptions { get; } = new List<(string, string)>
    {
        ("80", "PC-9821Bp/Bs/Be/Bf 内置（50）"),
        ("88", "PC-9821Xe 内置（58）"),
        ("89", "PC-9821Cb 内置（59）"),
        ("90", "PC-9821Cf 内置（5A）"),
        ("91", "PC-9821Xe10/Xa7e/Xb10 内置（5B，NP21W 默认）"),
        ("92", "PC-9821Cb2 内置（5C）"),
        ("93", "PC-9821Cx2 内置（5D）"),
        ("96", "PC-9801-96（60）"),
        ("160", "PC-9821 内置 PCI CL-GD5446（A0，Windows 2000 推荐）"),
        ("256", "MELCO WAB-S（100）"),
        ("257", "MELCO WSN-A2F（101）"),
        ("258", "MELCO WSN-A2F/A4F（102）"),
        ("512", "I-O DATA GA-98NBI/C（200）"),
        ("513", "I-O DATA GA-98NBII（201）"),
        ("514", "I-O DATA GA-98NBIV（202）"),
        ("65527", "自动选择（Xe10 / GA-98NBI/C / PCI）"),
        ("65528", "自动选择（Xe10 / GA-98NBII / PCI）"),
        ("65529", "自动选择（Xe10 / GA-98NBIV / PCI）"),
        ("65530", "自动选择（Xe10 / WAB-S / PCI）"),
        ("65531", "自动选择（Xe10 / WSN-A4F / PCI）"),
        ("65532", "自动选择（Xe10 / WSN-A2F / PCI）"),
        ("65533", "自动选择（Xe10 / WAB-S）"),
        ("65534", "自动选择（Xe10 / WSN-A2F）"),
        ("65535", "自动选择（Xe10 / WSN-A4F）"),
    };

    public static IReadOnlyList<(string Value, string Label)> GrcgEgcOptions { get; } = new List<(string, string)>
    {
        ("0", "无（关闭 GRCG/EGC）"),
        ("1", "GRCG"),
        ("2", "GRCG+（默认）"),
        ("3", "EGC"),
    };

    public static IReadOnlyList<(string Value, string Label)> FpuTypeOptions { get; } = new List<(string, string)>
    {
        ("0", "Berkeley SoftFloat 80 位（默认）"),
        ("1", "DOSBox FPU 64 位"),
        ("2", "DOSBox FPU 64 位 + INT64"),
    };

    public static IReadOnlyList<(string Value, string Label)> DspClockOptions { get; } = new List<(string, string)>
    {
        ("0", "0（隐藏）"),
        ("1", "1（默认）"),
        ("2", "2"),
        ("3", "3"),
    };
}
