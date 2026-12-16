using System.Windows.Input;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Pc98Manager.Models;
using Pc98Manager.Services;

namespace Pc98Manager;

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
    private bool _loaded;

    public MainWindow()
    {
        InitializeComponent();
        VmList.ItemsSource = _items;
        DriveList.ItemsSource = _driveRows;
        Loaded += MainWindow_Loaded;
        Closing += (_, _) => { /* 让模拟器进程继续运行，管理器可随时重新打开并管理 */ };
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_loaded)
        {
            return;
        }
        _loaded = true;
        AppPaths.LoadSettings();
        var ready = Pc98Launcher.RuntimeReady;
        RuntimeStatusText.Text = ready ? "运行时：已就绪" : "运行时：缺少 Runtime\\np21w.exe";
        RuntimeStatusText.Foreground = ready ? OkBrush : MissingBrush;
        RefreshList();
        SetStatus(ready
            ? $"虚拟机目录：{AppPaths.VmRoot}"
            : $"未找到模拟器：{AppPaths.RuntimeExe}，请确认 Runtime 目录完整。");
    }

    private string KeyOf(Pc98Vm vm) => Path.GetFullPath(vm.Folder);

    private void RefreshList(string? selectFolder = null)
    {
        var current = selectFolder;
        if (current == null && VmList.SelectedItem is VmItem selected)
        {
            current = selected.Vm.Folder;
        }

        // 清理已经退出的进程
        foreach (var key in _running.Keys.ToList())
        {
            if (_running[key].Process.HasExited)
            {
                _running.Remove(key);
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
        var running = _running.ContainsKey(KeyOf(vm));

        DetailName.Text = vm.Name;
        DetailFolder.Text = vm.Folder;
        DetailStatusBadge.Background = item.StatusBg;
        DetailStatusText.Text = item.StatusText;
        DetailStatusText.Foreground = item.StatusBrush;

        var modelLabel = Np21Config.ModelOptions.FirstOrDefault(o => o.Value == vm.Model).Label ?? vm.Model;
        SummaryModel.Text = modelLabel.Split('（')[0];
        SummaryCpu.Text = $"{2.4576 * Math.Clamp(vm.ClockMultiple, 1, 100):0.0#} MHz（×{vm.ClockMultiple}）";
        SummaryMemory.Text = $"{vm.MemoryMb} MB";
        SummarySound.Text = Np21Config.SoundBoardOptions.FirstOrDefault(o => o.Value == NormalizeSound(vm.SoundBoard)).Label ?? "PC-9801-86";

        _driveRows.Clear();
        AddDrive("FDD1", vm.Fdd1, showMissing: true);
        AddDrive("FDD2", vm.Fdd2, showMissing: false);
        AddDrive("HDD1 (IDE #0)", vm.Hdd1, showMissing: true);
        AddDrive("HDD2 (IDE #1)", vm.Hdd2, showMissing: false);
        AddDrive("HDD4 (IDE #3)", vm.Hdd4, showMissing: false);
        AddDrive("光驱 (IDE #2)", vm.Cdrom, showMissing: false);
        AddDrive("SCSI #0", vm.ScsiHdd0, showMissing: false);
        AddDrive("SCSI #1", vm.ScsiHdd1, showMissing: false);
        AddDrive("SCSI #2", vm.ScsiHdd2, showMissing: false);
        AddDrive("SCSI #3", vm.ScsiHdd3, showMissing: false);
        if (vm.UseLgy98)
        {
            _driveRows.Add(new DriveInfoRow
            {
                Label = "网卡 (LGY-98)",
                Path = $"MAC {Np21Config.NormalizeMac(vm.Lgy98Mac)} · I/O {vm.Lgy98Io} · IRQ {vm.Lgy98Irq}",
                Status = "已启用",
                StatusBrush = OkBrush
            });
        }
        else
        {
            _driveRows.Add(new DriveInfoRow { Label = "网卡 (LGY-98)", Path = "未启用", Status = "", StatusBrush = IdleBrush });
        }

        StartButton.IsEnabled = !running;
        StopButton.IsEnabled = running;
    }

    private void AddDrive(string label, string path, bool showMissing)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            _driveRows.Add(new DriveInfoRow { Label = label, Path = "未连接", Status = "", StatusBrush = IdleBrush });
            return;
        }

        if (File.Exists(path))
        {
            long size;
            try { size = new FileInfo(path).Length; } catch { size = 0; }
            _driveRows.Add(new DriveInfoRow
            {
                Label = label,
                Path = path,
                Status = "就绪 · " + PathUtil.FormatSize(size),
                StatusBrush = OkBrush
            });
        }
        else
        {
            _driveRows.Add(new DriveInfoRow
            {
                Label = label,
                Path = path,
                Status = showMissing ? "文件不存在" : "文件不存在",
                StatusBrush = MissingBrush
            });
        }
    }

    private static string NormalizeSound(string? value)
    {
        var text = (value ?? "").Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }
        return int.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var v)
            ? (v & 0xff).ToString("x2")
            : "04";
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
        Pc98Vm vm;
        try
        {
            vm = VmStore.CreateDefault("新建 PC-98 虚拟机");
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
                SetStatus($"已创建虚拟机“{vm.Name}”，可在“编辑配置”中创建或挂载磁盘映像。");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存虚拟机配置失败：\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        else
        {
            // 新建流程被取消：清理仅属于本次新建的临时目录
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

    private static void RenameNewVmFolderToMatchName(Pc98Vm vm)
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
            vm.Fdd1 = PathUtil.RemapFolder(vm.Fdd1, oldFolder, target);
            vm.Fdd2 = PathUtil.RemapFolder(vm.Fdd2, oldFolder, target);
            vm.Hdd1 = PathUtil.RemapFolder(vm.Hdd1, oldFolder, target);
            vm.Hdd2 = PathUtil.RemapFolder(vm.Hdd2, oldFolder, target);
            vm.Hdd4 = PathUtil.RemapFolder(vm.Hdd4, oldFolder, target);
            vm.Cdrom = PathUtil.RemapFolder(vm.Cdrom, oldFolder, target);
            vm.ScsiHdd0 = PathUtil.RemapFolder(vm.ScsiHdd0, oldFolder, target);
            vm.ScsiHdd1 = PathUtil.RemapFolder(vm.ScsiHdd1, oldFolder, target);
            vm.ScsiHdd2 = PathUtil.RemapFolder(vm.ScsiHdd2, oldFolder, target);
            vm.ScsiHdd3 = PathUtil.RemapFolder(vm.ScsiHdd3, oldFolder, target);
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

        if (UsesVhdImage(item.Vm) && !File.Exists(Path.Combine(AppPaths.RuntimeDir, "NVL.DLL")))
        {
            MessageBox.Show(this,
                "虚拟机挂载了 VHD/VHDX 磁盘，但 Runtime 目录中缺少 NVL.DLL。\n\n" +
                "动态 VHD 与 VHDX 映像需要 Runtime\\NVL.DLL（32 位）才能打开，请确认 Runtime 目录完整。",
                AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Warning);
            SetStatus("缺少 Runtime\\NVL.DLL，无法打开动态 VHD/VHDX 映像。");
            return;
        }

        try
        {
            var process = Pc98Launcher.Start(item.Vm);
            var running = new RunningVm { Vm = item.Vm, Process = process };
            _running[key] = running;

            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    _running.Remove(key);
                    item.SetRunning(false);
                    if (ReferenceEquals(VmList.SelectedItem, item))
                    {
                        UpdateDetail();
                    }
                    SetStatus($"虚拟机“{item.Vm.Name}”已停止。");
                });
            };

            if (process.HasExited)
            {
                _running.Remove(key);
                item.SetRunning(false);
                SetStatus("NP21W 启动后立即退出，请检查 Runtime 目录和配置。");
            }
            else
            {
                item.SetRunning(true);
                UpdateDetail();
                SetStatus($"正在运行虚拟机“{item.Vm.Name}” · 配置：{item.Vm.GetConfigPath()}");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "启动虚拟机失败：\n\n" + ex.Message, AppPaths.ManagerTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            SetStatus("启动失败：" + ex.Message);
        }
    }

    private static bool UsesVhdImage(Pc98Vm vm)
    {
        foreach (var path in new[] { vm.Hdd1, vm.Hdd2, vm.Hdd4, vm.ScsiHdd0, vm.ScsiHdd1, vm.ScsiHdd2, vm.ScsiHdd3 })
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }
            var ext = Path.GetExtension(path);
            if (ext.Equals(".vhd", StringComparison.OrdinalIgnoreCase) || ext.Equals(".vhdx", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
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

        Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        try
        {
            Pc98Launcher.RequestStop(running.Process);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }

        _running.Remove(key);
        item.SetRunning(false);
        UpdateDetail();
        SetStatus($"已停止虚拟机“{item.Vm.Name}”。");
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
