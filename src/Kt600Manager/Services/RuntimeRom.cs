using System.IO;
using System.Security.Cryptography;

namespace Kt600Manager.Services;

/// <summary>
/// 管理 Runtime 目录下的全局 ROM（例如 SiI3114 启动 ROM）。
/// 提供外部 ROM 文件时会复制到 Runtime 根目录，虚拟机配置中只保存文件名，所有虚拟机共用。
/// </summary>
public static class RuntimeRom
{
    public static bool HasDirectoryPart(string value) =>
        value.IndexOfAny(new[] { '\\', '/' }) >= 0 || Path.IsPathRooted(value);

    /// <summary>
    /// 将提供的外部 ROM 复制到 Runtime，或以文件名引用 Runtime 中已有的全局 ROM。
    /// 返回 Runtime 中的 ROM 文件名；文件不存在时抛出 FileNotFoundException。
    /// </summary>
    public static string Install(string vmFolder, string? value)
    {
        var text = (value ?? "").Trim().Trim('"');
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        // 仅填写文件名：优先使用 Runtime 中已有的全局 ROM
        if (!HasDirectoryPart(text))
        {
            var runtimeCandidate = Path.Combine(AppPaths.RuntimeDir, text);
            if (File.Exists(runtimeCandidate))
            {
                return Path.GetFileName(runtimeCandidate);
            }
            // 兼容旧配置：ROM 仍放在虚拟机目录内，复制到 Runtime 作为全局 ROM
            if (!string.IsNullOrWhiteSpace(vmFolder))
            {
                var vmCandidate = Path.Combine(vmFolder, text);
                if (File.Exists(vmCandidate))
                {
                    return CopyToRuntime(vmCandidate);
                }
            }
            throw new FileNotFoundException("未找到 ROM 文件：" + runtimeCandidate, runtimeCandidate);
        }

        var source = ResolveExisting(vmFolder, text);
        if (source == null)
        {
            // 原外部文件已不在时，仍可使用之前复制到 Runtime 的同名全局 ROM
            var name = Path.GetFileName(text);
            if (!string.IsNullOrEmpty(name))
            {
                var runtimeCandidate = Path.Combine(AppPaths.RuntimeDir, name);
                if (File.Exists(runtimeCandidate))
                {
                    return Path.GetFileName(runtimeCandidate);
                }
            }
            throw new FileNotFoundException("未找到 ROM 文件：" + text);
        }

        var fileName = Path.GetFileName(source);
        var destination = Path.Combine(AppPaths.RuntimeDir, fileName);
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
        {
            return fileName;
        }
        return CopyToRuntime(source);
    }

    /// <summary>查找现有 ROM：支持绝对路径、相对于虚拟机目录/Runtime/管理器目录的路径及 Runtime 中的文件名。</summary>
    public static string? ResolveExisting(string vmFolder, string? value)
    {
        var text = (value ?? "").Trim().Trim('"');
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (!HasDirectoryPart(text))
        {
            var runtimeCandidate = Path.Combine(AppPaths.RuntimeDir, text);
            if (File.Exists(runtimeCandidate))
            {
                return Path.GetFullPath(runtimeCandidate);
            }
            if (!string.IsNullOrWhiteSpace(vmFolder))
            {
                var vmCandidate = Path.Combine(vmFolder, text);
                if (File.Exists(vmCandidate))
                {
                    return Path.GetFullPath(vmCandidate);
                }
            }
            return null;
        }

        if (Path.IsPathRooted(text))
        {
            return File.Exists(text) ? Path.GetFullPath(text) : null;
        }

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(vmFolder))
        {
            candidates.Add(Path.Combine(vmFolder, text));
        }
        candidates.Add(Path.Combine(AppPaths.RuntimeDir, text));
        candidates.Add(Path.Combine(AppPaths.AppRoot, text));
        foreach (var candidate in candidates)
        {
            try
            {
                if (File.Exists(candidate))
                {
                    return Path.GetFullPath(candidate);
                }
            }
            catch
            {
                // 路径无效时继续尝试下一个候选
            }
        }
        return null;
    }

    public static string PathOf(string fileName) =>
        Path.Combine(AppPaths.RuntimeDir, Path.GetFileName((fileName ?? "").Trim().Trim('"')));

    /// <summary>从 vm.json 读取后规范化 ROM 配置。</summary>
    public static string ResolveStored(string vmFolder, string? value)
    {
        var text = (value ?? "").Trim().Trim('"');
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        if (!HasDirectoryPart(text))
        {
            if (File.Exists(Path.Combine(AppPaths.RuntimeDir, text)))
            {
                return text;
            }
            // 兼容旧配置：虚拟机目录内的相对路径解析为绝对路径，编辑或启动时迁入 Runtime
            if (!string.IsNullOrWhiteSpace(vmFolder))
            {
                var vmCandidate = Path.Combine(vmFolder, text);
                if (File.Exists(vmCandidate))
                {
                    return Path.GetFullPath(vmCandidate);
                }
            }
            return text;
        }

        try
        {
            if (Path.IsPathRooted(text))
            {
                var full = Path.GetFullPath(text);
                return IsInRuntime(full) ? Path.GetFileName(full) : full;
            }
        }
        catch
        {
            return text;
        }
        return PathUtil.Resolve(vmFolder, text);
    }

    /// <summary>写入 vm.json 时将 Runtime 中的全局 ROM 保存为文件名。</summary>
    public static string ToStored(string vmFolder, string? value)
    {
        var text = (value ?? "").Trim().Trim('"');
        if (string.IsNullOrEmpty(text) || !HasDirectoryPart(text))
        {
            return text;
        }
        try
        {
            var full = Path.GetFullPath(text);
            if (IsInRuntime(full))
            {
                return Path.GetFileName(full);
            }
        }
        catch
        {
            // 保留原值
        }
        return PathUtil.ToStorage(vmFolder, text);
    }

    private static string CopyToRuntime(string source)
    {
        var fileName = Path.GetFileName(source);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new IOException("无效的 ROM 文件名：" + source);
        }

        var runtimeDir = AppPaths.RuntimeDir;
        Directory.CreateDirectory(runtimeDir);
        var destination = Path.Combine(runtimeDir, fileName);
        if (File.Exists(destination))
        {
            if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase) ||
                SameContent(source, destination))
            {
                return fileName;
            }
        }

        File.Copy(source, destination, overwrite: true);
        return fileName;
    }

    private static bool SameContent(string left, string right)
    {
        try
        {
            var leftInfo = new FileInfo(left);
            var rightInfo = new FileInfo(right);
            if (leftInfo.Length != rightInfo.Length)
            {
                return false;
            }
            using var leftStream = File.OpenRead(left);
            using var rightStream = File.OpenRead(right);
            return SHA256.HashData(leftStream).AsSpan().SequenceEqual(SHA256.HashData(rightStream));
        }
        catch
        {
            return false;
        }
    }

    public static bool IsInRuntime(string fullPath)
    {
        var runtimeDir = Path.GetFullPath(AppPaths.RuntimeDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(runtimeDir, StringComparison.OrdinalIgnoreCase);
    }
}
