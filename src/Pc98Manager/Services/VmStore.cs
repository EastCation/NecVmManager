using System.IO;
using System.Text;
using System.Text.Json;
using Pc98Manager.Models;

namespace Pc98Manager.Services;

/// <summary>
/// 负责虚拟机目录与 vm.json 的读写。vm.json 是可编辑配置的唯一来源，
/// 每次启动 NP21W 前都会根据它重新生成 vm.np2cfg。
/// </summary>
public static class VmStore
{
    public const string MetaFileName = "vm.json";

    public static List<Pc98Vm> LoadAll()
    {
        var result = new List<Pc98Vm>();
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

    public static Pc98Vm? TryLoad(string folder)
    {
        var meta = Path.Combine(folder, MetaFileName);
        if (!File.Exists(meta))
        {
            return null;
        }

        try
        {
            var vm = JsonSerializer.Deserialize<Pc98Vm>(File.ReadAllText(meta, Encoding.UTF8), AppPaths.JsonOptions);
            if (vm == null)
            {
                return null;
            }
            vm.Folder = Path.GetFullPath(folder);
            vm.Fdd1 = PathUtil.Resolve(vm.Folder, vm.Fdd1);
            vm.Fdd2 = PathUtil.Resolve(vm.Folder, vm.Fdd2);
            vm.Hdd1 = PathUtil.Resolve(vm.Folder, vm.Hdd1);
            vm.Hdd2 = PathUtil.Resolve(vm.Folder, vm.Hdd2);
            vm.Hdd4 = PathUtil.Resolve(vm.Folder, vm.Hdd4);
            vm.Cdrom = PathUtil.Resolve(vm.Folder, vm.Cdrom);
            vm.ScsiHdd0 = PathUtil.Resolve(vm.Folder, vm.ScsiHdd0);
            vm.ScsiHdd1 = PathUtil.Resolve(vm.Folder, vm.ScsiHdd1);
            vm.ScsiHdd2 = PathUtil.Resolve(vm.Folder, vm.ScsiHdd2);
            vm.ScsiHdd3 = PathUtil.Resolve(vm.Folder, vm.ScsiHdd3);
            if (string.IsNullOrWhiteSpace(vm.Name))
            {
                vm.Name = Path.GetFileName(vm.Folder);
            }
            return vm;
        }
        catch
        {
            return null;
        }
    }

    public static void Save(Pc98Vm vm)
    {
        if (string.IsNullOrWhiteSpace(vm.Folder))
        {
            throw new InvalidOperationException("虚拟机目录尚未设置。");
        }

        Directory.CreateDirectory(vm.Folder);

        var stored = vm.Clone();
        stored.Folder = "";
        stored.Fdd1 = PathUtil.ToStorage(vm.Folder, vm.Fdd1);
        stored.Fdd2 = PathUtil.ToStorage(vm.Folder, vm.Fdd2);
        stored.Hdd1 = PathUtil.ToStorage(vm.Folder, vm.Hdd1);
        stored.Hdd2 = PathUtil.ToStorage(vm.Folder, vm.Hdd2);
        stored.Hdd4 = PathUtil.ToStorage(vm.Folder, vm.Hdd4);
        stored.Cdrom = PathUtil.ToStorage(vm.Folder, vm.Cdrom);
        stored.ScsiHdd0 = PathUtil.ToStorage(vm.Folder, vm.ScsiHdd0);
        stored.ScsiHdd1 = PathUtil.ToStorage(vm.Folder, vm.ScsiHdd1);
        stored.ScsiHdd2 = PathUtil.ToStorage(vm.Folder, vm.ScsiHdd2);
        stored.ScsiHdd3 = PathUtil.ToStorage(vm.Folder, vm.ScsiHdd3);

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

    public static Pc98Vm CreateDefault(string name)
    {
        var vm = new Pc98Vm { Name = string.IsNullOrWhiteSpace(name) ? "新建 PC-98 虚拟机" : name.Trim() };
        vm.Folder = CreateVmFolder(vm.Name);
        return vm;
    }
}
