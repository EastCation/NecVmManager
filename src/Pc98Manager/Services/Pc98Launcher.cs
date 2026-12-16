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
/// 启动/停止 NP21W 进程。32 位软件模拟版位于 Runtime\np21w.exe，
/// 64 位 WHPX 加速版位于 Runtime\x64\np21w.exe（同目录使用 64 位 NVL.DLL）。
/// 每台虚拟机通过自己的 vm.np2cfg 指定磁盘和机型。
/// </summary>
public static class Pc98Launcher
{
    public static bool RuntimeReady =>
        File.Exists(AppPaths.RuntimeExe) || File.Exists(AppPaths.RuntimeWhpxExe);

    public static string GetRuntimeExe(bool useWhpx) =>
        useWhpx ? AppPaths.RuntimeWhpxExe : AppPaths.RuntimeExe;

    public static string GetWorkingDirectory(bool useWhpx) =>
        useWhpx ? AppPaths.RuntimeX64Dir : AppPaths.RuntimeDir;

    public static Process Start(Pc98Vm vm, bool? useWhpxOverride = null)
    {
        var useWhpx = useWhpxOverride ?? vm.UsesWhpx;
        var exePath = GetRuntimeExe(useWhpx);
        if (!File.Exists(exePath))
        {
            throw new FileNotFoundException(
                (useWhpx ? "未找到 WHPX 模拟器运行时：" : "未找到模拟器运行时：") + exePath,
                exePath);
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
            FileName = exePath,
            Arguments = args,
            WorkingDirectory = GetWorkingDirectory(useWhpx),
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
