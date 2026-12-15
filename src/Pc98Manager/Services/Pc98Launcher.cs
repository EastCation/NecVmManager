using System.Diagnostics;
using System.IO;
using Pc98Manager.Models;

namespace Pc98Manager.Services;

public sealed class RunningVm
{
    public required Pc98Vm Vm { get; init; }
    public required Process Process { get; init; }
}

/// <summary>
/// 启动/停止 NP21W 进程。所有虚拟机共享同级的 Runtime\np21w.exe，
/// 每台虚拟机通过自己的 vm.np2cfg 指定磁盘和机型。
/// </summary>
public static class Pc98Launcher
{
    public static bool RuntimeReady => File.Exists(AppPaths.RuntimeExe);

    public static Process Start(Pc98Vm vm)
    {
        if (!RuntimeReady)
        {
            throw new FileNotFoundException("未找到模拟器运行时：" + AppPaths.RuntimeExe);
        }
        if (string.IsNullOrWhiteSpace(vm.Folder) || !Directory.Exists(vm.Folder))
        {
            throw new DirectoryNotFoundException("虚拟机目录不存在：" + vm.Folder);
        }

        var cfg = vm.GetConfigPath();
        Np21Config.Write(vm, cfg);

        var args = $"\"{cfg}\"";
        if (vm.Fullscreen)
        {
            args += " -f";
        }

        var psi = new ProcessStartInfo
        {
            FileName = AppPaths.RuntimeExe,
            Arguments = args,
            WorkingDirectory = AppPaths.RuntimeDir,
            UseShellExecute = false,
        };
        return Process.Start(psi) ?? throw new InvalidOperationException("无法启动 NP21W 进程。");
    }

    public static bool RequestStop(Process process, int gracefulWaitMs = 3000)
    {
        if (process.HasExited)
        {
            return true;
        }
        try
        {
            process.CloseMainWindow();
        }
        catch
        {
            // 忽略，稍后强制结束
        }

        if (process.WaitForExit(gracefulWaitMs))
        {
            return true;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(3000);
            }
        }
        catch
        {
            // 进程可能已经退出
        }
        return process.HasExited;
    }
}
