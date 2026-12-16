using System.IO;
using System.Text;
using System.Text.Json;
using Kt600Manager.Models;

namespace Kt600Manager.Services;

/// <summary>
/// 负责 KT600 虚拟机目录与 vm.json 的读写。
/// </summary>
public static class VmStore
{
    public const string MetaFileName = "vm.json";

    public static List<Kt600Vm> LoadAll()
    {
        var result = new List<Kt600Vm>();
        if (!Directory.Exists(AppPaths.VmRoot))
        {
            return result;
        }

        foreach (var dir in Directory.EnumerateDirectories(AppPaths.VmRoot))
        {
            var vm = TryLoad(dir);
            if (vm != null)
            {
                result.Add(vm);
            }
        }

        return result.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static Kt600Vm? TryLoad(string folder)
    {
        var meta = Path.Combine(folder, MetaFileName);
        if (!File.Exists(meta))
        {
            return null;
        }

        try
        {
            var vm = JsonSerializer.Deserialize<Kt600Vm>(File.ReadAllText(meta, Encoding.UTF8), AppPaths.JsonOptions);
            if (vm == null)
            {
                return null;
            }
            vm.Folder = Path.GetFullPath(folder);
            vm.Hdd1 = PathUtil.Resolve(vm.Folder, vm.Hdd1);
            vm.Hdd2 = PathUtil.Resolve(vm.Folder, vm.Hdd2);
            vm.Cdrom = PathUtil.Resolve(vm.Folder, vm.Cdrom);
            vm.Sii3114Rom = RuntimeRom.ResolveStored(vm.Folder, vm.Sii3114Rom);
            vm.EnsureSataSlots();
            vm.EnsureVtSataSlots();
            foreach (var sata in vm.SataDisks)
            {
                sata.Path = PathUtil.Resolve(vm.Folder, sata.Path);
                if (string.IsNullOrWhiteSpace(sata.Format))
                {
                    sata.Format = "qcow2";
                }
            }
            foreach (var vtSata in vm.VtSataDisks)
            {
                vtSata.Path = PathUtil.Resolve(vm.Folder, vtSata.Path);
                if (string.IsNullOrWhiteSpace(vtSata.Format))
                {
                    vtSata.Format = "qcow2";
                }
            }
            if (string.IsNullOrWhiteSpace(vm.Name))
            {
                vm.Name = Path.GetFileName(vm.Folder);
            }
            if (string.IsNullOrWhiteSpace(vm.Hdd1Format))
            {
                vm.Hdd1Format = "qcow2";
            }
            if (string.IsNullOrWhiteSpace(vm.Hdd2Format))
            {
                vm.Hdd2Format = "qcow2";
            }
            vm.RtcBase = (vm.RtcBase ?? "").Trim().ToLowerInvariant();
            if (vm.RtcBase is not ("utc" or "localtime" or "custom"))
            {
                vm.RtcBase = "localtime";
            }
            vm.RtcDateTime ??= "";
            vm.RtcClock = (vm.RtcClock ?? "").Trim().ToLowerInvariant();
            if (vm.RtcClock is not ("host" or "rt" or "vm"))
            {
                vm.RtcClock = "host";
            }
            vm.RtcDriftfix = (vm.RtcDriftfix ?? "").Trim().ToLowerInvariant();
            if (vm.RtcDriftfix is not ("slew" or "none"))
            {
                vm.RtcDriftfix = "slew";
            }
            return vm;
        }
        catch
        {
            return null;
        }
    }

    public static void Save(Kt600Vm vm)
    {
        if (string.IsNullOrWhiteSpace(vm.Folder))
        {
            throw new InvalidOperationException("虚拟机目录尚未设置。");
        }

        Directory.CreateDirectory(vm.Folder);

        var stored = vm.Clone();
        stored.Folder = "";
        stored.Hdd1 = PathUtil.ToStorage(vm.Folder, vm.Hdd1);
        stored.Hdd2 = PathUtil.ToStorage(vm.Folder, vm.Hdd2);
        stored.Cdrom = PathUtil.ToStorage(vm.Folder, vm.Cdrom);
        stored.Sii3114Rom = RuntimeRom.ToStored(vm.Folder, vm.Sii3114Rom);
        foreach (var sata in stored.SataDisks)
        {
            sata.Path = PathUtil.ToStorage(vm.Folder, sata.Path);
        }
        foreach (var vtSata in stored.VtSataDisks)
        {
            vtSata.Path = PathUtil.ToStorage(vm.Folder, vtSata.Path);
        }

        var json = JsonSerializer.Serialize(stored, AppPaths.JsonOptions);
        var meta = Path.Combine(vm.Folder, MetaFileName);
        var tmp = meta + ".tmp";
        File.WriteAllText(tmp, json, new UTF8Encoding(false));
        File.Move(tmp, meta, overwrite: true);
    }

    public static string CreateVmFolder(string name)
    {
        Directory.CreateDirectory(AppPaths.VmRoot);
        var baseName = PathUtil.SanitizeFolderName(name);
        var folder = Path.Combine(AppPaths.VmRoot, baseName);
        var index = 2;
        while (Directory.Exists(folder))
        {
            folder = Path.Combine(AppPaths.VmRoot, $"{baseName} ({index})");
            index++;
        }
        Directory.CreateDirectory(folder);
        return folder;
    }

    public static Kt600Vm CreateDefault(string name)
    {
        var vm = new Kt600Vm { Name = string.IsNullOrWhiteSpace(name) ? "新建 KT600 虚拟机" : name.Trim() };
        vm.Folder = CreateVmFolder(vm.Name);
        return vm;
    }
}
