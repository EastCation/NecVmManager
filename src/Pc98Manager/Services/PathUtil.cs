using System.IO;
namespace Pc98Manager.Services;

public static class PathUtil
{
    public static string Resolve(string folder, string stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return "";
        }
        try
        {
            return Path.GetFullPath(Path.IsPathRooted(stored) ? stored : Path.Combine(folder, stored));
        }
        catch
        {
            return stored;
        }
    }

    /// <summary>
    /// 将虚拟机目录内的文件保存为相对路径，目录外的文件保存为绝对路径。
    /// </summary>
    public static string ToStorage(string folder, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }
        try
        {
            var full = Path.GetFullPath(path);
            var folderFull = Path.GetFullPath(folder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (full.StartsWith(folderFull, StringComparison.OrdinalIgnoreCase))
            {
                return full.Substring(folderFull.Length);
            }
            return full;
        }
        catch
        {
            return path;
        }
    }

    /// <summary>
    /// 当虚拟机目录被重命名时，把位于旧目录内的文件路径改写为新目录下的路径。
    /// </summary>
    public static string RemapFolder(string path, string oldFolder, string newFolder)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "";
        }
        try
        {
            var full = Path.GetFullPath(path);
            var oldFull = Path.GetFullPath(oldFolder)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (full.StartsWith(oldFull, StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(
                    Path.GetFullPath(newFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    full.Substring(oldFull.Length));
            }
            return path;
        }
        catch
        {
            return path;
        }
    }

    public static string SanitizeFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new System.Text.StringBuilder();
        foreach (var c in (name ?? "").Trim())
        {
            if (Array.IndexOf(invalid, c) >= 0 || c == '/' || c == '\\' || c == ':' || c == '*' ||
                c == '?' || c == '"' || c == '<' || c == '>' || c == '|')
            {
                sb.Append('_');
            }
            else
            {
                sb.Append(c);
            }
        }
        var result = sb.ToString().Trim().TrimEnd('.');
        if (string.IsNullOrWhiteSpace(result))
        {
            result = "PC98VM";
        }
        if (result.Length > 80)
        {
            result = result.Substring(0, 80).Trim();
        }
        return result;
    }

    public static string FormatSize(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
        {
            return $"{bytes / (1024.0 * 1024 * 1024):0.##} GB";
        }
        if (bytes >= 1024L * 1024)
        {
            return $"{bytes / (1024.0 * 1024):0.##} MB";
        }
        if (bytes >= 1024)
        {
            return $"{bytes / 1024.0:0.#} KB";
        }
        return $"{bytes} B";
    }
}
