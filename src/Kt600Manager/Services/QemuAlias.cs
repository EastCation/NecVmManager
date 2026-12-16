using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Kt600Manager.Services;

/// <summary>
/// QEMU 的 Windows 命令行参数按 ANSI 代码页解析，直接传入包含中文等非 ASCII 字符的
/// 磁盘路径会导致打不开文件。这里在应用目录的 .aliases 下为每台虚拟机建立一个
/// 纯 ASCII 的目录联接（junction）和必要的文件别名，命令行只使用 ASCII 路径。
/// </summary>
public static class QemuAlias
{
    public static bool IsAscii(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return true;
        }
        foreach (var c in value)
        {
            if (c > 0x7F)
            {
                return false;
            }
        }
        return true;
    }

    public sealed class AliasContext
    {
        public required string RootDir { get; init; }
        public required string VmDir { get; init; }
        public required string RealVmFolder { get; init; }
        private int _fileIndex;

        public string Map(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return "";
            }

            var full = Path.GetFullPath(path);
            if (IsAscii(full))
            {
                return full;
            }

            var folderFull = Path.GetFullPath(RealVmFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (full.StartsWith(folderFull, StringComparison.OrdinalIgnoreCase))
            {
                var rel = full.Substring(folderFull.Length);
                var viaJunction = Path.Combine(VmDir, rel);
                if (IsAscii(viaJunction))
                {
                    return viaJunction;
                }
            }

            return CreateFileAlias(full);
        }

        /// <summary>
        /// 专用于 HMP 监控口命令的路径映射：HMP 的选项串以逗号分隔、以空格分隔参数，
        /// 因此除非 ASCII 外，包含空格、逗号、引号等字符的路径也必须换成安全的别名路径。
        /// </summary>
        public string MapMonitor(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return "";
            }

            var full = Path.GetFullPath(path);
            return IsMonitorSafe(full) ? full : CreateFileAlias(full);
        }

        private static bool IsMonitorSafe(string path)
        {
            if (!IsAscii(path))
            {
                return false;
            }
            foreach (var c in path)
            {
                if (c < 0x20 || c > 0x7E)
                {
                    return false;
                }
                if (c is ' ' or ',' or '"' or '\'' or ';')
                {
                    return false;
                }
            }
            return true;
        }

        private string CreateFileAlias(string full)
        {
            // 在别名目录中创建同卷硬链接（优先）或符号链接。
            // 运行时切换光盘等场景下，旧链接可能仍被 QEMU 占用，因此不覆盖已有链接，而是选择一个新的序号。
            var ext = Path.GetExtension(full);
            if (!IsAscii(ext) || ext.Length > 12 || ext.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !IsMonitorSafe(ext))
            {
                ext = ".img";
            }
            string link;
            do
            {
                var index = _fileIndex++;
                link = Path.Combine(RootDir, $"media{index}{ext}");
            } while (File.Exists(link));

            if (!CreateLink(link, full, hardLink: true) && !CreateLink(link, full, hardLink: false))
            {
                throw new InvalidOperationException(
                    "QEMU 无法直接使用该文件路径，且创建文件别名失败：" + full +
                    "\n请将磁盘映像放到虚拟机目录内，并使用英文文件名。");
            }
            return link;
        }
    }

    public static AliasContext Prepare(string vmFolder, bool cleanMedia = false)
    {
        var fullFolder = Path.GetFullPath(vmFolder);
        Directory.CreateDirectory(fullFolder);

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(fullFolder.ToLowerInvariant()));
        var hash = Convert.ToHexString(hashBytes, 0, 8).ToLowerInvariant();
        var root = Path.Combine(AppPaths.AppRoot, ".aliases", hash);
        var vmDir = Path.Combine(root, "vm");
        Directory.CreateDirectory(root);
        EnsureJunction(vmDir, fullFolder);

        if (cleanMedia)
        {
            CleanMediaLinks(root);
        }

        return new AliasContext { RootDir = root, VmDir = vmDir, RealVmFolder = fullFolder };
    }

    private static void CleanMediaLinks(string root)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(root, "media*"))
            {
                try
                {
                    File.Delete(file);
                }
                catch
                {
                    // 残留链接在运行时会被跳过，不影响新链接创建
                }
            }
        }
        catch
        {
            // 忽略清理失败
        }
    }

    private static void EnsureJunction(string link, string target)
    {
        if (Directory.Exists(link))
        {
            return;
        }
        if (CreateJunction(link, target))
        {
            return;
        }
        // 可能残留失效的联接，清理后重试一次
        try
        {
            RunCmd($"rmdir \"{link}\"");
        }
        catch
        {
            // 忽略
        }
        if (!CreateJunction(link, target))
        {
            throw new InvalidOperationException("无法为虚拟机目录创建 ASCII 别名（目录联接）：" + link + " -> " + target);
        }
    }

    private static bool CreateJunction(string link, string target)
    {
        var (code, _, _) = RunCmd($"mklink /J \"{link}\" \"{target}\"");
        return code == 0 && Directory.Exists(link);
    }

    private static bool CreateLink(string link, string target, bool hardLink)
    {
        var flag = hardLink ? "/H" : "";
        var (code, _, _) = RunCmd($"mklink {flag} \"{link}\" \"{target}\"");
        return code == 0 && File.Exists(link);
    }

    private static (int Code, string StdOut, string StdErr) RunCmd(string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/d /c " + arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(psi);
            if (process == null)
            {
                return (-1, "", "无法启动 cmd.exe");
            }
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            process.WaitForExit(10000);
            return (process.HasExited ? process.ExitCode : -1, stdout, stderr);
        }
        catch (Exception ex)
        {
            return (-1, "", ex.Message);
        }
    }
}
