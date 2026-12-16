using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Pc98Manager.Models;
using Pc98Manager.Services;

namespace Pc98Manager;

public partial class EditVmWindow : Window
{
    private sealed record Option(string Value, string Label);

    private const string HddFilter = "PC-98 硬盘映像|*.nhd;*.hdi;*.thd;*.hdd;*.hdn;*.hds;*.vhd;*.vhdx;*.img|所有文件|*.*";
    private const string DefaultVramWait = "01 01 06 01 08 01";

    private sealed class DriveRow
    {
        public required string Label { get; init; }
        public required Func<Pc98Vm, string> Get { get; init; }
        public required Action<Pc98Vm, string> Set { get; init; }
        public required bool IsHdd { get; init; }
        public required string Filter { get; init; }
        public TextBox? Box { get; set; }
    }

    private readonly Pc98Vm _vm;
    private readonly bool _isNew;
    private readonly List<DriveRow> _drives = new();

    public EditVmWindow(Pc98Vm vm, bool isNew)
    {
        InitializeComponent();
        _vm = vm;
        _isNew = isNew;

        Title = isNew ? "新建 PC-98 虚拟机" : "编辑虚拟机配置";
        HeaderTitle.Text = isNew ? "新建 PC-98 虚拟机" : "编辑虚拟机配置";
        HeaderSubtitle.Text = isNew
            ? "填写虚拟机配置，保存后即可在目录中创建磁盘映像并启动。"
            : vm.Folder;
        FooterHint.Text = isNew
            ? "取消后不会保留新建的虚拟机。"
            : "保存后，下次启动时会重新生成 vm.np2cfg。";

        ModelBox.ItemsSource = Np21Config.ModelOptions.Select(o => new Option(o.Value, o.Label)).ToList();
        SoundBox.ItemsSource = Np21Config.SoundBoardOptions.Select(o => new Option(o.Value, o.Label)).ToList();
        AcceleratorBox.ItemsSource = Np21Config.AcceleratorOptions.Select(o => new Option(o.Value, o.Label)).ToList();
        Gd5430TypeBox.ItemsSource = Np21Config.Gd5430TypeOptions.Select(o => new Option(o.Value, o.Label)).ToList();
        GrcgEgcBox.ItemsSource = Np21Config.GrcgEgcOptions.Select(o => new Option(o.Value, o.Label)).ToList();
        FpuTypeBox.ItemsSource = Np21Config.FpuTypeOptions.Select(o => new Option(o.Value, o.Label)).ToList();
        DspClockBox.ItemsSource = Np21Config.DspClockOptions.Select(o => new Option(o.Value, o.Label)).ToList();

        ClockBox.ItemsSource = new[] { "8", "10", "16", "20", "25", "32", "40" };
        MemoryBox.ItemsSource = new[] { "1", "2", "4", "8", "13", "16", "32", "64", "128", "230" };
        RateBox.ItemsSource = new[] { "11025", "22050", "44100", "48000", "96000" };
        BeepVolumeBox.ItemsSource = new[] { "0", "1", "2", "3" };

        BuildDriveRows();
        LoadFromVm();
        LoadDrives();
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

    private static void EnsureSelected(ComboBox box, string value, string customFormat)
    {
        box.SelectedValue = value;
        if (box.SelectedValue == null && box.ItemsSource is List<Option> options)
        {
            options.Add(new Option(value, string.Format(customFormat, value)));
            box.SelectedValue = value;
        }
    }

    private void LoadFromVm()
    {
        var vm = _vm;
        NameBox.Text = vm.Name;
        EnsureSelected(ModelBox, string.IsNullOrWhiteSpace(vm.Model) ? "VX" : vm.Model.Trim(), "{0}");
        ClockBox.Text = Math.Clamp(vm.ClockMultiple, 1, 100).ToString();
        MemoryBox.Text = Math.Clamp(vm.MemoryMb, 1, 230).ToString();
        RateBox.Text = Math.Clamp(vm.SampleRate, 8000, 192000).ToString();
        FullscreenBox.IsChecked = vm.Fullscreen;
        EnsureSelected(AcceleratorBox, Pc98Vm.NormalizeAccelerator(vm.Accelerator), "{0}");
        Pc9821IoBox.IsChecked = vm.UsePc9821Io;

        UseGd5430Box.IsChecked = vm.UseGd5430;
        var gdType = Math.Clamp(vm.Gd5430Type, 0, 65535).ToString();
        EnsureSelected(Gd5430TypeBox, gdType, "自定义类型（{0}）");
        FakeCursorBox.IsChecked = vm.Gd5430FakeCursor;
        Color16Box.IsChecked = vm.Color16;
        EnsureSelected(GrcgEgcBox, Math.Clamp(vm.GrcgEgc, 0, 3).ToString(), "自定义（{0}）");
        PegcBox.IsChecked = vm.UsePegcPlane;
        GdcOverBox.IsChecked = vm.GdcOver80;
        DispSyncBox.IsChecked = vm.DispSync;
        TextScanBox.IsChecked = vm.TextScan;
        EnsureSelected(DspClockBox, Math.Clamp(vm.DspClock, 0, 3).ToString(), "自定义（{0}）");
        VramWaitBox.Text = Np21Config.NormalizeByteList(vm.VramWait, 6, DefaultVramWait);

        EnsureSelected(SoundBox, NormalizeSound(vm.SoundBoard), "自定义声卡（{0}）");
        BeepVolumeBox.Text = Math.Clamp(vm.BeepVolume, 0, 3).ToString();
        LatencyBox.Text = Math.Clamp(vm.LatencyMs, 0, 10000).ToString();
        FmgenBox.IsChecked = vm.UseFmgen;
        Fmgen55kBox.IsChecked = vm.Fmgen55k;
        FmgenTapsBox.Text = Math.Clamp(vm.FmgenTaps, 0, 255).ToString();
        Mpu98Box.IsChecked = vm.UseMpu98;
        Mpu98OptionBox.Text = Np21Config.TryNormalizeHexByte(vm.Mpu98Option, out var mpuOption) ? mpuOption : "82";

        ItfWorkBox.IsChecked = vm.ItfWork;
        TimerFixBox.IsChecked = vm.TimerFix;
        WinNtFixBox.IsChecked = vm.WinNtFix;
        ConstTscBox.IsChecked = vm.ConstTsc;
        AsyncCpuBox.IsChecked = vm.AsyncCpu;
        CpuSpeedBox.Text = Math.Clamp(vm.CpuSpeed, 1, 10000).ToString();
        EnsureSelected(FpuTypeBox, Math.Clamp(vm.FpuType, 0, 255).ToString(), "自定义 FPU 类型（{0}）");
        CpuFeatureBox.Text = Np21Config.TryNormalizeHexToken(vm.CpuFeature, out var feature) ? feature : "3888113";
        CpuFamilyBox.Text = Math.Clamp(vm.CpuFamily, 0, 255).ToString();
        CpuModelBox.Text = Math.Clamp(vm.CpuModel, 0, 255).ToString();
        CpuSteppingBox.Text = Math.Clamp(vm.CpuStepping, 0, 255).ToString();

        IdeBiosBox.IsChecked = vm.IdeBios;
        AutoIdeBiosBox.IsChecked = vm.AutoIdeBios;
        IdeRWaitBox.Text = Math.Clamp(vm.IdeRWait, 0, 100_000_000).ToString();
        IdeWWaitBox.Text = Math.Clamp(vm.IdeWWait, 0, 100_000_000).ToString();
        IdeMWaitBox.Text = Math.Clamp(vm.IdeMWait, 0, 100_000_000).ToString();
        CdAsyncBox.IsChecked = vm.CdAsync;
        CdTrayBox.IsChecked = vm.CdTrayCmd;
        CdEccBox.IsChecked = vm.CdEcc;

        Lgy98Box.IsChecked = vm.UseLgy98;
        Lgy98IoBox.Text = string.IsNullOrWhiteSpace(vm.Lgy98Io) ? "10D0" : vm.Lgy98Io;
        Lgy98IrqBox.Text = string.IsNullOrWhiteSpace(vm.Lgy98Irq) ? "5" : vm.Lgy98Irq;
        Lgy98MacBox.Text = Np21Config.NormalizeMac(vm.Lgy98Mac);
    }

    private void BuildDriveRows()
    {
        var rows = new List<DriveRow>
        {
            new() { Label = "FDD1（软驱 1）", Get = v => v.Fdd1, Set = (v, s) => v.Fdd1 = s, IsHdd = false,
                    Filter = "软盘映像|*.fdi;*.fdd;*.hdm;*.d88;*.xdf;*.img;*.hdi|所有文件|*.*" },
            new() { Label = "FDD2（软驱 2）", Get = v => v.Fdd2, Set = (v, s) => v.Fdd2 = s, IsHdd = false,
                    Filter = "软盘映像|*.fdi;*.fdd;*.hdm;*.d88;*.xdf;*.img;*.hdi|所有文件|*.*" },
            new() { Label = "HDD1（IDE #0）", Get = v => v.Hdd1, Set = (v, s) => v.Hdd1 = s, IsHdd = true,
                    Filter = HddFilter },
            new() { Label = "HDD2（IDE #1）", Get = v => v.Hdd2, Set = (v, s) => v.Hdd2 = s, IsHdd = true,
                    Filter = HddFilter },
            new() { Label = "HDD4（IDE #3）", Get = v => v.Hdd4, Set = (v, s) => v.Hdd4 = s, IsHdd = true,
                    Filter = HddFilter },
            new() { Label = "光驱（IDE #2）", Get = v => v.Cdrom, Set = (v, s) => v.Cdrom = s, IsHdd = false,
                    Filter = "光盘映像|*.iso;*.cue;*.ccd;*.mds;*.nrg;*.cdm;*.img|所有文件|*.*" },
            new() { Label = "SCSI #0", Get = v => v.ScsiHdd0, Set = (v, s) => v.ScsiHdd0 = s, IsHdd = true,
                    Filter = HddFilter },
            new() { Label = "SCSI #1", Get = v => v.ScsiHdd1, Set = (v, s) => v.ScsiHdd1 = s, IsHdd = true,
                    Filter = HddFilter },
            new() { Label = "SCSI #2", Get = v => v.ScsiHdd2, Set = (v, s) => v.ScsiHdd2 = s, IsHdd = true,
                    Filter = HddFilter },
            new() { Label = "SCSI #3", Get = v => v.ScsiHdd3, Set = (v, s) => v.ScsiHdd3 = s, IsHdd = true,
                    Filter = HddFilter },
        };

        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            DrivesGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var label = new TextBlock
            {
                Text = row.Label,
                Style = (Style)FindResource("FieldLabel"),
                Margin = new Thickness(0, 0, 10, 10)
            };
            Grid.SetRow(label, i);
            Grid.SetColumn(label, 0);
            DrivesGrid.Children.Add(label);

            var box = new TextBox { Margin = new Thickness(0, 0, 8, 10) };
            row.Box = box;
            Grid.SetRow(box, i);
            Grid.SetColumn(box, 1);
            DrivesGrid.Children.Add(box);

            var isCd = row.Label.StartsWith("光驱");
            if (!isCd)
            {
                var newButton = new Button
                {
                    Content = "新建",
                    Style = (Style)FindResource("SmallButton"),
                    Margin = new Thickness(0, 0, 6, 10),
                    ToolTip = "新建空白磁盘映像"
                };
                newButton.Click += (_, _) => CreateImageForRow(row);
                Grid.SetRow(newButton, i);
                Grid.SetColumn(newButton, 2);
                DrivesGrid.Children.Add(newButton);
            }

            var browseButton = new Button
            {
                Content = "浏览",
                Style = (Style)FindResource("SmallButton"),
                Margin = new Thickness(0, 0, 6, 10)
            };
            browseButton.Click += (_, _) => BrowseForRow(row);
            Grid.SetRow(browseButton, i);
            Grid.SetColumn(browseButton, 3);
            DrivesGrid.Children.Add(browseButton);

            var clearButton = new Button
            {
                Content = "清除",
                Style = (Style)FindResource("SmallButton"),
                Margin = new Thickness(0, 0, 0, 10)
            };
            clearButton.Click += (_, _) => { if (row.Box != null) row.Box.Text = ""; };
            Grid.SetRow(clearButton, i);
            Grid.SetColumn(clearButton, 4);
            DrivesGrid.Children.Add(clearButton);

            _drives.Add(row);
        }
    }

    private void LoadDrives()
    {
        foreach (var row in _drives)
        {
            if (row.Box != null)
            {
                row.Box.Text = row.Get(_vm);
            }
        }
    }

    private void BrowseForRow(DriveRow row)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择" + row.Label,
            Filter = row.Filter,
            CheckFileExists = true,
        };
        if (Directory.Exists(_vm.Folder))
        {
            dialog.InitialDirectory = _vm.Folder;
        }
        if (dialog.ShowDialog(this) == true)
        {
            row.Box!.Text = dialog.FileName;
        }
    }

    private void CreateImageForRow(DriveRow row)
    {
        if (!Directory.Exists(_vm.Folder))
        {
            try
            {
                Directory.CreateDirectory(_vm.Folder);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法创建虚拟机目录：\n" + ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }

        var dialog = new NewDiskWindow(_vm.Folder, row.IsHdd) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            row.Box!.Text = dialog.ResultPath;
        }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入 NP21W 配置文件",
            Filter = "NP21W 配置文件|*.npcfg;*.ini|所有文件|*.*",
            CheckFileExists = true,
        };
        if (Directory.Exists(_vm.Folder))
        {
            dialog.InitialDirectory = _vm.Folder;
        }
        else if (Directory.Exists(AppPaths.VmRoot))
        {
            dialog.InitialDirectory = AppPaths.VmRoot;
        }

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var count = Np21Config.Import(_vm, dialog.FileName);
            LoadFromVm();
            LoadDrives();
            MainTabs.SelectedIndex = 0;
            FooterHint.Text = $"已从 {Path.GetFileName(dialog.FileName)} 导入 {count} 个配置项，点击“保存配置”后生效。";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "导入配置失败：\n" + ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = (NameBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "请输入虚拟机名称。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            NameBox.Focus();
            return;
        }

        if (!int.TryParse((ClockBox.Text ?? "").Trim(), out var clock) || clock < 1 || clock > 100)
        {
            MessageBox.Show(this, "CPU 倍频必须是 1 到 100 之间的整数（Windows 2000 常用值为 40）。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse((MemoryBox.Text ?? "").Trim(), out var memory) || memory < 1 || memory > 230)
        {
            MessageBox.Show(this, "扩展内存必须是 1 到 230 之间的整数（MB）。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse((RateBox.Text ?? "").Trim(), out var rate) || rate < 8000 || rate > 192000)
        {
            MessageBox.Show(this, "采样率必须是 8000 到 192000 之间的整数。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!Np21Config.TryNormalizeByteList(VramWaitBox.Text, 6, out var vramWait))
        {
            MessageBox.Show(this, "VRAMwait 必须是 6 个以空格分隔的十六进制字节，例如 01 01 06 01 08 01。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            VramWaitBox.Focus();
            return;
        }

        if (!int.TryParse((BeepVolumeBox.Text ?? "").Trim(), out var beep) || beep < 0 || beep > 3)
        {
            MessageBox.Show(this, "蜂鸣音量必须是 0 到 3 之间的整数。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse((LatencyBox.Text ?? "").Trim(), out var latency) || latency < 0 || latency > 10000)
        {
            MessageBox.Show(this, "声音延迟必须是 0 到 10000 之间的整数（毫秒）。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            LatencyBox.Focus();
            return;
        }

        if (!int.TryParse((FmgenTapsBox.Text ?? "").Trim(), out var fmgenTaps) || fmgenTaps < 0 || fmgenTaps > 255)
        {
            MessageBox.Show(this, "FMgen 抽头必须是 0 到 255 之间的整数。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            FmgenTapsBox.Focus();
            return;
        }

        if (!Np21Config.TryNormalizeHexByte(Mpu98OptionBox.Text, out var mpuOption))
        {
            MessageBox.Show(this, "MPU-98 选项必须是 1 个十六进制字节，例如 82。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            Mpu98OptionBox.Focus();
            return;
        }

        if (!int.TryParse((CpuSpeedBox.Text ?? "").Trim(), out var cpuSpeed) || cpuSpeed < 1 || cpuSpeed > 10000)
        {
            MessageBox.Show(this, "CPU 速度必须是 1 到 10000 之间的整数（百分比）。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            CpuSpeedBox.Focus();
            return;
        }

        if (!Np21Config.TryNormalizeHexToken(CpuFeatureBox.Text, out var cpuFeature))
        {
            MessageBox.Show(this, "CPUID 特性必须是十六进制值，例如 3888113。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            CpuFeatureBox.Focus();
            return;
        }

        if (!TryParseByteBox(CpuFamilyBox, "CPU 系列", out var cpuFamily) ||
            !TryParseByteBox(CpuModelBox, "CPU 型号", out var cpuModel) ||
            !TryParseByteBox(CpuSteppingBox, "CPU 步进", out var cpuStepping))
        {
            return;
        }

        if (!int.TryParse((IdeRWaitBox.Text ?? "").Trim(), out var ideRWait) || ideRWait < 0 || ideRWait > 100_000_000 ||
            !int.TryParse((IdeWWaitBox.Text ?? "").Trim(), out var ideWWait) || ideWWait < 0 || ideWWait > 100_000_000 ||
            !int.TryParse((IdeMWaitBox.Text ?? "").Trim(), out var ideMWait) || ideMWait < 0 || ideMWait > 100_000_000)
        {
            MessageBox.Show(this, "IDE 读取 / 写入 / 其他等待必须是 0 到 100000000 之间的整数。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse(Gd5430TypeBox.SelectedValue as string, out var gd5430Type) || gd5430Type < 0 || gd5430Type > 65535)
        {
            gd5430Type = 160;
        }
        var grcgEgc = int.TryParse(GrcgEgcBox.SelectedValue as string, out var grcg) ? Math.Clamp(grcg, 0, 3) : 2;
        var fpuType = int.TryParse(FpuTypeBox.SelectedValue as string, out var fpu) ? Math.Clamp(fpu, 0, 255) : 0;
        var dspClock = int.TryParse(DspClockBox.SelectedValue as string, out var dsp) ? Math.Clamp(dsp, 0, 3) : 1;

        var lgy98 = Lgy98Box.IsChecked == true;
        var ioText = (Lgy98IoBox.Text ?? "").Trim();
        if (lgy98 && (Np21Config.ParseHexWord(ioText, -1) < 0 || ioText.Length == 0))
        {
            MessageBox.Show(this, "LGY-98 I/O 基址必须是 16 位十六进制数（例如 10D0；0 表示使用 NP21W 默认值）。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            Lgy98IoBox.Focus();
            return;
        }
        if (!int.TryParse((Lgy98IrqBox.Text ?? "").Trim(), out var irq) || irq < 0 || irq > 15)
        {
            MessageBox.Show(this, "LGY-98 IRQ 必须是 0 到 15 之间的整数（0 表示使用 NP21W 默认值 5）。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            Lgy98IrqBox.Focus();
            return;
        }
        if (!Np21Config.TryNormalizeMac(Lgy98MacBox.Text, out var mac))
        {
            MessageBox.Show(this, "MAC 地址必须是 6 字节十六进制数，例如 00:00:00:00:00:01。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            Lgy98MacBox.Focus();
            return;
        }

        _vm.Name = name;
        _vm.Model = ModelBox.SelectedValue as string ?? "VX";
        _vm.ClockMultiple = clock;
        _vm.MemoryMb = memory;
        _vm.Accelerator = AcceleratorBox.SelectedValue as string ?? Pc98Vm.AcceleratorWhpx;
        _vm.UsePc9821Io = Pc9821IoBox.IsChecked == true;
        _vm.Fullscreen = FullscreenBox.IsChecked == true;

        _vm.UseGd5430 = UseGd5430Box.IsChecked == true;
        _vm.Gd5430Type = gd5430Type;
        _vm.Gd5430FakeCursor = FakeCursorBox.IsChecked == true;
        _vm.GrcgEgc = grcgEgc;
        _vm.Color16 = Color16Box.IsChecked == true;
        _vm.UsePegcPlane = PegcBox.IsChecked == true;
        _vm.GdcOver80 = GdcOverBox.IsChecked == true;
        _vm.DispSync = DispSyncBox.IsChecked == true;
        _vm.TextScan = TextScanBox.IsChecked == true;
        _vm.DspClock = dspClock;
        _vm.VramWait = vramWait;

        _vm.SoundBoard = SoundBox.SelectedValue as string ?? "04";
        _vm.SampleRate = rate;
        _vm.BeepVolume = beep;
        _vm.LatencyMs = latency;
        _vm.UseFmgen = FmgenBox.IsChecked == true;
        _vm.Fmgen55k = Fmgen55kBox.IsChecked == true;
        _vm.FmgenTaps = fmgenTaps;
        _vm.UseMpu98 = Mpu98Box.IsChecked == true;
        _vm.Mpu98Option = mpuOption;

        _vm.ItfWork = ItfWorkBox.IsChecked == true;
        _vm.TimerFix = TimerFixBox.IsChecked == true;
        _vm.WinNtFix = WinNtFixBox.IsChecked == true;
        _vm.ConstTsc = ConstTscBox.IsChecked == true;
        _vm.AsyncCpu = AsyncCpuBox.IsChecked == true;
        _vm.CpuSpeed = cpuSpeed;
        _vm.FpuType = fpuType;
        _vm.CpuFeature = cpuFeature;
        _vm.CpuFamily = cpuFamily;
        _vm.CpuModel = cpuModel;
        _vm.CpuStepping = cpuStepping;

        _vm.IdeBios = IdeBiosBox.IsChecked == true;
        _vm.AutoIdeBios = AutoIdeBiosBox.IsChecked == true;
        _vm.IdeRWait = ideRWait;
        _vm.IdeWWait = ideWWait;
        _vm.IdeMWait = ideMWait;
        _vm.CdAsync = CdAsyncBox.IsChecked == true;
        _vm.CdTrayCmd = CdTrayBox.IsChecked == true;
        _vm.CdEcc = CdEccBox.IsChecked == true;

        _vm.UseLgy98 = lgy98;
        _vm.Lgy98Io = string.IsNullOrWhiteSpace(ioText) ? "10D0" : ioText;
        _vm.Lgy98Irq = irq.ToString();
        _vm.Lgy98Mac = mac;

        foreach (var row in _drives)
        {
            var path = (row.Box?.Text ?? "").Trim().Trim('"');
            row.Set(_vm, path);
        }

        DialogResult = true;
    }

    private bool TryParseByteBox(TextBox box, string label, out int value)
    {
        if (int.TryParse((box.Text ?? "").Trim(), out value) && value >= 0 && value <= 255)
        {
            return true;
        }
        MessageBox.Show(this, $"{label}必须是 0 到 255 之间的整数。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        box.Focus();
        return false;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
