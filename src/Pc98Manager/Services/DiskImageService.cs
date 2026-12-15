using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Pc98Manager.Services;

public enum DiskImageKind
{
    Fdd123,
    Fdd144,
    Nhd,
    Hdi
}

public sealed record DiskImageFormat(DiskImageKind Kind, string Extension, string DisplayName, int MinMb, int MaxMb, string DefaultName);

/// <summary>
/// 创建 NP21W 可直接识别的空白磁盘映像。映像使用 NTFS 稀疏文件方式设置长度，
/// 仅写入头部和启动扇区，因此创建的 100MB 硬盘映像不会立即占用等量磁盘空间。
/// </summary>
public static class DiskImageService
{
    public static IReadOnlyList<DiskImageFormat> Formats { get; } = new List<DiskImageFormat>
    {
        new(DiskImageKind.Fdd123, ".fdi", "PC-98 1.23MB 软盘 (.fdi)", 0, 0, "fdd1.fdi"),
        new(DiskImageKind.Fdd144, ".fdd", "PC-98 1.44MB 软盘 (.fdd)", 0, 0, "fdd2.fdd"),
        new(DiskImageKind.Nhd, ".nhd", "NHD 硬盘映像 (.nhd)", 5, 4096, "hdd1.nhd"),
        new(DiskImageKind.Hdi, ".hdi", "HDI 硬盘映像 (.hdi)", 5, 4096, "hdd2.hdi"),
    };

    public static void Create(string path, DiskImageKind kind, int sizeMb)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        switch (kind)
        {
            case DiskImageKind.Fdd123:
                CreateRawFdd(path, 1261568);
                break;
            case DiskImageKind.Fdd144:
                CreateRawFdd(path, 1474560);
                break;
            case DiskImageKind.Nhd:
                CreateNhd(path, sizeMb);
                break;
            case DiskImageKind.Hdi:
                CreateHdi(path, sizeMb);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }

    private static void CreateRawFdd(string path, int size)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        fs.SetLength(size);
    }

    private static void CreateNhd(string path, int sizeMb)
    {
        if (sizeMb < 5 || sizeMb > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeMb), "NHD 映像大小必须在 5 MB 到 4096 MB 之间。");
        }

        var (cylinders, heads, sectors) = Geometry(sizeMb);
        const int headerSize = 512;
        const int sectorSize = 512;
        long total = (long)cylinders * heads * sectors * sectorSize;

        var header = new byte[headerSize];
        Encoding.ASCII.GetBytes("T98HDDIMAGE.R0").CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x110, 4), headerSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x114, 4), (uint)cylinders);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x118, 2), (ushort)heads);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x11A, 2), (ushort)sectors);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x11C, 2), sectorSize);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        fs.Write(header, 0, header.Length);
        WriteBootSector(fs, sectorSize);
        fs.SetLength(headerSize + total);
    }

    private static void CreateHdi(string path, int sizeMb)
    {
        if (sizeMb < 5 || sizeMb > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeMb), "HDI 映像大小必须在 5 MB 到 4096 MB 之间。");
        }

        var (cylinders, heads, sectors) = Geometry(sizeMb);
        const int headerSize = 4096;
        const int sectorSize = 512;
        long dataSize = (long)cylinders * heads * sectors * sectorSize;

        var header = new byte[headerSize];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x08, 4), headerSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x0C, 4), (uint)dataSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x10, 4), sectorSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x14, 4), (uint)sectors);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x18, 4), (uint)heads);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x1C, 4), (uint)cylinders);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        fs.Write(header, 0, header.Length);
        WriteBootSector(fs, sectorSize);
        fs.SetLength(headerSize + dataSize);
    }

    private static (uint Cylinders, int Heads, int Sectors) Geometry(int sizeMb)
    {
        if (sizeMb <= 4351)
        {
            return ((uint)(sizeMb * 15), 8, 17);
        }
        if (sizeMb <= 32255)
        {
            return ((uint)((long)sizeMb * 15 * 17 / 2 / 63), 16, 63);
        }
        return ((uint)((long)sizeMb * 15 * 17 / 2 / 255), 16, 255);
    }

    private static void WriteBootSector(FileStream fs, int sectorSize)
    {
        // 写入与 NP21W 新建磁盘一致的引导标志，方便后续在客户机中安装或格式化。
        var boot = new byte[sectorSize];
        boot[sectorSize - 2] = 0x55;
        boot[sectorSize - 1] = 0xAA;
        fs.Write(boot, 0, boot.Length);
    }
}
