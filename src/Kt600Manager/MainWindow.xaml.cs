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
    private readonly Dictionary<string, string> _floppyRuntimePath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _usbStoragePath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _tempUsbDevices = new(StringComparer.OrdinalIgnoreCase);
    private MonitorWindow? _monitorWindow;
    private string _monitorKey = "";
    private bool _loaded;

    private delegate bool RuntimeAction(RunningVm running, out string error);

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

    private void ClearRuntimeState(string key)
    {
        _batteryRuntimeText.Remove(key);
        _cdRuntimePath.Remove(key);
        _floppyRuntimePath.Remove(key);
        _usbStoragePath.Remove(key);
        _tempUsbDevices.Remove(key);
    }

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
                ClearRuntimeState(key);
                if (string.Equals(_monitorKey, key, StringComparison.OrdinalIgnoreCase))
                {
                    _monitorWindow?.NotifyStopped();
                }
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
        _running.TryGetValue(key, out var runningEntry);
        var running = runningEntry != null && !runningEntry.Process.HasExited;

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

        // 运行时控制
        HardResetButton.IsEnabled = running;
        AcpiRebootButton.IsEnabled = running;
        AcpiPowerDownButton.IsEnabled = running;
        HardPowerOffButton.IsEnabled = running;
        SendCadButton.IsEnabled = running;
        MonitorButton.IsEnabled = running;
        RuntimeControlStateText.Text = running && runningEntry != null
            ? $"运行中 · 监控口 127.0.0.1:{runningEntry.MonitorPort}"
            : "启动后可用";

        // 可移动设备与 USB：运行中通过 HMP change/eject/drive_add/device_add 热操作，不写入配置
        var liveCd = _cdRuntimePath.TryGetValue(key, out var runtimeCd) ? runtimeCd : vm.Cdrom;
        RemovableStateText.Text = running
            ? "运行中 · 可实时切换 / 置空"
            : "未运行 · 仅光驱修改会保存到配置";
        CdPathText.Text = string.IsNullOrWhiteSpace(liveCd) ? "未插入光盘" : liveCd;
        CdPathText.ToolTip = string.IsNullOrWhiteSpace(liveCd) ? null : liveCd;
        CdChangeButton.IsEnabled = true;
        CdEjectButton.IsEnabled = !string.IsNullOrWhiteSpace(liveCd);

        var liveFloppy = _floppyRuntimePath.TryGetValue(key, out var runtimeFloppy) ? runtimeFloppy : "";
        FloppyChangeButton.IsEnabled = running;
        FloppyEjectButton.IsEnabled = running && !string.IsNullOrWhiteSpace(liveFloppy);
        FloppyPathText.Text = !running
            ? "启动后可临时挂载"
            : string.IsNullOrWhiteSpace(liveFloppy) ? "未挂载（临时）" : liveFloppy;
        FloppyPathText.ToolTip = string.IsNullOrWhiteSpace(liveFloppy) ? null : liveFloppy;

        var liveUsb = _usbStoragePath.TryGetValue(key, out var runtimeUsb) ? runtimeUsb : "";
        var usbAvailable = running && vm.UsbEnabled;
        UsbStorageChangeButton.Content = string.IsNullOrWhiteSpace(liveUsb) ? "挂载 VHD…" : "切换 VHD…";
        UsbStorageChangeButton.IsEnabled = usbAvailable;
        UsbStorageEjectButton.IsEnabled = usbAvailable && !string.IsNullOrWhiteSpace(liveUsb);
        if (!vm.UsbEnabled)
        {
            UsbStoragePathText.Text = "未启用 USB 控制器（请在编辑配置中启用并重新启动）";
        }
        else if (!running)
        {
            UsbStoragePathText.Text = "启动后可临时挂载（需要启用 USB）";
        }
        else
        {
            UsbStoragePathText.Text = string.IsNullOrWhiteSpace(liveUsb) ? "未挂载 USB 存储设备" : liveUsb;
        }
        UsbStoragePathText.ToolTip = string.IsNullOrWhiteSpace(liveUsb) ? null : liveUsb;
        UsbStorageChangeButton.ToolTip = usbAvailable
            ? "运行中临时将 VHD / VHDX / qcow2 / raw 磁盘映像挂载为 USB 存储设备"
            : vm.UsbEnabled ? "启动虚拟机后可用（不保存到配置）" : "需要虚拟机启用 USB 控制器";

        _tempUsbDevices.TryGetValue(key, out var tempUsb);
        UpdateTempUsbButton(TempUsbKbdButton, "kbd", "USB 键盘", vm.UsbKeyboard, running, vm.UsbEnabled, tempUsb);
        UpdateTempUsbButton(TempUsbMouseButton, "mouse", "USB 鼠标", vm.UsbMouse, running, vm.UsbEnabled, tempUsb);
        UpdateTempUsbButton(TempUsbTabletButton, "tablet", "USB 数位板", vm.UsbTablet, running, vm.UsbEnabled, tempUsb);

        _driveRows.Clear();
        AddDiskRow("主硬盘 (IDE #0)", vm.Hdd1, vm.Hdd1Format, isCd: false);
        AddDiskRow("第二硬盘 (IDE #2)", vm.Hdd2, vm.Hdd2Format, isCd: false);
        AddDiskRow("光驱 (IDE #1)", liveCd, "", isCd: true);
        if (!string.IsNullOrWhiteSpace(liveUsb))
        {
            AddDiskRow("USB 存储（临时）", liveUsb, QemuLauncher.DetectMediaFormat(liveUsb), isCd: false);
        }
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

    private static void UpdateTempUsbButton(Button button, string kind, string label, bool configEnabled,
        bool running, bool usbEnabled, HashSet<string>? attached)
    {
        if (configEnabled)
        {
            button.Content = $"{label}（配置已启用）";
            button.IsEnabled = false;
            button.ToolTip = "该设备已随启动配置启用，无需临时挂载";
            return;
        }
        if (!running)
        {
            button.Content = $"临时挂载 {label}";
            button.IsEnabled = false;
            button.ToolTip = "启动虚拟机后可用";
            return;
        }
        if (!usbEnabled)
        {
            button.Content = $"临时挂载 {label}";
            button.IsEnabled = false;
            button.ToolTip = "需要虚拟机启用 USB 控制器（请在编辑配置中启用并重新启动）";
            return;
        }
        var isAttached = attached != null && attached.Contains(kind);
        button.Content = isAttached ? $"卸载 {label}" : $"临时挂载 {label}";
        button.IsEnabled = true;
        button.ToolTip = isAttached ? $"运行中卸载临时 {label}" : $"运行中临时热插拔 QEMU 模拟 {label}";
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
        ClearRuntimeState(key);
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
        ClearRuntimeState(key);
        if (string.Equals(_monitorKey, key, StringComparison.OrdinalIgnoreCase))
        {
            _monitorWindow?.NotifyStopped();
        }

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
            ClearRuntimeState(key);
            if (string.Equals(_monitorKey, key, StringComparison.OrdinalIgnoreCase))
            {
                _monitorWindow?.NotifyStopped();
            }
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

    private RunningVm? GetRunningSelected(out VmItem? item, out string key)
    {
        item = SelectedItem;
        key = "";
        if (item == null)
        {
            return null;
        }
        key = KeyOf(item.Vm);
        if (!_running.TryGetValue(key, out var running) || running.Process.HasExited)
        {
            if (_running.Remove(key))
            {
                ClearRuntimeState(key);
            }
            UpdateDetail();
            MessageBox.Show(this, "虚拟机未在运行，无法执行该操作。", AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return null;
        }
        return running;
    }

    private void ShowRuntimeError(string title, string error)
    {
        MessageBox.Show(this, title + "：\n\n" + error, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void RunRuntimeAction(RunningVm running, RuntimeAction action, string successText, string failureTitle)
    {
        bool ok;
        string error;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            ok = action(running, out error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
        if (!ok)
        {
            ShowRuntimeError(failureTitle, error);
            return;
        }
        SetStatus(successText);
    }

    private static void SetDialogInitialDirectory(OpenFileDialog dialog, string? currentFile, string vmFolder)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(currentFile) && File.Exists(currentFile))
            {
                dialog.InitialDirectory = Path.GetDirectoryName(currentFile);
            }
            else if (Directory.Exists(vmFolder))
            {
                dialog.InitialDirectory = vmFolder;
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
    }

    private void HardReset_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out _);
        if (running == null || item == null)
        {
            return;
        }
        if (MessageBox.Show(this,
                $"确定要硬重启虚拟机“{item.Vm.Name}”吗？\n\n未保存的数据可能丢失。",
                AppPaths.ManagerTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        RunRuntimeAction(running, QemuLauncher.ResetSystem,
            $"已向虚拟机“{item.Vm.Name}”发送硬重启请求（system_reset）。", "硬重启失败");
    }

    private void AcpiReboot_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out _);
        if (running == null || item == null)
        {
            return;
        }
        if (MessageBox.Show(this,
                $"确定要重启虚拟机“{item.Vm.Name}”吗？\n\n未保存的数据可能丢失。",
                AppPaths.ManagerTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }
        // QEMU HMP 没有单独的 ACPI 重启命令，使用 system_reset 发送系统复位脉冲
        RunRuntimeAction(running, QemuLauncher.ResetSystem,
            $"已向虚拟机“{item.Vm.Name}”发送重启请求（system_reset）。", "重启失败");
    }

    private void AcpiPowerDown_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out _);
        if (running == null || item == null)
        {
            return;
        }
        RunRuntimeAction(running, QemuLauncher.AcpiPowerDown,
            $"已向虚拟机“{item.Vm.Name}”发送 ACPI 关机请求（system_powerdown），请等待客户机响应。", "ACPI 关机失败");
    }

    private void HardPowerOff_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out var key);
        if (running == null || item == null)
        {
            return;
        }
        if (MessageBox.Show(this,
                $"确定要硬关机（强制结束 QEMU 进程）虚拟机“{item.Vm.Name}”吗？\n\n" +
                "未保存的数据可能丢失。\n如需让客户机正常关机，请使用“ACPI 关机”。",
                AppPaths.ManagerTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        _stopping.Add(key);
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            QemuLauncher.RequestStop(running, gracefulWaitMs: 1500);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }

        if (running.Process.HasExited)
        {
            _running.Remove(key);
            _stopping.Remove(key);
            ClearRuntimeState(key);
            if (string.Equals(_monitorKey, key, StringComparison.OrdinalIgnoreCase))
            {
                _monitorWindow?.NotifyStopped();
            }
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
            SetStatus($"已硬关机虚拟机“{item.Vm.Name}”。");
        }
        else
        {
            _stopping.Remove(key);
            ShowRuntimeError("硬关机失败", "未能终止 QEMU 进程，请稍后重试或手动结束进程。");
        }
    }

    private void SendCad_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out _);
        if (running == null || item == null)
        {
            return;
        }
        RunRuntimeAction(running, QemuLauncher.SendCtrlAltDel,
            $"已向虚拟机“{item.Vm.Name}”发送 Ctrl+Alt+Del。", "发送 Ctrl+Alt+Del 失败");
    }

    private void OpenMonitor_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out _, out var key);
        if (running == null)
        {
            return;
        }
        if (_monitorWindow != null)
        {
            if (string.Equals(_monitorKey, key, StringComparison.OrdinalIgnoreCase))
            {
                _monitorWindow.Activate();
                return;
            }
            try
            {
                _monitorWindow.Close();
            }
            catch
            {
                // 忽略
            }
            _monitorWindow = null;
            _monitorKey = "";
        }

        var window = new MonitorWindow(running) { Owner = this };
        _monitorWindow = window;
        _monitorKey = key;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_monitorWindow, window))
            {
                _monitorWindow = null;
                _monitorKey = "";
            }
        };
        window.Show();
    }

    private void FloppyChange_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out var key);
        if (running == null || item == null)
        {
            return;
        }
        var current = _floppyRuntimePath.TryGetValue(key, out var live) ? live : "";
        var dialog = new OpenFileDialog
        {
            Title = "选择软盘映像（临时挂载）",
            Filter = "软盘映像|*.img;*.ima;*.dsk;*.flp;*.raw;*.bin|所有文件|*.*",
            CheckFileExists = true
        };
        SetDialogInitialDirectory(dialog, current, item.Vm.Folder);
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var fullPath = Path.GetFullPath(dialog.FileName);
        bool ok;
        string error;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            ok = QemuLauncher.ChangeFloppy(running, fullPath, out error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
        if (!ok)
        {
            ShowRuntimeError("切换软盘失败", error);
            return;
        }
        _floppyRuntimePath[key] = fullPath;
        UpdateDetail();
        SetStatus($"已临时挂载软盘：{fullPath}（不保存到配置）");
    }

    private void FloppyEject_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out var key);
        if (running == null || item == null)
        {
            return;
        }
        bool ok;
        string error;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            ok = QemuLauncher.EjectFloppy(running, out error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
        if (!ok)
        {
            ShowRuntimeError("弹出软盘失败", error);
            return;
        }
        _floppyRuntimePath[key] = "";
        UpdateDetail();
        SetStatus($"已弹出虚拟机“{item.Vm.Name}”的软盘并置空 floppy0（不保存到配置）。");
    }

    private void UsbStorageChange_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out var key);
        if (running == null || item == null)
        {
            return;
        }
        var vm = item.Vm;
        if (!vm.UsbEnabled)
        {
            MessageBox.Show(this, "该虚拟机未启用 USB 控制器，请先在“编辑配置”中启用 USB 并重新启动。",
                AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var current = _usbStoragePath.TryGetValue(key, out var live) ? live : "";
        var alreadyMounted = !string.IsNullOrWhiteSpace(current);
        var dialog = new OpenFileDialog
        {
            Title = alreadyMounted ? "切换 USB 存储设备映像" : "选择要临时挂载为 USB 存储设备的磁盘映像",
            Filter = "虚拟磁盘映像|*.vhd;*.vhdx;*.vpc;*.qcow2;*.qcow;*.raw;*.img;*.bin;*.vmdk|所有文件|*.*",
            CheckFileExists = true
        };
        SetDialogInitialDirectory(dialog, current, vm.Folder);
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        var fullPath = Path.GetFullPath(dialog.FileName);
        bool ok;
        string error;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            ok = QemuLauncher.MountUsbStorage(running, fullPath, alreadyMounted, out error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
        if (!ok)
        {
            ShowRuntimeError(alreadyMounted ? "切换 USB 存储设备失败" : "挂载 USB 存储设备失败", error);
            return;
        }
        _usbStoragePath[key] = fullPath;
        UpdateDetail();
        SetStatus(alreadyMounted
            ? $"已切换临时 USB 存储设备介质：{fullPath}"
            : $"已临时挂载 USB 存储设备：{fullPath}（客户机中应识别为可移动磁盘）");
    }

    private void UsbStorageEject_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out var key);
        if (running == null || item == null)
        {
            return;
        }
        if (!item.Vm.UsbEnabled)
        {
            MessageBox.Show(this, "该虚拟机未启用 USB 控制器。",
                AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        bool ok;
        string error;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            ok = QemuLauncher.EjectUsbStorage(running, out error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
        if (!ok)
        {
            ShowRuntimeError("拔出 USB 存储设备失败", error);
            return;
        }
        _usbStoragePath.Remove(key);
        UpdateDetail();
        SetStatus($"已拔出/置空虚拟机“{item.Vm.Name}”的临时 USB 存储设备（不保存到配置）。");
    }

    private void TempUsbDevice_Click(object sender, RoutedEventArgs e)
    {
        var running = GetRunningSelected(out var item, out var key);
        if (running == null || item == null)
        {
            return;
        }
        var vm = item.Vm;
        if (!vm.UsbEnabled)
        {
            MessageBox.Show(this, "该虚拟机未启用 USB 控制器，请先在“编辑配置”中启用 USB 并重新启动。",
                AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string kind;
        string label;
        bool configEnabled;
        if (ReferenceEquals(sender, TempUsbKbdButton))
        {
            kind = "kbd";
            label = "USB 键盘";
            configEnabled = vm.UsbKeyboard;
        }
        else if (ReferenceEquals(sender, TempUsbMouseButton))
        {
            kind = "mouse";
            label = "USB 鼠标";
            configEnabled = vm.UsbMouse;
        }
        else if (ReferenceEquals(sender, TempUsbTabletButton))
        {
            kind = "tablet";
            label = "USB 数位板";
            configEnabled = vm.UsbTablet;
        }
        else
        {
            return;
        }
        if (configEnabled)
        {
            return;
        }

        if (!_tempUsbDevices.TryGetValue(key, out var attached))
        {
            attached = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _tempUsbDevices[key] = attached;
        }
        var isAttached = attached.Contains(kind);
        bool ok;
        string error;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            if (isAttached)
            {
                ok = QemuLauncher.RemoveTempUsbDevice(running, kind, out error);
            }
            else
            {
                ok = QemuLauncher.AddTempUsbDevice(running, kind, out error);
            }
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
        if (!ok)
        {
            ShowRuntimeError(isAttached ? $"卸载 {label} 失败" : $"临时挂载 {label} 失败", error);
            return;
        }

        if (isAttached)
        {
            attached.Remove(kind);
        }
        else
        {
            attached.Add(kind);
        }
        UpdateDetail();
        SetStatus(isAttached
            ? $"已卸载临时 {label}（不保存到配置）。"
            : $"已临时挂载 {label}（不保存到配置）。");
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
