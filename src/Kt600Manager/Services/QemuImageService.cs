using System.Diagnostics;
using System.IO;
using System.Text;

namespace Kt600Manager.Services;

/// <summary>
/// 调用 Runtime\qemu-img.exe 创建虚拟硬盘映像。
/// </summary>
public static class QemuImageService
{
    public static void CreateImage(string path, string format, int sizeGb)
    {
        if (!File.Exists(AppPaths.QemuImgExe))
        {
            throw new FileNotFoundException("未找到 qemu-img.exe：" + AppPaths.QemuImgExe);
        }
        if (format is not ("qcow2" or "vpc" or "raw"))
        {
            format = "qcow2";
        }
        if (sizeGb < 1 || sizeGb > 512)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeGb), "磁盘大小必须在 1 GB 到 512 GB 之间。");
        }

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        if (File.Exists(path))
        {
            throw new IOException("目标文件已存在：" + path);
        }

        var psi = new ProcessStartInfo
        {
            FileName = AppPaths.QemuImgExe,
            Arguments = $"create -f {format} \"{path}\" {sizeGb}G",
            WorkingDirectory = AppPaths.RuntimeDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 qemu-img.exe。");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(180000))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException("创建磁盘映像超时。");
        }
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
            var message = (stderr.GetAwaiter().GetResult() + "\n" + stdout.GetAwaiter().GetResult()).Trim();
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(message)
                ? $"qemu-img 退出码：{process.ExitCode}"
                : message);
        }
    }

    public static string DescribeImage(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }
        if (!File.Exists(path))
        {
            return "文件不存在";
        }
        try
        {
            var size = new FileInfo(path).Length;
            var fmt = PathUtil.DetectDiskFormat(path);
            return $"就绪 · {fmt} · 占用 {PathUtil.FormatSize(size)}";
        }
        catch
        {
            return "就绪";
        }
    }
}
