using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Pc98Manager.Services;

public enum DiskImageKind
{
    Fdd123,
    Fdd144,
    Nhd,
    Hdi,
    DynamicVhd,
    DynamicVhdx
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
        new(DiskImageKind.DynamicVhd, ".vhd", "动态 VHD 硬盘映像（需 NVL.DLL）(.vhd)", 5, 4096, "hdd.vhd"),
        new(DiskImageKind.DynamicVhdx, ".vhdx", "动态 VHDX 硬盘映像（需 NVL.DLL）(.vhdx)", 5, 4096, "hdd.vhdx"),
    };

    public static bool IsHddKind(DiskImageKind kind) =>
        kind is DiskImageKind.Nhd or DiskImageKind.Hdi or DiskImageKind.DynamicVhd or DiskImageKind.DynamicVhdx;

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
            case DiskImageKind.DynamicVhd:
                CreateDynamicVhd(path, sizeMb);
                break;
            case DiskImageKind.DynamicVhdx:
                CreateDynamicVhdx(path, sizeMb);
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

    // ------------------------------------------------------------------
    // Microsoft Virtual PC 动态 VHD（VPC，磁盘类型 3）
    // 结构：文件头 footer 副本(512) + 动态磁盘头 cxsparse(1024) + BAT(按 512 对齐) + 尾部 footer(512)
    // 所有元数据字段均为大端序。
    // ------------------------------------------------------------------

    private static void CreateDynamicVhd(string path, int sizeMb)
    {
        if (sizeMb < 5 || sizeMb > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeMb), "动态 VHD 映像大小必须在 5 MB 到 4096 MB 之间。");
        }

        var (cylinders, heads, sectors) = Geometry(sizeMb);
        long totalSectors = (long)cylinders * heads * sectors;
        long totalBytes = totalSectors * 512;

        const int blockSize = 0x200000; // 2 MiB
        const int sectorsPerBlock = blockSize / 512;
        long dataBlocks = (totalSectors + sectorsPerBlock - 1) / sectorsPerBlock;
        if (dataBlocks > uint.MaxValue)
        {
            throw new InvalidOperationException("VHD 动态块数量超出格式上限。");
        }

        const int footerSize = 512;
        const int ddhSize = 1024;
        const long tableOffset = footerSize + ddhSize; // 1536
        long tableBytes = dataBlocks * 4;
        long tablePadded = (tableBytes + 511) & ~511L;

        var footer = BuildVhdFooter(cylinders, heads, sectors, totalBytes);

        var ddh = new byte[ddhSize];
        Encoding.ASCII.GetBytes("cxsparse").CopyTo(ddh, 0);
        WriteUInt64BE(ddh, 8, ulong.MaxValue);          // DataOffset
        WriteUInt64BE(ddh, 16, (ulong)tableOffset);     // TableOffset
        WriteUInt32BE(ddh, 24, 0x00010000);             // HeaderVersion
        WriteUInt32BE(ddh, 28, (uint)dataBlocks);       // MaxTableEntries
        WriteUInt32BE(ddh, 32, blockSize);              // BlockSize
        WriteUInt32BE(ddh, 36, VhdChecksum(ddh));

        var bat = new byte[tablePadded];
        for (long i = 0; i < tableBytes; i += 4)
        {
            bat[i] = 0xFF;
            bat[i + 1] = 0xFF;
            bat[i + 2] = 0xFF;
            bat[i + 3] = 0xFF;
        }

        using var fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        fs.Write(footer, 0, footer.Length);
        fs.Write(ddh, 0, ddh.Length);
        fs.Write(bat, 0, bat.Length);
        fs.Write(footer, 0, footer.Length);
        fs.Flush();
    }

    private static byte[] BuildVhdFooter(uint cylinders, int heads, int sectors, long totalBytes)
    {
        var footer = new byte[512];
        Encoding.ASCII.GetBytes("conectix").CopyTo(footer, 0);
        WriteUInt32BE(footer, 8, 0x00000002);           // Features
        WriteUInt32BE(footer, 12, 0x00010000);          // FileFormatVersion
        WriteUInt64BE(footer, 16, 512);                 // DataOffset: 动态磁盘为 512
        var timestamp = Math.Clamp((long)(DateTime.UtcNow - new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds, 0, uint.MaxValue);
        WriteUInt32BE(footer, 24, (uint)timestamp);     // TimeStamp（自 2000-01-01 UTC 起的秒数）
        Encoding.ASCII.GetBytes("vpc ").CopyTo(footer, 28); // CreatorApplication
        WriteUInt32BE(footer, 32, 0x00050003);          // CreatorVersion
        Encoding.ASCII.GetBytes("Wi2k").CopyTo(footer, 36); // CreatorHostOS
        WriteUInt64BE(footer, 40, (ulong)totalBytes);   // OriginalSize
        WriteUInt64BE(footer, 48, (ulong)totalBytes);   // CurrentSize
        WriteUInt16BE(footer, 56, (ushort)Math.Min(cylinders, 65535));
        footer[58] = (byte)Math.Min(heads, 255);
        footer[59] = (byte)Math.Min(sectors, 255);
        WriteUInt32BE(footer, 60, 3);                   // DiskType: 3 = 动态
        Guid.NewGuid().ToByteArray().CopyTo(footer, 68); // UniqueId
        footer[84] = 0;                                 // SavedState
        var checksum = VhdChecksum(footer);
        WriteUInt32BE(footer, 64, checksum);
        return footer;
    }

    private static uint VhdChecksum(byte[] buffer)
    {
        uint sum = 0;
        foreach (var b in buffer)
        {
            sum += b;
        }
        return ~sum;
    }

    // ------------------------------------------------------------------
    // Microsoft VHDX 动态磁盘
    // 布局与 qemu-img 创建的动态 VHDX 一致：
    //   0x000000 文件标识(64KB)
    //   0x010000 / 0x020000 头部 1 / 头部 2 (各 4KB)
    //   0x030000 / 0x040000 区域表 1 / 区域表 2 (各 64KB)
    //   0x100000 日志区(1MB，全零，LogGuid 为零表示无活动日志)
    //   0x200000 BAT 区(1MB)
    //   0x300000 元数据区(1MB)
    //   0x800000 数据块区（初始文件长度 8MB，所有块为未分配零状态）
    // ------------------------------------------------------------------

    private static void CreateDynamicVhdx(string path, int sizeMb)
    {
        if (sizeMb < 5 || sizeMb > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeMb), "动态 VHDX 映像大小必须在 5 MB 到 4096 MB 之间。");
        }

        const long oneMB = 1024L * 1024L;
        const long blockSize = 8L * oneMB;
        const uint logicalSector = 512;
        const uint physicalSector = 512;

        long virtualDiskSize = (long)sizeMb * oneMB;
        long blockCount = (virtualDiskSize + blockSize - 1) / blockSize;

        const long header1Offset = 64 * 1024;
        const long header2Offset = 128 * 1024;
        const long region1Offset = 192 * 1024;
        const long region2Offset = 256 * 1024;
        const long logOffset = oneMB;
        const uint logLength = 1024 * 1024;
        const long batOffset = 2 * oneMB;
        const uint batLength = 1024 * 1024;
        const long metadataOffset = 3 * oneMB;
        const uint metadataLength = 1024 * 1024;
        const long initialFileLength = 8 * oneMB;

        if (blockCount * 8 > batLength)
        {
            throw new InvalidOperationException("VHDX BAT 空间不足。");
        }

        using var fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        fs.SetLength(initialFileLength);

        // 1. 文件标识区
        var fileId = new byte[64 * 1024];
        Encoding.ASCII.GetBytes("vhdxfile").CopyTo(fileId, 0);
        Encoding.Unicode.GetBytes("NecVmManager").CopyTo(fileId, 8);
        WriteAt(fs, 0, fileId);

        // 2. 头部 1 / 头部 2
        var fileWriteGuid = Guid.NewGuid();
        var dataWriteGuid = Guid.NewGuid();
        WriteAt(fs, header1Offset, BuildVhdxHeader(1, fileWriteGuid, dataWriteGuid, logLength, logOffset));
        WriteAt(fs, header2Offset, BuildVhdxHeader(2, fileWriteGuid, dataWriteGuid, logLength, logOffset));

        // 3. 区域表 1 / 区域表 2
        var regionTable = BuildVhdxRegionTable(batOffset, batLength, metadataOffset, metadataLength);
        WriteAt(fs, region1Offset, regionTable);
        WriteAt(fs, region2Offset, regionTable);

        // 4. BAT：所有块标记为状态 2（未分配但逻辑为零）
        var bat = new byte[batLength];
        for (long i = 0; i < blockCount; i++)
        {
            WriteUInt64LE(bat, (int)(i * 8), 2UL);
        }
        WriteAt(fs, batOffset, bat);

        // 5. 元数据区
        var metadata = new byte[metadataLength];
        Encoding.ASCII.GetBytes("metadata").CopyTo(metadata, 0);
        WriteUInt16LE(metadata, 10, 5); // 条目数
        var entryOffset = 32;
        AddVhdxMetadataEntry(metadata, ref entryOffset, "caa16737-fa36-4d43-b3b6-33f0aa44e76b", 0x10000, 8, 4);
        AddVhdxMetadataEntry(metadata, ref entryOffset, "2fa54224-cd1b-4876-b211-5dbed83bf4b8", 0x10008, 8, 6);
        AddVhdxMetadataEntry(metadata, ref entryOffset, "beca12ab-b2e6-4523-93ef-c309e000c746", 0x10010, 16, 6);
        AddVhdxMetadataEntry(metadata, ref entryOffset, "8141bf1d-a96f-4709-ba47-f233a8faab5f", 0x10020, 4, 6);
        AddVhdxMetadataEntry(metadata, ref entryOffset, "cda348c7-445d-4471-9cc9-e9885251c556", 0x10024, 4, 6);

        // File Parameters: BlockSize + Flags(0)
        WriteUInt32LE(metadata, 0x10000, (uint)blockSize);
        WriteUInt32LE(metadata, 0x10004, 0);
        // Virtual Disk Size
        WriteUInt64LE(metadata, 0x10008, (ulong)virtualDiskSize);
        // Page 83 Data（磁盘标识 GUID）
        Guid.NewGuid().ToByteArray().CopyTo(metadata, 0x10010);
        // Logical / Physical Sector Size
        WriteUInt32LE(metadata, 0x10020, logicalSector);
        WriteUInt32LE(metadata, 0x10024, physicalSector);
        WriteAt(fs, metadataOffset, metadata);

        fs.Flush();
    }

    private static byte[] BuildVhdxHeader(ulong sequence, Guid fileWriteGuid, Guid dataWriteGuid, uint logLength, long logOffset)
    {
        var header = new byte[4096];
        Encoding.ASCII.GetBytes("head").CopyTo(header, 0);
        WriteUInt64LE(header, 8, sequence);
        fileWriteGuid.ToByteArray().CopyTo(header, 16);
        dataWriteGuid.ToByteArray().CopyTo(header, 32);
        // LogGuid 保持全零（无活动日志），LogVersion = 0
        WriteUInt16LE(header, 64, 0);
        WriteUInt16LE(header, 66, 1); // Version
        WriteUInt32LE(header, 68, logLength);
        WriteUInt64LE(header, 72, (ulong)logOffset);
        WriteUInt32LE(header, 4, Crc32c(header, 0, header.Length));
        return header;
    }

    private static byte[] BuildVhdxRegionTable(long batOffset, uint batLength, long metadataOffset, uint metadataLength)
    {
        var table = new byte[64 * 1024];
        Encoding.ASCII.GetBytes("regi").CopyTo(table, 0);
        WriteUInt32LE(table, 8, 2); // EntryCount
        var entry = 16;
        // BAT 区域
        new Guid("2dc27766-f623-4200-9d64-115e9bfd4a08").ToByteArray().CopyTo(table, entry);
        WriteUInt64LE(table, entry + 16, (ulong)batOffset);
        WriteUInt32LE(table, entry + 24, batLength);
        WriteUInt32LE(table, entry + 28, 0);
        entry += 32;
        // 元数据区域
        new Guid("8b7ca206-4790-4b9a-b8fe-575f050f886e").ToByteArray().CopyTo(table, entry);
        WriteUInt64LE(table, entry + 16, (ulong)metadataOffset);
        WriteUInt32LE(table, entry + 24, metadataLength);
        WriteUInt32LE(table, entry + 28, 0);
        WriteUInt32LE(table, 4, Crc32c(table, 0, table.Length));
        return table;
    }

    private static void AddVhdxMetadataEntry(byte[] metadata, ref int offset, string guid, uint dataOffset, uint length, uint flags)
    {
        new Guid(guid).ToByteArray().CopyTo(metadata, offset);
        WriteUInt32LE(metadata, offset + 16, dataOffset);
        WriteUInt32LE(metadata, offset + 20, length);
        WriteUInt32LE(metadata, offset + 24, flags);
        WriteUInt32LE(metadata, offset + 28, 0);
        offset += 32;
    }

    private static void WriteAt(FileStream fs, long offset, byte[] data)
    {
        fs.Position = offset;
        fs.Write(data, 0, data.Length);
    }

    private static readonly uint[] Crc32cTable = BuildCrc32cTable();

    private static uint[] BuildCrc32cTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? (c >> 1) ^ 0x82F63B78u : c >> 1;
            }
            table[i] = c;
        }
        return table;
    }

    private static uint Crc32c(byte[] data, int offset, int length)
    {
        var crc = 0xFFFFFFFFu;
        for (var i = 0; i < length; i++)
        {
            crc = Crc32cTable[(crc ^ data[offset + i]) & 0xFF] ^ (crc >> 8);
        }
        return crc ^ 0xFFFFFFFFu;
    }

    private static void WriteUInt16BE(byte[] b, int o, ushort v)
    {
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(o, 2), v);
    }

    private static void WriteUInt32BE(byte[] b, int o, uint v)
    {
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(o, 4), v);
    }

    private static void WriteUInt64BE(byte[] b, int o, ulong v)
    {
        BinaryPrimitives.WriteUInt64BigEndian(b.AsSpan(o, 8), v);
    }

    private static void WriteUInt16LE(byte[] b, int o, ushort v)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(o, 2), v);
    }

    private static void WriteUInt32LE(byte[] b, int o, uint v)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(o, 4), v);
    }

    private static void WriteUInt64LE(byte[] b, int o, ulong v)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(o, 8), v);
    }
}
