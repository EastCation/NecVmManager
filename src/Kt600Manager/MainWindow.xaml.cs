using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Kt600Manager.Models;
using Kt600Manager.Services;

namespace Kt600Manager;

public partial class MainWindow : Window
{
    private sealed class DriveInfoRow
    {
        public required string Label { get; init; }
        public required string Path { get; init; }
        public required string Status { get; init; }
        public required Brush StatusBrush { get; init; }
    }

    private static readonly Brush OkBrush = new SolidColorBrush(Color.FromRgb(0x1A, 0x7F, 0x37));
    private static readonly Brush MissingBrush = new SolidColorBrush(Color.FromRgb(0xCF, 0x22, 0x2E));
    private static readonly Brush IdleBrush = new SolidColorBrush(Color.FromRgb(0x6E, 0x77, 0x81));

    private readonly ObservableCollection<VmItem> _items = new();
    private readonly ObservableCollection<DriveInfoRow> _driveRows = new();
    private readonly Dictionary<string, RunningVm> _running = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _stopping = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _batteryRuntimeText = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _cdRuntimePath = new(StringComparer.OrdinalIgnoreCase);
    private bool _loaded;

    public MainWindow()
    {
        InitializeComponent();
        VmList.ItemsSource = _items;
        DriveList.ItemsSource = _driveRows;
        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_loaded)
        {
            return;
        }
        _loaded = true;
        AppPaths.LoadSettings();
        var ready = QemuLauncher.RuntimeReady;
        RuntimeStatusText.Text = ready ? "运行时：已就绪" : "运行时：缺少 QEMU 或固件文件";
        RuntimeStatusText.Foreground = ready ? OkBrush : MissingBrush;
        RefreshList();
        SetStatus(ready
            ? $"虚拟机目录：{AppPaths.VmRoot}"
            : $"运行时文件不完整，请检查：{AppPaths.RuntimeDir}");
    }

    private string KeyOf(Kt600Vm vm) => Path.GetFullPath(vm.Folder);

    private static string ShortRtcDateTime(string? value)
    {
        var text = (value ?? "").Replace('T', ' ').Trim();
        if (text.Length >= 16)
        {
            return text[..16];
        }
        return text;
    }

    private void RefreshList(string? selectFolder = null)
    {
        var current = selectFolder;
        if (current == null && VmList.SelectedItem is VmItem selected)
        {
            current = selected.Vm.Folder;
        }

        foreach (var key in _running.Keys.ToList())
        {
            if (_running[key].Process.HasExited)
            {
                _running.Remove(key);
                _cdRuntimePath.Remove(key);
            }
        }

        _items.Clear();
        foreach (var vm in VmStore.LoadAll())
        {
            _items.Add(new VmItem(vm, _running.ContainsKey(KeyOf(vm))));
        }

        VmCountText.Text = $"{_items.Count} 台";
        EmptyPanel.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        VmItem? target = null;
        if (!string.IsNullOrEmpty(current))
        {
            target = _items.FirstOrDefault(i => string.Equals(i.Vm.Folder, current, StringComparison.OrdinalIgnoreCase));
        }
        VmList.SelectedItem = target ?? _items.FirstOrDefault();
        if (VmList.SelectedItem == null)
        {
            UpdateDetail();
        }
    }

    private VmItem? SelectedItem => VmList.SelectedItem as VmItem;

    private void VmList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateDetail();
    }

    private void UpdateDetail()
    {
        var item = SelectedItem;
        if (item == null)
        {
            DetailPanel.Visibility = Visibility.Collapsed;
            NoSelectionPanel.Visibility = Visibility.Visible;
            return;
        }

        DetailPanel.Visibility = Visibility.Visible;
        NoSelectionPanel.Visibility = Visibility.Collapsed;

        var vm = item.Vm;
        var key = KeyOf(vm);
        var running = _running.ContainsKey(key) && !_running[key].Process.HasExited;

        DetailName.Text = vm.Name;
        DetailFolder.Text = vm.Folder;
        DetailStatusBadge.Background = item.StatusBg;
        DetailStatusText.Text = item.StatusText;
        DetailStatusText.Foreground = item.StatusBrush;

        SummaryMemory.Text = $"{vm.MemoryMb} MB";
        var cpuLabel = vm.Cpu == "host" ? "宿主 CPU" : vm.Cpu;
        SummaryCpu.Text = $"{cpuLabel} · {(vm.Accelerator == "whpx" ? "WHPX" : "TCG")}";
        var biosLabel = string.Equals(vm.Bios, "OVMF-IA32.fd", StringComparison.OrdinalIgnoreCase) ? "UEFI (OVMF-IA32)" : "传统 BIOS";
        SummaryBios.Text = $"{biosLabel} · {(vm.BootOrder == "dc" ? "光驱优先" : "硬盘优先")}";
        var vgaLabel = string.Equals(vm.Vga, "voodoo3", StringComparison.OrdinalIgnoreCase) ? "Voodoo3" : "标准 VGA";
        var displayLabel = string.Equals(vm.DisplayBackend, "gtk", StringComparison.OrdinalIgnoreCase) ? "GTK" : "SDL";
        SummaryVga.Text = $"{vgaLabel} · {displayLabel}";

        var rtcBase = (vm.RtcBase ?? "localtime").ToLowerInvariant();
        var rtcBaseLabel = rtcBase switch
        {
            "utc" => "UTC 时间",
            "custom" => string.IsNullOrWhiteSpace(vm.RtcDateTime)
                ? "指定时间"
                : ShortRtcDateTime(vm.RtcDateTime),
            _ => "本地时间",
        };
        var rtcClockLabel = (vm.RtcClock ?? "host").ToLowerInvariant() switch
        {
            "rt" => "单调时钟",
            "vm" => "虚拟时钟",
            _ => "宿主时钟",
        };
        SummaryRtc.Text = $"{rtcBaseLabel} · {rtcClockLabel}";
        SummaryRtc.ToolTip = QemuLauncher.TryBuildRtcArgument(vm, out var rtcArg, out _)
            ? "-rtc " + rtcArg
            : "日期时间配置无效";

        // 电池
        if (!vm.BatteryEnabled)
        {
            BatteryStateText.Text = "未启用电池（可在“编辑配置”中启用）";
        }
        else if (_batteryRuntimeText.TryGetValue(key, out var liveText))
        {
            BatteryStateText.Text = liveText;
        }
        else
        {
            BatteryStateText.Text = running
                ? $"启动时：{vm.BatteryCharge}% · {(vm.BatteryCharging ? "充电中" : "未充电")}"
                : $"初始设置：{vm.BatteryCharge}% · {(vm.BatteryCharging ? "充电中" : "未充电")}";
        }
        BatteryChargeBox.Text = vm.BatteryCharge.ToString();
        BatteryChargingBox.IsChecked = vm.BatteryCharging;
        BatteryChargeBox.IsEnabled = running && vm.BatteryEnabled;
        BatteryChargingBox.IsEnabled = running && vm.BatteryEnabled;
        BatteryApplyButton.IsEnabled = running && vm.BatteryEnabled;

        // 光驱：运行中可通过 HMP change/eject 实时切换，未运行时修改保存到配置
        var liveCd = _cdRuntimePath.TryGetValue(key, out var runtimeCd) ? runtimeCd : vm.Cdrom;
        CdStateText.Text = running
            ? "运行中 · 可实时切换 / 弹出"
            : "未运行 · 修改将保存到启动配置";
        CdPathText.Text = string.IsNullOrWhiteSpace(liveCd) ? "未插入光盘" : liveCd;
        CdPathText.ToolTip = string.IsNullOrWhiteSpace(liveCd) ? null : liveCd;
        CdChangeButton.IsEnabled = true;
        CdEjectButton.IsEnabled = !string.IsNullOrWhiteSpace(liveCd);

        _driveRows.Clear();
        AddDiskRow("主硬盘 (IDE #0)", vm.Hdd1, vm.Hdd1Format, isCd: false);
        AddDiskRow("第二硬盘 (IDE #2)", vm.Hdd2, vm.Hdd2Format, isCd: false);
        AddDiskRow("光驱 (IDE #1)", liveCd, "", isCd: true);
        vm.EnsureVtSataSlots();
        if (vm.VtSataEnabled)
        {
            for (var i = 0; i < 2; i++)
            {
                AddDiskRow($"VT8237 SATA {i} (sata.{i})", vm.VtSataDisks[i].Path, vm.VtSataDisks[i].Format, isCd: false);
            }
        }
        if (vm.Sii3114Enabled || vm.AnySataDisk)
        {
            vm.EnsureSataSlots();
            for (var i = 0; i < 4; i++)
            {
                AddDiskRow($"SiI3114 端口 {i} (sata2.{i})", vm.SataDisks[i].Path, vm.SataDisks[i].Format, isCd: false);
            }
        }

        StartButton.IsEnabled = !running;
        StopButton.IsEnabled = running;
    }

    private void AddDiskRow(string label, string path, string format, bool isCd)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            _driveRows.Add(new DriveInfoRow { Label = label, Path = "未连接", Status = "", StatusBrush = IdleBrush });
            return;
        }

        if (!File.Exists(path))
        {
            _driveRows.Add(new DriveInfoRow { Label = label, Path = path, Status = "文件不存在", StatusBrush = MissingBrush });
            return;
        }

        string status;
        if (isCd)
        {
            status = "就绪 · 光盘映像";
        }
        else
        {
            var info = QemuImageService.DescribeImage(path);
            // 用配置中明确指定的格式替换按扩展名推断的格式，避免歧义
            var parts = info.Split(" · ");
            if (parts.Length >= 2)
            {
                parts[1] = string.IsNullOrWhiteSpace(format) ? parts[1] : format;
                status = string.Join(" · ", parts);
            }
            else
            {
                status = info;
            }
        }

        _driveRows.Add(new DriveInfoRow { Label = label, Path = path, Status = status, StatusBrush = OkBrush });
    }

    private void SetStatus(string text)
    {
        StatusText.Text = text;
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshList();
        SetStatus("列表已刷新。");
    }

    private void OpenVmRoot_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.VmRoot);
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{AppPaths.VmRoot}\"", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法打开虚拟机目录：\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void NewVm_Click(object sender, RoutedEventArgs e)
    {
        Kt600Vm vm;
        try
        {
            vm = VmStore.CreateDefault("新建 KT600 虚拟机");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法创建虚拟机目录：\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var dialog = new EditVmWindow(vm, isNew: true) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            try
            {
                RenameNewVmFolderToMatchName(vm);
                VmStore.Save(vm);
                RefreshList(vm.Folder);
                SetStatus($"已创建虚拟机“{vm.Name}”。可在“编辑配置”中创建或挂载硬盘与光盘映像。");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存虚拟机配置失败：\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        else
        {
            try
            {
                if (Directory.Exists(vm.Folder) &&
                    !string.Equals(Path.GetFullPath(vm.Folder), Path.GetFullPath(AppPaths.VmRoot), StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(vm.Folder, recursive: true);
                }
            }
            catch
            {
                // 忽略清理失败
            }
            RefreshList();
        }
    }

    private static void RenameNewVmFolderToMatchName(Kt600Vm vm)
    {
        try
        {
            var oldFolder = vm.Folder;
            var target = Path.Combine(AppPaths.VmRoot, PathUtil.SanitizeFolderName(vm.Name));
            if (string.Equals(Path.GetFullPath(oldFolder), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase) ||
                Directory.Exists(target))
            {
                return;
            }
            Directory.Move(oldFolder, target);
            vm.Hdd1 = PathUtil.RemapFolder(vm.Hdd1, oldFolder, target);
            vm.Hdd2 = PathUtil.RemapFolder(vm.Hdd2, oldFolder, target);
            vm.Cdrom = PathUtil.RemapFolder(vm.Cdrom, oldFolder, target);
            vm.Sii3114Rom = PathUtil.RemapFolder(vm.Sii3114Rom, oldFolder, target);
            if (vm.SataDisks != null)
            {
                foreach (var sata in vm.SataDisks)
                {
                    sata.Path = PathUtil.RemapFolder(sata.Path, oldFolder, target);
                }
            }
            if (vm.VtSataDisks != null)
            {
                foreach (var vtSata in vm.VtSataDisks)
                {
                    vtSata.Path = PathUtil.RemapFolder(vtSata.Path, oldFolder, target);
                }
            }
            vm.Folder = target;
        }
        catch
        {
            // 重命名失败时保留原目录，不影响新建流程
        }
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null)
        {
            return;
        }
        if (_running.ContainsKey(KeyOf(item.Vm)))
        {
            MessageBox.Show(this, "虚拟机正在运行，请先停止后再编辑配置。", AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var edited = item.Vm.Clone();
        var dialog = new EditVmWindow(edited, isNew: false) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            try
            {
                VmStore.Save(edited);
                RefreshList(edited.Folder);
                SetStatus($"已保存虚拟机“{edited.Name}”的配置。");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存虚拟机配置失败：\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null)
        {
            return;
        }
        var key = KeyOf(item.Vm);
        if (_running.ContainsKey(key))
        {
            SetStatus("虚拟机已经在运行。");
            return;
        }

        RunningVm running;
        try
        {
            running = QemuLauncher.Start(item.Vm);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "启动虚拟机失败：\n\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            SetStatus("启动失败：" + ex.Message);
            return;
        }

        var startTime = DateTime.Now;
        _running[key] = running;
        _batteryRuntimeText.Remove(key);
        _cdRuntimePath.Remove(key);
        _stopping.Remove(key);

        // Process.Exited 在线程池线程触发，必须切回 UI 线程再更新界面
        running.Process.Exited += (_, _) => Dispatcher.BeginInvoke(() => OnProcessExited(key, item, running, startTime));
        if (running.Process.HasExited)
        {
            // 进程可能在事件订阅前就已退出
            Dispatcher.BeginInvoke(() => OnProcessExited(key, item, running, startTime));
        }

        var alive = !running.Process.HasExited;
        item.SetRunning(alive);
        UpdateDetail();
        if (alive)
        {
            SetStatus($"正在运行虚拟机“{item.Vm.Name}” · 监控口 127.0.0.1:{running.MonitorPort} · 日志：{running.LogPath}");
        }
    }

    private void OnProcessExited(string key, VmItem item, RunningVm running, DateTime startTime)
    {
        if (!_running.ContainsKey(key))
        {
            return;
        }
        _running.Remove(key);
        var intentional = _stopping.Remove(key);
        _batteryRuntimeText.Remove(key);
        _cdRuntimePath.Remove(key);

        try
        {
            running.LogWriter?.Dispose();
            running.LogWriter = null;
        }
        catch
        {
            // 忽略
        }

        var exitCode = -1;
        try { exitCode = running.Process.ExitCode; } catch { }

        item.SetRunning(false);
        if (ReferenceEquals(VmList.SelectedItem, item))
        {
            UpdateDetail();
        }

        var wasRunningFor = (DateTime.Now - startTime).TotalSeconds;
        if (!intentional && (exitCode != 0 || wasRunningFor < 8))
        {
            var tail = QemuLauncher.ReadLogTail(running.LogPath, 18);
            var message = exitCode == 0
                ? "QEMU 已退出。"
                : $"QEMU 异常退出（退出码 {exitCode}）。";
            if (!string.IsNullOrWhiteSpace(tail))
            {
                message += "\n\n日志末尾（qemu.log）：\n" + tail;
            }
            SetStatus(exitCode == 0 ? "虚拟机已退出。" : $"虚拟机异常退出（退出码 {exitCode}），请查看 qemu.log。");
            MessageBox.Show(this, message, AppPaths.ManagerTitle, MessageBoxButton.OK,
                exitCode == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
            return;
        }

        SetStatus($"虚拟机“{item.Vm.Name}”已停止。");
    }

    private void Stop_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null)
        {
            return;
        }
        var key = KeyOf(item.Vm);
        if (!_running.TryGetValue(key, out var running))
        {
            item.SetRunning(false);
            UpdateDetail();
            return;
        }

        _stopping.Add(key);
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            // 先通过监控口发送 quit，超时后再强制结束进程
            QemuLauncher.RequestStop(running);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }

        if (running.Process.HasExited)
        {
            _running.Remove(key);
            _stopping.Remove(key);
            _batteryRuntimeText.Remove(key);
            _cdRuntimePath.Remove(key);
            try
            {
                running.LogWriter?.Dispose();
                running.LogWriter = null;
            }
            catch
            {
                // 忽略
            }
            item.SetRunning(false);
            UpdateDetail();
            SetStatus($"已停止虚拟机“{item.Vm.Name}”。");
        }
    }

    private void BatteryApply_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null)
        {
            return;
        }
        var vm = item.Vm;
        var key = KeyOf(vm);
        if (!_running.TryGetValue(key, out var running) || running.Process.HasExited)
        {
            MessageBox.Show(this, "虚拟机未在运行，无法实时修改电池状态。", AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!vm.BatteryEnabled)
        {
            MessageBox.Show(this, "该虚拟机未启用电池设备，请先在“编辑配置”中启用并重新启动。", AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!int.TryParse((BatteryChargeBox.Text ?? "").Trim(), out var charge) || charge < 0 || charge > 100)
        {
            MessageBox.Show(this, "电量必须是 0 到 100 之间的整数。", AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var charging = BatteryChargingBox.IsChecked == true;

        if (!QemuLauncher.SendMonitorCommand(running.MonitorPort, $"change battery {charge}", out var response1) ||
            !QemuLauncher.SendMonitorCommand(running.MonitorPort, $"change battery {(charging ? "on" : "off")}", out var response2))
        {
            MessageBox.Show(this, "无法连接 QEMU 监控口 127.0.0.1:" + running.MonitorPort + "。", AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var combined = (response1 + " " + response2).Trim();
        if (combined.Contains("Error", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "修改电池状态失败：\n\n" + combined, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // 同步内存中的状态，便于界面显示（vm.json 中的初始配置保持不变）
        vm.BatteryCharge = charge;
        vm.BatteryCharging = charging;
        var liveText = $"当前：{charge}% · {(charging ? "充电中" : "未充电")}（已实时应用）";
        _batteryRuntimeText[key] = liveText;
        UpdateDetail();
        SetStatus($"电池状态已更新为 {charge}% · {(charging ? "充电中" : "未充电")}。");
    }

    private void CdChange_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null)
        {
            return;
        }
        var vm = item.Vm;
        var key = KeyOf(vm);
        var runningVm = _running.TryGetValue(key, out var candidate) && !candidate.Process.HasExited ? candidate : null;
        var currentCd = _cdRuntimePath.TryGetValue(key, out var liveCd) ? liveCd : vm.Cdrom;

        var dialog = new OpenFileDialog
        {
            Title = runningVm != null ? "切换运行中的光盘映像" : "选择光盘映像",
            Filter = "光盘映像|*.iso;*.cue;*.mds;*.ccd;*.nrg;*.cdm;*.img|所有文件|*.*",
            CheckFileExists = true
        };
        try
        {
            if (!string.IsNullOrWhiteSpace(currentCd) && File.Exists(currentCd))
            {
                dialog.InitialDirectory = Path.GetDirectoryName(currentCd);
            }
            else if (Directory.Exists(vm.Folder))
            {
                dialog.InitialDirectory = vm.Folder;
            }
            else if (Directory.Exists(AppPaths.RuntimeDir))
            {
                dialog.InitialDirectory = AppPaths.RuntimeDir;
            }
        }
        catch
        {
            // 初始目录设置失败不影响选择文件
        }

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var fullPath = Path.GetFullPath(dialog.FileName);
        if (runningVm != null)
        {
            bool ok;
            string error;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                ok = QemuLauncher.ChangeCdrom(runningVm, fullPath, out error);
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
            if (!ok)
            {
                MessageBox.Show(this, "切换光盘失败：\n\n" + error, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _cdRuntimePath[key] = fullPath;
            UpdateDetail();
            SetStatus($"已将运行中的光盘切换为：{fullPath}");
        }
        else
        {
            vm.Cdrom = fullPath;
            try
            {
                VmStore.Save(vm);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存光驱配置失败：\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            RefreshList(vm.Folder);
            SetStatus($"已设置光驱映像：{fullPath}（下次启动生效）");
        }
    }

    private void CdEject_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null)
        {
            return;
        }
        var vm = item.Vm;
        var key = KeyOf(vm);
        var runningVm = _running.TryGetValue(key, out var candidate) && !candidate.Process.HasExited ? candidate : null;

        if (runningVm != null)
        {
            bool ok;
            string error;
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                ok = QemuLauncher.EjectCdrom(runningVm, out error);
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
            if (!ok)
            {
                MessageBox.Show(this, "弹出光盘失败：\n\n" + error, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _cdRuntimePath[key] = "";
            UpdateDetail();
            SetStatus($"已弹出虚拟机“{vm.Name}”的光盘。");
        }
        else
        {
            vm.Cdrom = "";
            try
            {
                VmStore.Save(vm);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存光驱配置失败：\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            RefreshList(vm.Folder);
            SetStatus($"已弹出虚拟机“{vm.Name}”的光盘（已清空配置）。");
        }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null)
        {
            return;
        }
        if (!Directory.Exists(item.Vm.Folder))
        {
            MessageBox.Show(this, "虚拟机目录不存在：\n" + item.Vm.Folder, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = $"\"{item.Vm.Folder}\"", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法打开文件夹：\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ViewLog_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null)
        {
            return;
        }
        var log = Path.Combine(item.Vm.Folder, "qemu.log");
        if (!File.Exists(log))
        {
            MessageBox.Show(this, "尚未生成日志文件。启动一次虚拟机后会在此位置生成 qemu.log。", AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = "notepad.exe", Arguments = $"\"{log}\"", UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "无法打开日志文件：\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var item = SelectedItem;
        if (item == null)
        {
            return;
        }
        if (_running.ContainsKey(KeyOf(item.Vm)))
        {
            MessageBox.Show(this, "虚拟机正在运行，请先停止后再删除。", AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var vm = item.Vm;
        var answer = MessageBox.Show(this,
            $"确定要删除虚拟机“{vm.Name}”吗？\n\n" +
            $"目录：{vm.Folder}\n\n" +
            "“是”：删除整个虚拟机目录（包括其中的磁盘映像，不可恢复）。\n" +
            "“否”：仅从列表移除，保留目录和磁盘映像。\n" +
            "“取消”：不做任何操作。",
            AppPaths.ManagerTitle, MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
        if (answer == MessageBoxResult.Cancel)
        {
            return;
        }

        try
        {
            if (answer == MessageBoxResult.Yes)
            {
                if (Directory.Exists(vm.Folder))
                {
                    Directory.Delete(vm.Folder, recursive: true);
                }
                SetStatus($"已删除虚拟机“{vm.Name}”及其目录。");
            }
            else
            {
                var meta = Path.Combine(vm.Folder, VmStore.MetaFileName);
                if (File.Exists(meta))
                {
                    File.Delete(meta);
                }
                SetStatus($"已将虚拟机“{vm.Name}”从列表移除（磁盘文件已保留）。");
            }
            RefreshList();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "删除失败：\n\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
