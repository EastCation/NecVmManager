using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Kt600Manager.Models;

namespace Kt600Manager.Services;

public sealed class RunningVm
{
    public required Kt600Vm Vm { get; init; }
    public required Process Process { get; init; }
    public required int MonitorPort { get; init; }
    public required string LogPath { get; init; }
    public StreamWriter? LogWriter { get; set; }
}

/// <summary>
/// 负责构造 QEMU 命令行、启动/停止进程，以及通过本机 TCP HMP 监控口发送命令
/// （例如 quit、change battery on|off|&lt;0-100&gt;）。
/// </summary>
public static class QemuLauncher
{
    public static bool RuntimeReady =>
        File.Exists(AppPaths.QemuExe) &&
        File.Exists(AppPaths.QemuImgExe) &&
        Directory.Exists(AppPaths.PcBiosDir) &&
        File.Exists(AppPaths.BiosPath("bios.bin"));

    public static string BuildArguments(Kt600Vm vm, int monitorPort)
    {
        var sb = new StringBuilder();
        void Add(string arg) => sb.Append(arg).Append(' ');
        static string Quote(string value) => "\"" + (value ?? "").Replace("\"", "'") + "\"";

        // QEMU 的 argv 按 ANSI 代码页解析，非 ASCII 路径需要通过 ASCII 别名传入
        var alias = QemuAlias.Prepare(vm.Folder, cleanMedia: true);

        var machine = new StringBuilder("kt600");
        if (!vm.Mc97Enabled)
        {
            machine.Append(",mc97=off");
        }
        if (!vm.VtSataEnabled)
        {
            machine.Append(",sata=off");
        }
        if (!vm.UsbEnabled)
        {
            machine.Append(",usb=off");
        }
        Add($"-M {machine}");
        Add($"-name {Quote(AsciiDisplayName(vm.Name))}");

        var accel = string.Equals(vm.Accelerator, "whpx", StringComparison.OrdinalIgnoreCase) ? "whpx" : "tcg";
        Add($"-accel {accel}");

        var cpu = (vm.Cpu ?? "").Trim();
        if (!string.IsNullOrEmpty(cpu))
        {
            Add($"-cpu {Quote(cpu)}");
        }

        // 固件与 pc-bios 使用相对于 Runtime 工作目录的 ASCII 路径，避免应用目录含中文时失败
        Add($"-bios {Quote(Path.GetFileName(AppPaths.BiosPath(vm.Bios)))}");
        Add($"-m {Math.Clamp(vm.MemoryMb, 32, 8192)}");
        Add($"-L {Quote("pc-bios")}");
        if (!TryBuildRtcArgument(vm, out var rtcArg, out var rtcError))
        {
            throw new InvalidOperationException(rtcError);
        }
        Add($"-rtc {rtcArg}");

        if (string.Equals(vm.Vga, "voodoo3", StringComparison.OrdinalIgnoreCase))
        {
            Add($"-device voodoo3-vga,romfile={Quote(Path.GetFileName(AppPaths.VoodooRom))}");
        }
        else
        {
            Add("-vga std");
        }

        var display = string.Equals(vm.DisplayBackend, "gtk", StringComparison.OrdinalIgnoreCase) ? "gtk" : "sdl";
        Add($"-display {display}");
        if (vm.Fullscreen)
        {
            Add("-full-screen");
        }

        var audio = (vm.AudioBackend ?? "sdl").ToLowerInvariant();
        if (audio is not ("sdl" or "dsound" or "none"))
        {
            audio = "sdl";
        }
        Add($"-audio {audio}");

        // USB 与输入设备（参考启动脚本：-device usb-tablet -usb）
        if (vm.UsbEnabled)
        {
            Add("-usb");
            if (vm.UsbTablet)
            {
                Add("-device usb-tablet");
            }
            if (vm.UsbMouse)
            {
                Add("-device usb-mouse");
            }
            if (vm.UsbKeyboard)
            {
                Add("-device usb-kbd");
            }
        }

        // 主硬盘：IDE #0
        if (!string.IsNullOrWhiteSpace(vm.Hdd1))
        {
            var fmt = SafeFormat(vm.Hdd1Format);
            Add($"-drive if=none,id=hda,format={fmt},file={Quote(alias.Map(vm.Hdd1))}");
            Add("-device ide-hd,drive=hda,bus=ide.0");
        }

        // 第二硬盘：IDE #2（次 IDE 通道主盘）
        if (!string.IsNullOrWhiteSpace(vm.Hdd2))
        {
            var fmt = SafeFormat(vm.Hdd2Format);
            Add($"-drive if=none,id=hdb,format={fmt},file={Quote(alias.Map(vm.Hdd2))}");
            Add("-device ide-hd,drive=hdb,bus=ide.2");
        }

        // 光驱：IDE #1（主 IDE 通道从盘），不指定 format 以支持 ISO 与 CUE/MDS 音频 CD 自动识别。
        // 即使未配置光盘映像也挂载空光驱，便于运行中通过 HMP change/eject 实时切换光盘。
        var cdFile = string.IsNullOrWhiteSpace(vm.Cdrom) ? "" : $",file={Quote(alias.Map(vm.Cdrom))}";
        Add($"-drive if=none,id=cd0,media=cdrom{cdFile}");
        Add("-device ide-cd,drive=cd0,bus=ide.1");

        Add($"-boot order={(string.Equals(vm.BootOrder, "dc", StringComparison.OrdinalIgnoreCase) ? "dc" : "c")}");

        if (vm.NetworkEnabled)
        {
            Add("-nic user,model=rtl8139");
        }

        var com = string.IsNullOrWhiteSpace(vm.ModemComPort) ? "COM2" : vm.ModemComPort.ToUpperInvariant();
        var modemOnCom1 = vm.ModemEnabled && com == "COM1";
        if (!modemOnCom1)
        {
            Add("-serial null");
        }
        if (vm.ModemEnabled)
        {
            Add($"-device hayes-modem,attach={com}");
        }

        if (vm.BatteryEnabled)
        {
            var charge = Math.Clamp(vm.BatteryCharge, 0, 100);
            Add($"-device battery,charge={charge},charging={(vm.BatteryCharging ? "on" : "off")}");
        }

        // Roland MPU-401 MIDI 接口（ISA，默认 0x330 / IRQ5）
        // output 指定 WinMM MIDI 输出设备编号；不指定时 QEMU 会在控制台等待用户选择，因此始终显式传入。
        if (vm.Mpu401Enabled)
        {
            var output = Math.Clamp(vm.Mpu401Output, 0, 127);
            Add($"-device mpu401,output={output}");
        }

        // VT8237 南桥内置 VT6420 SATA 控制器（id=sata），端口 sata.0 / sata.1
        var vtSataDisks = vm.VtSataDisks;
        if (vm.VtSataEnabled && vtSataDisks != null)
        {
            for (var i = 0; i < 2 && i < vtSataDisks.Count; i++)
            {
                var vtSata = vtSataDisks[i];
                var vtPath = (vtSata?.Path ?? "").Trim().Trim('"');
                if (string.IsNullOrEmpty(vtPath))
                {
                    continue;
                }
                var vtFmt = SafeFormat(vtSata?.Format);
                Add($"-drive if=none,id=vsata{i},format={vtFmt},file={Quote(alias.Map(vtPath))}");
                Add($"-device ide-hd,drive=vsata{i},bus=sata.{i}");
            }
        }

        // Silicon Image SiI3114 4 口 SATA 控制器（id=sata2），端口 sata2.0 ~ sata2.3
        if (vm.Sii3114Enabled || vm.AnySataDisk)
        {
            var romArg = "";
            var rom = (vm.Sii3114Rom ?? "").Trim().Trim('"');
            if (!string.IsNullOrEmpty(rom))
            {
                var fullRom = ResolveSii3114Rom(vm, rom);
                if (File.Exists(fullRom))
                {
                    // Runtime 中的全局 ROM 使用相对文件名（工作目录为 Runtime），避免应用目录含非 ASCII 字符
                    var romFileArg = RuntimeRom.IsInRuntime(fullRom) && QemuAlias.IsAscii(Path.GetFileName(fullRom))
                        ? Path.GetFileName(fullRom)
                        : alias.Map(fullRom);
                    romArg = ",romfile=" + Quote(romFileArg);
                }
            }
            Add($"-device sii3114,id=sata2{romArg}");

            for (var i = 0; i < 4; i++)
            {
                var sata = vm.SataDisks != null && i < vm.SataDisks.Count ? vm.SataDisks[i] : null;
                var sataPath = (sata?.Path ?? "").Trim().Trim('"');
                if (string.IsNullOrEmpty(sataPath))
                {
                    continue;
                }
                var sataFmt = SafeFormat(sata?.Format);
                Add($"-drive if=none,id=sata{i},format={sataFmt},file={Quote(alias.Map(sataPath))}");
                Add($"-device ide-hd,drive=sata{i},bus=sata2.{i}");
            }
        }

        Add($"-monitor tcp:127.0.0.1:{monitorPort},server=on,wait=off");

        var extra = (vm.ExtraArgs ?? "").Trim();
        if (!string.IsNullOrEmpty(extra))
        {
            sb.Append(extra).Append(' ');
        }
        return sb.ToString().TrimEnd();
    }

    private static readonly string[] RtcDateFormats =
    {
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-ddTHH:mm:ss",
        "yyyy/MM/dd HH:mm:ss",
        "yyyy-MM-dd HH:mm",
        "yyyy-MM-ddTHH:mm",
        "yyyy/MM/dd HH:mm",
        "yyyy-MM-dd",
        "yyyy/MM/dd",
    };

    /// <summary>
    /// 校验并规范化 RTC 基准日期时间，输出 QEMU 所需的 yyyy-MM-ddTHH:mm:ss 格式。
    /// </summary>
    public static bool TryNormalizeRtcDateTime(string? text, out string normalized, out string error)
    {
        normalized = "";
        error = "";
        var value = (text ?? "").Trim();
        if (string.IsNullOrEmpty(value))
        {
            error = "使用“指定日期时间”时需要填写日期时间，例如 2001-10-25 12:00:00。";
            return false;
        }
        if (!DateTime.TryParseExact(value, RtcDateFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.AllowWhiteSpaces, out var dt))
        {
            error = "日期时间格式无效，请使用 yyyy-MM-dd HH:mm:ss（例如 2001-10-25 12:00:00）。";
            return false;
        }
        if (dt.Year < 1970 || dt.Year > 2099)
        {
            error = "日期时间的年份必须在 1970 到 2099 之间。";
            return false;
        }
        normalized = dt.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        return true;
    }

    public static bool TryBuildRtcArgument(Kt600Vm vm, out string argument, out string error)
    {
        argument = "";
        error = "";

        var rtcBase = (vm.RtcBase ?? "localtime").Trim().ToLowerInvariant();
        string baseValue;
        switch (rtcBase)
        {
            case "utc":
                baseValue = "utc";
                break;
            case "custom":
                if (!TryNormalizeRtcDateTime(vm.RtcDateTime, out var normalized, out error))
                {
                    return false;
                }
                baseValue = normalized;
                break;
            case "localtime":
            default:
                baseValue = "localtime";
                break;
        }

        var clock = (vm.RtcClock ?? "host").Trim().ToLowerInvariant();
        if (clock is not ("host" or "rt" or "vm"))
        {
            clock = "host";
        }

        var driftfix = (vm.RtcDriftfix ?? "slew").Trim().ToLowerInvariant();
        if (driftfix is not ("slew" or "none"))
        {
            driftfix = "slew";
        }

        argument = $"base={baseValue},clock={clock},driftfix={driftfix}";
        return true;
    }

    private static string AsciiDisplayName(string? name)
    {
        var value = (name ?? "").Trim();
        if (QemuAlias.IsAscii(value))
        {
            return string.IsNullOrEmpty(value) ? "MoeRain C-KT600L" : value;
        }
        // QEMU 的窗口标题参数同样按 ANSI 解析，含中文时替换为可读的 ASCII 标题
        var ascii = new string(value.Where(c => c >= 0x20 && c <= 0x7E).ToArray()).Trim();
        return string.IsNullOrEmpty(ascii) ? "MoeRain C-KT600L" : ascii;
    }

    public static string ResolveSii3114Rom(Kt600Vm vm, string rom)
    {
        var value = (rom ?? "").Trim().Trim('"');
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }
        var existing = RuntimeRom.ResolveExisting(vm.Folder, value);
        if (existing != null)
        {
            return existing;
        }
        // 文件不存在时返回预期路径，便于错误提示
        try
        {
            if (!RuntimeRom.HasDirectoryPart(value))
            {
                return RuntimeRom.PathOf(value);
            }
            return Path.IsPathRooted(value)
                ? Path.GetFullPath(value)
                : Path.GetFullPath(Path.Combine(vm.Folder, value));
        }
        catch
        {
            return value;
        }
    }

    private static string SafeFormat(string? format)
    {
        var value = (format ?? "qcow2").ToLowerInvariant();
        return value is "qcow2" or "vpc" or "raw" or "vmdk" ? value : "qcow2";
    }

    public static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    public static RunningVm Start(Kt600Vm vm)
    {
        if (!File.Exists(AppPaths.QemuExe))
        {
            throw new FileNotFoundException("未找到 QEMU 模拟器：" + AppPaths.QemuExe);
        }
        if (!Directory.Exists(AppPaths.PcBiosDir))
        {
            throw new DirectoryNotFoundException("未找到 pc-bios 目录：" + AppPaths.PcBiosDir);
        }

        var bios = AppPaths.BiosPath(vm.Bios);
        if (!File.Exists(bios))
        {
            throw new FileNotFoundException("未找到固件文件：" + bios);
        }
        if (string.Equals(vm.Vga, "voodoo3", StringComparison.OrdinalIgnoreCase) && !File.Exists(AppPaths.VoodooRom))
        {
            throw new FileNotFoundException("未找到 Voodoo3 BIOS ROM：" + AppPaths.VoodooRom);
        }
        if (!string.IsNullOrWhiteSpace(vm.Hdd1) && !File.Exists(vm.Hdd1))
        {
            throw new FileNotFoundException("主硬盘映像不存在：" + vm.Hdd1);
        }
        if (!string.IsNullOrWhiteSpace(vm.Hdd2) && !File.Exists(vm.Hdd2))
        {
            throw new FileNotFoundException("第二硬盘映像不存在：" + vm.Hdd2);
        }
        if (!string.IsNullOrWhiteSpace(vm.Cdrom) && !File.Exists(vm.Cdrom))
        {
            throw new FileNotFoundException("光盘映像不存在：" + vm.Cdrom);
        }

        var vtSataDisksToValidate = vm.VtSataDisks;
        if (vm.VtSataEnabled && vtSataDisksToValidate != null)
        {
            for (var i = 0; i < 2 && i < vtSataDisksToValidate.Count; i++)
            {
                var vtSata = vtSataDisksToValidate[i];
                if (vtSata == null || string.IsNullOrWhiteSpace(vtSata.Path))
                {
                    continue;
                }
                var path = vtSata.Path.Trim().Trim('"');
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException($"VT8237 SATA 端口 {i} 硬盘映像不存在：{path}");
                }
            }
        }

        if (vm.Sii3114Enabled || vm.AnySataDisk)
        {
            var rom = (vm.Sii3114Rom ?? "").Trim().Trim('"');
            if (!string.IsNullOrEmpty(rom))
            {
                string fileName;
                try
                {
                    fileName = RuntimeRom.Install(vm.Folder, rom);
                }
                catch (Exception ex)
                {
                    throw new FileNotFoundException("SiI3114 启动 ROM 不存在或无法复制到 Runtime：" + ex.Message, ex);
                }
                vm.Sii3114Rom = fileName;
                var romPath = RuntimeRom.PathOf(fileName);
                if (!File.Exists(romPath))
                {
                    throw new FileNotFoundException("SiI3114 启动 ROM 不存在：" + romPath);
                }
            }
            if (vm.SataDisks != null)
            {
                for (var i = 0; i < vm.SataDisks.Count; i++)
                {
                    var sata = vm.SataDisks[i];
                    if (sata == null || string.IsNullOrWhiteSpace(sata.Path))
                    {
                        continue;
                    }
                    var path = sata.Path.Trim().Trim('"');
                    if (!File.Exists(path))
                    {
                        throw new FileNotFoundException($"SATA 端口 {i} 硬盘映像不存在：{path}");
                    }
                }
            }
        }

        Directory.CreateDirectory(vm.Folder);
        var port = GetFreePort();
        var args = BuildArguments(vm, port);
        var logPath = Path.Combine(vm.Folder, "qemu.log");

        var psi = new ProcessStartInfo
        {
            FileName = AppPaths.QemuExe,
            Arguments = args,
            WorkingDirectory = AppPaths.RuntimeDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        var logWriter = new StreamWriter(
            new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite),
            new UTF8Encoding(false)) { AutoFlush = true };
        logWriter.WriteLine("命令行: " + AppPaths.QemuExe + " " + args);
        logWriter.WriteLine();

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => WriteLog(logWriter, e.Data);
        process.ErrorDataReceived += (_, e) => WriteLog(logWriter, e.Data);

        if (!process.Start())
        {
            logWriter.Dispose();
            throw new InvalidOperationException("无法启动 QEMU 进程。");
        }
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        return new RunningVm
        {
            Vm = vm,
            Process = process,
            MonitorPort = port,
            LogPath = logPath,
            LogWriter = logWriter
        };
    }

    private static void WriteLog(StreamWriter writer, string? line)
    {
        if (line == null)
        {
            return;
        }
        try
        {
            lock (writer)
            {
                writer.WriteLine(line);
            }
        }
        catch
        {
            // 进程退出时日志写入失败可忽略
        }
    }

    public static string ReadLogTail(string logPath, int maxLines = 14)
    {
        try
        {
            using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            var lines = new List<string>();
            while (reader.ReadLine() is { } line)
            {
                lines.Add(line);
            }
            return string.Join("\n", lines.TakeLast(maxLines));
        }
        catch
        {
            return "";
        }
    }

    /// <summary>
    /// 向 HMP 监控口发送一条命令并返回响应文本（去掉提示符）。
    /// 连接失败时返回 false。
    /// </summary>
    public static bool SendMonitorCommand(int port, string command, out string response, int timeoutMs = 4000)
    {
        response = "";
        try
        {
            using var client = new TcpClient();
            var connect = client.ConnectAsync(IPAddress.Loopback, port);
            if (!connect.Wait(1500) || !client.Connected)
            {
                return false;
            }
            client.NoDelay = true;
            using var stream = client.GetStream();
            stream.ReadTimeout = 250;
            stream.WriteTimeout = 2000;

            // 读取并丢弃初始欢迎信息和提示符
            ReadUntilPrompt(stream, 1500);

            var payload = Encoding.UTF8.GetBytes(command + "\n");
            stream.Write(payload, 0, payload.Length);
            stream.Flush();

            var text = ReadUntilPrompt(stream, timeoutMs);
            response = CleanResponse(text, command);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string ReadUntilPrompt(NetworkStream stream, int timeoutMs)
    {
        var sb = new StringBuilder();
        var buffer = new byte[4096];
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            try
            {
                var n = stream.Read(buffer, 0, buffer.Length);
                if (n <= 0)
                {
                    break;
                }
                sb.Append(Encoding.UTF8.GetString(buffer, 0, n));
                if (sb.ToString().Contains("(qemu)", StringComparison.Ordinal))
                {
                    break;
                }
            }
            catch (IOException)
            {
                // 读超时，继续等待直到总超时
            }
        }
        return sb.ToString();
    }

    private static string CleanResponse(string text, string command)
    {
        // 去掉 readline 回显中的 ANSI 控制序列与提示符
        var value = Regex.Replace(text, "\u001b\\[[0-9;?]*[A-Za-z]", "");
        value = value.Replace("(qemu)", "").Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = value.Split('\n');
        var cmd = (command ?? "").Trim();
        var repeatedFirst = cmd.Length > 0 ? new string(cmd[0], 2) : "";
        var result = new List<string>();
        foreach (var line in lines)
        {
            if (!string.IsNullOrEmpty(cmd))
            {
                var trimmed = line.Trim();
                // 命令回显（逐字符重绘后连成一行，以首字符重复开头）不属于实际输出；
                // 不要误删包含命令词的正常输出（例如 help 的输出）。
                if (trimmed == cmd ||
                    (line.Contains(cmd, StringComparison.Ordinal) &&
                     line.StartsWith(repeatedFirst, StringComparison.Ordinal)))
                {
                    continue;
                }
            }
            result.Add(line);
        }
        return string.Join("\n", result).Trim();
    }

    private static bool IsMonitorError(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
        {
            return false;
        }
        return response.Contains("Error", StringComparison.OrdinalIgnoreCase) ||
               response.Contains("extraneous characters", StringComparison.OrdinalIgnoreCase) ||
               response.Contains("unknown command", StringComparison.OrdinalIgnoreCase) ||
               response.Contains("Try \"help", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 向监控口发送命令并检查错误响应。
    /// </summary>
    public static bool SendRuntimeCommand(RunningVm running, string command, out string error, int timeoutMs = 4000)
    {
        error = "";
        if (running.Process.HasExited)
        {
            error = "虚拟机已停止。";
            return false;
        }
        if (!SendMonitorCommand(running.MonitorPort, command, out var response, timeoutMs))
        {
            error = "无法连接 QEMU 监控口 127.0.0.1:" + running.MonitorPort + "。";
            return false;
        }
        if (IsMonitorError(response))
        {
            error = string.IsNullOrWhiteSpace(response) ? "QEMU 返回错误。" : response;
            return false;
        }
        return true;
    }

    private static string MapForMonitor(RunningVm running, string fullPath)
    {
        // 使用 ASCII 且不含空格/逗号的别名路径，HMP 命令中统一使用正斜杠避免转义问题
        return QemuAlias.Prepare(running.Vm.Folder).MapMonitor(fullPath).Replace('\\', '/');
    }

    /// <summary>
    /// 根据扩展名和文件头识别可移动介质/磁盘映像格式。
    /// </summary>
    public static string DetectMediaFormat(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        string? format = ext switch
        {
            ".vhd" or ".vpc" => "vpc",
            ".vhdx" => "vhdx",
            ".vmdk" => "vmdk",
            ".qcow2" or ".qcow" => "qcow2",
            ".raw" or ".img" or ".bin" or ".ima" or ".dsk" or ".flp" or ".iso" => "raw",
            _ => null
        };
        if (format != null)
        {
            return format;
        }

        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var header = new byte[8];
            var read = fs.Read(header, 0, header.Length);
            if (read >= 4 && header[0] == (byte)'Q' && header[1] == (byte)'F' &&
                header[2] == (byte)'I' && header[3] == 0xFB)
            {
                return "qcow2";
            }
            if (read >= 8 && Encoding.ASCII.GetString(header, 0, 8) == "vhdxfile")
            {
                return "vhdx";
            }
            if (read >= 4 && Encoding.ASCII.GetString(header, 0, 4) == "KDMV")
            {
                return "vmdk";
            }
            if (read >= 2 && header[0] == (byte)'#' && header[1] == (byte)' ')
            {
                return "vmdk";
            }
            if (fs.Length >= 512)
            {
                fs.Seek(-512, SeekOrigin.End);
                var tail = new byte[8];
                if (fs.Read(tail, 0, 8) == 8 && Encoding.ASCII.GetString(tail) == "conectix")
                {
                    return "vpc";
                }
            }
        }
        catch
        {
            // 无法读取文件头时按 raw 处理
        }
        return "raw";
    }

    /// <summary>
    /// 运行中切换光驱 cd0 的介质（HMP: change cd0 -f "path"）。
    /// 传入空路径等同于弹出光盘。
    /// </summary>
    public static bool ChangeCdrom(RunningVm running, string? imagePath, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return EjectCdrom(running, out error);
        }

        var full = Path.GetFullPath(imagePath.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            error = "光盘映像不存在：" + full;
            return false;
        }

        string mapped;
        try
        {
            mapped = MapForMonitor(running, full);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }

        var safePath = mapped.Replace("\"", "");
        var command = $"change cd0 -f \"{safePath}\"";
        return SendRuntimeCommand(running, command, out error);
    }

    public static bool EjectCdrom(RunningVm running, out string error) =>
        SendRuntimeCommand(running, "eject cd0", out error);

    /// <summary>硬重启 / ACPI 复位（QEMU system_reset）。</summary>
    public static bool ResetSystem(RunningVm running, out string error) =>
        SendRuntimeCommand(running, "system_reset", out error);

    /// <summary>ACPI 关机（向客户机发送 ACPI 电源按钮事件）。</summary>
    public static bool AcpiPowerDown(RunningVm running, out string error) =>
        SendRuntimeCommand(running, "system_powerdown", out error);

    /// <summary>发送 Ctrl+Alt+Del（HMP sendkey ctrl-alt-delete）。</summary>
    public static bool SendCtrlAltDel(RunningVm running, out string error) =>
        SendRuntimeCommand(running, "sendkey ctrl-alt-delete", out error);

    /// <summary>
    /// 运行中临时切换/弹出软驱 floppy0。传入空路径等同于弹出（置空）。
    /// </summary>
    public static bool ChangeFloppy(RunningVm running, string? imagePath, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return EjectFloppy(running, out error);
        }

        var full = Path.GetFullPath(imagePath.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            error = "软盘映像不存在：" + full;
            return false;
        }

        string mapped;
        try
        {
            mapped = MapForMonitor(running, full);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }

        var format = DetectMediaFormat(full);
        var safePath = mapped.Replace("\"", "");
        return SendRuntimeCommand(running, $"change floppy0 -f \"{safePath}\" {format}", out error);
    }

    public static bool EjectFloppy(RunningVm running, out string error) =>
        SendRuntimeCommand(running, "eject floppy0", out error);

    public const string TempUsbBlockId = "ktusb";
    public const string TempUsbDeviceId = "ktusbdisk";

    /// <summary>
    /// 运行中临时挂载或切换 USB 存储器（U 盘）映像。
    /// 首次挂载使用 drive_add + device_add usb-storage，已挂载时使用 change 热切换介质。
    /// </summary>
    public static bool MountUsbStorage(RunningVm running, string imagePath, bool alreadyMounted, out string error)
    {
        error = "";
        var full = Path.GetFullPath(imagePath.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            error = "磁盘映像不存在：" + full;
            return false;
        }

        string mapped;
        try
        {
            mapped = MapForMonitor(running, full);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }

        var format = DetectMediaFormat(full);
        if (alreadyMounted)
        {
            return SendRuntimeCommand(running, $"change {TempUsbBlockId} -f \"{mapped}\" {format}", out error);
        }

        if (!SendRuntimeCommand(running,
                $"drive_add 0 if=none,id={TempUsbBlockId},file={mapped},format={format}", out error))
        {
            return false;
        }

        var addDevice = $"device_add usb-storage,drive={TempUsbBlockId},id={TempUsbDeviceId},removable=on";
        if (!SendRuntimeCommand(running, addDevice, out error))
        {
            // 清理已添加的块后端，避免下次挂载时 ID 冲突
            SendMonitorCommand(running.MonitorPort, $"drive_del {TempUsbBlockId}", out _);
            return false;
        }
        return true;
    }

    /// <summary>
    /// 运行中拔出/置空临时 USB 存储设备。
    /// 设备移除后 QEMU 会自动释放其块后端。
    /// </summary>
    public static bool EjectUsbStorage(RunningVm running, out string error)
    {
        error = "";
        if (running.Process.HasExited)
        {
            error = "虚拟机已停止。";
            return false;
        }
        if (!SendMonitorCommand(running.MonitorPort, $"device_del {TempUsbDeviceId}", out var response))
        {
            error = "无法连接 QEMU 监控口 127.0.0.1:" + running.MonitorPort + "。";
            return false;
        }
        if (IsMonitorError(response) && !response.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            error = response;
            return false;
        }

        // 等待块后端释放，确保之后可以立即重新挂载
        for (var i = 0; i < 20; i++)
        {
            if (!SendMonitorCommand(running.MonitorPort, "info block", out var info) ||
                !info.Contains(TempUsbBlockId, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
            Thread.Sleep(75);
        }
        return true;
    }

    public static bool AddTempUsbDevice(RunningVm running, string kind, out string error)
    {
        error = "";
        var driver = kind switch
        {
            "kbd" => "usb-kbd",
            "mouse" => "usb-mouse",
            "tablet" => "usb-tablet",
            _ => ""
        };
        if (string.IsNullOrEmpty(driver))
        {
            error = "未知的 USB 设备类型：" + kind;
            return false;
        }
        return SendRuntimeCommand(running, $"device_add {driver},id=kt{kind}", out error);
    }

    public static bool RemoveTempUsbDevice(RunningVm running, string kind, out string error)
    {
        error = "";
        if (running.Process.HasExited)
        {
            error = "虚拟机已停止。";
            return false;
        }
        if (!SendMonitorCommand(running.MonitorPort, $"device_del kt{kind}", out var response))
        {
            error = "无法连接 QEMU 监控口 127.0.0.1:" + running.MonitorPort + "。";
            return false;
        }
        if (IsMonitorError(response) && !response.Contains("not found", StringComparison.OrdinalIgnoreCase))
        {
            error = response;
            return false;
        }
        return true;
    }

    public static bool RequestStop(RunningVm running, int gracefulWaitMs = 4000)
    {
        var process = running.Process;
        if (process.HasExited)
        {
            return true;
        }

        // 优先通过监控口发送 quit，让客户机与磁盘正常关闭
        SendMonitorCommand(running.MonitorPort, "quit", out _, 1200);

        try
        {
            if (process.WaitForExit(gracefulWaitMs))
            {
                return true;
            }
            process.Kill(entireProcessTree: true);
            process.WaitForExit(3000);
        }
        catch
        {
            // 进程可能已经退出
        }
        return process.HasExited;
    }
}
