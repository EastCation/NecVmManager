using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Kt600Manager.Models;
using Kt600Manager.Services;

namespace Kt600Manager;

public partial class EditVmWindow : Window
{
    private sealed record Option(string Value, string Label);

    private readonly Kt600Vm _vm;
    private readonly bool _isNew;

    public EditVmWindow(Kt600Vm vm, bool isNew)
    {
        InitializeComponent();
        _vm = vm;
        _isNew = isNew;

        vm.EnsureSataSlots();
        vm.EnsureVtSataSlots();

        Title = isNew ? "新建 KT600 虚拟机" : "编辑虚拟机配置";
        HeaderTitle.Text = isNew ? "新建 KT600 虚拟机" : "编辑虚拟机配置";
        HeaderSubtitle.Text = isNew
            ? "配置 MoeRain C-KT600L 虚拟机的硬件与磁盘，保存后即可启动。"
            : vm.Folder;
        FooterHint.Text = isNew
            ? "取消后不会保留新建的虚拟机。"
            : "配置保存在虚拟机目录下的 vm.json 中。";

        AccelBox.ItemsSource = ToOptions(QemuOptions.AcceleratorOptions);
        CpuBox.ItemsSource = ToOptions(QemuOptions.CpuOptions);
        BootBox.ItemsSource = ToOptions(QemuOptions.BootOptions);
        BiosBox.ItemsSource = ToOptions(QemuOptions.BiosOptions);
        VgaBox.ItemsSource = ToOptions(QemuOptions.VgaOptions);
        DisplayBox.ItemsSource = ToOptions(QemuOptions.DisplayOptions);
        AudioBox.ItemsSource = ToOptions(QemuOptions.AudioOptions);
        RtcBaseBox.ItemsSource = ToOptions(QemuOptions.RtcBaseOptions);
        RtcClockBox.ItemsSource = ToOptions(QemuOptions.RtcClockOptions);
        RtcDriftfixBox.ItemsSource = ToOptions(QemuOptions.RtcDriftfixOptions);
        Hdd1FormatBox.ItemsSource = ToOptions(QemuOptions.DiskFormatOptions);
        Hdd2FormatBox.ItemsSource = ToOptions(QemuOptions.DiskFormatOptions);
        var sataFormatBoxes = new[] { Sata1FormatBox, Sata2FormatBox, Sata3FormatBox, Sata4FormatBox };
        var vtSataFormatBoxes = new[] { VtSata1FormatBox, VtSata2FormatBox };
        foreach (var box in sataFormatBoxes.Concat(vtSataFormatBoxes))
        {
            box.ItemsSource = ToOptions(QemuOptions.DiskFormatOptions);
        }

        MemoryBox.ItemsSource = QemuOptions.MemoryOptions.Select(m => m.ToString()).ToList();
        BatteryChargeBox.ItemsSource = Enumerable.Range(0, 21).Select(i => (i * 5).ToString()).ToList();
        ModemPortBox.ItemsSource = QemuOptions.ModemPorts;
        Mpu401OutputBox.ItemsSource = Enumerable.Range(0, 10).Select(i => i.ToString()).ToList();

        NameBox.Text = vm.Name;
        MemoryBox.Text = vm.MemoryMb.ToString();
        AccelBox.SelectedValue = vm.Accelerator;
        CpuBox.SelectedValue = vm.Cpu;
        BootBox.SelectedValue = vm.BootOrder;
        BiosBox.SelectedValue = vm.Bios;
        VgaBox.SelectedValue = vm.Vga;
        DisplayBox.SelectedValue = vm.DisplayBackend;
        AudioBox.SelectedValue = vm.AudioBackend;
        RtcBaseBox.SelectedValue = string.IsNullOrWhiteSpace(vm.RtcBase) ? "localtime" : vm.RtcBase;
        RtcClockBox.SelectedValue = string.IsNullOrWhiteSpace(vm.RtcClock) ? "host" : vm.RtcClock;
        RtcDriftfixBox.SelectedValue = string.IsNullOrWhiteSpace(vm.RtcDriftfix) ? "slew" : vm.RtcDriftfix;
        RtcDateTimeBox.Text = (vm.RtcDateTime ?? "").Replace('T', ' ');
        FullscreenBox.IsChecked = vm.Fullscreen;
        NetworkBox.IsChecked = vm.NetworkEnabled;
        Mc97Box.IsChecked = vm.Mc97Enabled;
        UsbEnabledBox.IsChecked = vm.UsbEnabled;
        UsbTabletBox.IsChecked = vm.UsbTablet;
        UsbMouseBox.IsChecked = vm.UsbMouse;
        UsbKeyboardBox.IsChecked = vm.UsbKeyboard;
        UpdateUsbInputState();

        Hdd1Box.Text = vm.Hdd1;
        Hdd1FormatBox.SelectedValue = vm.Hdd1Format;
        Hdd2Box.Text = vm.Hdd2;
        Hdd2FormatBox.SelectedValue = vm.Hdd2Format;
        CdromBox.Text = vm.Cdrom;

        Mpu401EnabledBox.IsChecked = vm.Mpu401Enabled;
        Mpu401OutputBox.Text = vm.Mpu401Output.ToString();
        VtSataEnabledBox.IsChecked = vm.VtSataEnabled;
        Sii3114EnabledBox.IsChecked = vm.Sii3114Enabled;
        Sii3114RomBox.Text = vm.Sii3114Rom;

        var sataBoxes = new[] { Sata1Box, Sata2Box, Sata3Box, Sata4Box };
        for (var i = 0; i < 4; i++)
        {
            var sata = vm.SataDisks[i];
            sataBoxes[i].Text = sata.Path;
            sataFormatBoxes[i].SelectedValue = string.IsNullOrWhiteSpace(sata.Format) ? "qcow2" : sata.Format;
        }
        var vtSataBoxes = new[] { VtSata1Box, VtSata2Box };
        for (var i = 0; i < 2; i++)
        {
            var vtSata = vm.VtSataDisks[i];
            vtSataBoxes[i].Text = vtSata.Path;
            vtSataFormatBoxes[i].SelectedValue = string.IsNullOrWhiteSpace(vtSata.Format) ? "qcow2" : vtSata.Format;
        }

        BatteryEnabledBox.IsChecked = vm.BatteryEnabled;
        BatteryChargeBox.Text = vm.BatteryCharge.ToString();
        BatteryChargingBox.IsChecked = vm.BatteryCharging;
        ModemEnabledBox.IsChecked = vm.ModemEnabled;
        ModemPortBox.SelectedItem = vm.ModemComPort;
        if (ModemPortBox.SelectedItem == null)
        {
            ModemPortBox.SelectedItem = "COM2";
        }

        ExtraArgsBox.Text = vm.ExtraArgs;

        if (AccelBox.SelectedItem == null) AccelBox.SelectedIndex = 0;
        if (CpuBox.SelectedItem == null) CpuBox.SelectedIndex = 0;
        if (BootBox.SelectedItem == null) BootBox.SelectedIndex = 0;
        if (BiosBox.SelectedItem == null) BiosBox.SelectedIndex = 0;
        if (VgaBox.SelectedItem == null) VgaBox.SelectedIndex = 0;
        if (DisplayBox.SelectedItem == null) DisplayBox.SelectedIndex = 0;
        if (AudioBox.SelectedItem == null) AudioBox.SelectedIndex = 0;
        if (RtcBaseBox.SelectedItem == null) RtcBaseBox.SelectedIndex = 0;
        if (RtcClockBox.SelectedItem == null) RtcClockBox.SelectedIndex = 0;
        if (RtcDriftfixBox.SelectedItem == null) RtcDriftfixBox.SelectedIndex = 0;
        UpdateRtcInputState();
        if (Hdd1FormatBox.SelectedItem == null) Hdd1FormatBox.SelectedIndex = 0;
        if (Hdd2FormatBox.SelectedItem == null) Hdd2FormatBox.SelectedIndex = 0;
        foreach (var box in sataFormatBoxes.Concat(vtSataFormatBoxes))
        {
            if (box.SelectedItem == null) box.SelectedIndex = 0;
        }
    }

    private static List<Option> ToOptions(IReadOnlyList<(string Value, string Label)> source) =>
        source.Select(o => new Option(o.Value, o.Label)).ToList();

    private void BrowseHdd(TextBox box, System.Windows.Controls.ComboBox formatBox)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择虚拟硬盘映像",
            Filter = "虚拟硬盘映像|*.qcow2;*.vhd;*.vpc;*.raw;*.img;*.vmdk|所有文件|*.*",
            CheckFileExists = true
        };
        if (Directory.Exists(_vm.Folder))
        {
            dialog.InitialDirectory = _vm.Folder;
        }
        if (dialog.ShowDialog(this) == true)
        {
            box.Text = dialog.FileName;
            var detected = PathUtil.DetectDiskFormat(dialog.FileName);
            formatBox.SelectedValue = detected;
            if (formatBox.SelectedItem == null)
            {
                formatBox.SelectedIndex = 0;
            }
        }
    }

    private void NewHdd(TextBox box, System.Windows.Controls.ComboBox formatBox)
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

        var defaultFormat = formatBox.SelectedValue as string ?? "qcow2";
        var dialog = new NewDiskWindow(_vm.Folder, defaultFormat) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            box.Text = dialog.ResultPath;
            formatBox.SelectedValue = dialog.ResultFormat;
        }
    }

    private void BrowseCd_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择光盘映像",
            Filter = "光盘映像|*.iso;*.cue;*.mds;*.ccd;*.nrg;*.cdm;*.img|所有文件|*.*",
            CheckFileExists = true
        };
        if (Directory.Exists(_vm.Folder))
        {
            dialog.InitialDirectory = _vm.Folder;
        }
        if (dialog.ShowDialog(this) == true)
        {
            CdromBox.Text = dialog.FileName;
        }
    }

    private void NewHdd1_Click(object sender, RoutedEventArgs e) => NewHdd(Hdd1Box, Hdd1FormatBox);
    private void NewHdd2_Click(object sender, RoutedEventArgs e) => NewHdd(Hdd2Box, Hdd2FormatBox);
    private void BrowseHdd1_Click(object sender, RoutedEventArgs e) => BrowseHdd(Hdd1Box, Hdd1FormatBox);
    private void BrowseHdd2_Click(object sender, RoutedEventArgs e) => BrowseHdd(Hdd2Box, Hdd2FormatBox);
    private void ClearHdd1_Click(object sender, RoutedEventArgs e) => Hdd1Box.Text = "";
    private void ClearHdd2_Click(object sender, RoutedEventArgs e) => Hdd2Box.Text = "";
    private void ClearCd_Click(object sender, RoutedEventArgs e) => CdromBox.Text = "";

    private void BrowseSiiRom_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择 SiI3114 启动 ROM",
            Filter = "ROM 文件|*.bin;*.rom|所有文件|*.*",
            CheckFileExists = true
        };
        if (Directory.Exists(_vm.Folder))
        {
            dialog.InitialDirectory = _vm.Folder;
        }
        else if (Directory.Exists(AppPaths.RuntimeDir))
        {
            dialog.InitialDirectory = AppPaths.RuntimeDir;
        }
        if (dialog.ShowDialog(this) == true)
        {
            if (!TryInstallSiiRom(dialog.FileName, out var fileName))
            {
                return;
            }
            Sii3114RomBox.Text = fileName;
            Sii3114EnabledBox.IsChecked = true;
            FooterHint.Text = $"已将 {fileName} 复制到 Runtime 作为全局 ROM。";
        }
    }

    private bool TryInstallSiiRom(string value, out string installedFileName)
    {
        installedFileName = "";
        var text = (value ?? "").Trim().Trim('"');
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }
        try
        {
            installedFileName = RuntimeRom.Install(_vm.Folder, text);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                "无法使用指定的 SiI3114 启动 ROM（会复制到 Runtime 作为全局 ROM）：\n" + ex.Message,
                Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void ClearSiiRom_Click(object sender, RoutedEventArgs e) => Sii3114RomBox.Text = "";

    private void RtcBase_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateRtcInputState();

    private void UpdateRtcInputState()
    {
        if (RtcBaseBox == null || RtcDateTimeBox == null || RtcNowButton == null)
        {
            return;
        }
        var custom = string.Equals(RtcBaseBox.SelectedValue as string, "custom", StringComparison.OrdinalIgnoreCase);
        RtcDateTimeBox.IsEnabled = custom;
        RtcNowButton.IsEnabled = custom;
    }

    private void RtcNow_Click(object sender, RoutedEventArgs e)
    {
        RtcDateTimeBox.Text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
    }

    private void NewSata1_Click(object sender, RoutedEventArgs e) => NewHdd(Sata1Box, Sata1FormatBox);
    private void NewSata2_Click(object sender, RoutedEventArgs e) => NewHdd(Sata2Box, Sata2FormatBox);
    private void NewSata3_Click(object sender, RoutedEventArgs e) => NewHdd(Sata3Box, Sata3FormatBox);
    private void NewSata4_Click(object sender, RoutedEventArgs e) => NewHdd(Sata4Box, Sata4FormatBox);
    private void BrowseSata1_Click(object sender, RoutedEventArgs e) => BrowseHdd(Sata1Box, Sata1FormatBox);
    private void BrowseSata2_Click(object sender, RoutedEventArgs e) => BrowseHdd(Sata2Box, Sata2FormatBox);
    private void BrowseSata3_Click(object sender, RoutedEventArgs e) => BrowseHdd(Sata3Box, Sata3FormatBox);
    private void BrowseSata4_Click(object sender, RoutedEventArgs e) => BrowseHdd(Sata4Box, Sata4FormatBox);
    private void ClearSata1_Click(object sender, RoutedEventArgs e) => Sata1Box.Text = "";
    private void ClearSata2_Click(object sender, RoutedEventArgs e) => Sata2Box.Text = "";
    private void ClearSata3_Click(object sender, RoutedEventArgs e) => Sata3Box.Text = "";
    private void ClearSata4_Click(object sender, RoutedEventArgs e) => Sata4Box.Text = "";

    private void NewVtSata1_Click(object sender, RoutedEventArgs e) => NewHdd(VtSata1Box, VtSata1FormatBox);
    private void NewVtSata2_Click(object sender, RoutedEventArgs e) => NewHdd(VtSata2Box, VtSata2FormatBox);
    private void BrowseVtSata1_Click(object sender, RoutedEventArgs e) => BrowseHdd(VtSata1Box, VtSata1FormatBox);
    private void BrowseVtSata2_Click(object sender, RoutedEventArgs e) => BrowseHdd(VtSata2Box, VtSata2FormatBox);
    private void ClearVtSata1_Click(object sender, RoutedEventArgs e) => VtSata1Box.Text = "";
    private void ClearVtSata2_Click(object sender, RoutedEventArgs e) => VtSata2Box.Text = "";

    private void UsbEnabled_Changed(object sender, RoutedEventArgs e) => UpdateUsbInputState();

    private void UpdateUsbInputState()
    {
        if (UsbEnabledBox == null || UsbTabletBox == null || UsbMouseBox == null || UsbKeyboardBox == null)
        {
            return;
        }
        var enabled = UsbEnabledBox.IsChecked == true;
        UsbTabletBox.IsEnabled = enabled;
        UsbMouseBox.IsEnabled = enabled;
        UsbKeyboardBox.IsEnabled = enabled;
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

        if (!int.TryParse((MemoryBox.Text ?? "").Trim(), out var memory) || memory < 32 || memory > 8192)
        {
            MessageBox.Show(this, "内存必须是 32 到 8192 之间的整数（MB）。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse((BatteryChargeBox.Text ?? "").Trim(), out var charge) || charge < 0 || charge > 100)
        {
            MessageBox.Show(this, "初始电量必须是 0 到 100 之间的整数。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!int.TryParse((Mpu401OutputBox.Text ?? "").Trim(), out var mpuOutput) || mpuOutput < 0 || mpuOutput > 127)
        {
            MessageBox.Show(this, "MPU-401 的 MIDI 输出编号必须是 0 到 127 之间的整数（通常为 0）。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var rtcBase = RtcBaseBox.SelectedValue as string ?? "localtime";
        var rtcClock = RtcClockBox.SelectedValue as string ?? "host";
        var rtcDriftfix = RtcDriftfixBox.SelectedValue as string ?? "slew";
        var rtcText = (RtcDateTimeBox.Text ?? "").Trim();
        var rtcDateTime = (_vm.RtcDateTime ?? "").Trim();
        if (rtcBase == "custom")
        {
            if (!QemuLauncher.TryNormalizeRtcDateTime(rtcText, out var normalizedRtc, out var rtcError))
            {
                MessageBox.Show(this, rtcError, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                RtcDateTimeBox.Focus();
                return;
            }
            rtcDateTime = normalizedRtc;
        }
        else if (!string.IsNullOrEmpty(rtcText) &&
                 QemuLauncher.TryNormalizeRtcDateTime(rtcText, out var keptRtc, out _))
        {
            rtcDateTime = keptRtc;
        }

        _vm.Name = name;
        _vm.MemoryMb = memory;
        _vm.Accelerator = AccelBox.SelectedValue as string ?? "tcg";
        _vm.Cpu = CpuBox.SelectedValue as string ?? "athlon-xp";
        _vm.BootOrder = BootBox.SelectedValue as string ?? "c";
        _vm.Bios = BiosBox.SelectedValue as string ?? "bios.bin";
        _vm.Vga = VgaBox.SelectedValue as string ?? "std";
        _vm.DisplayBackend = DisplayBox.SelectedValue as string ?? "sdl";
        _vm.AudioBackend = AudioBox.SelectedValue as string ?? "sdl";
        _vm.Fullscreen = FullscreenBox.IsChecked == true;
        _vm.NetworkEnabled = NetworkBox.IsChecked == true;
        _vm.Mc97Enabled = Mc97Box.IsChecked == true;
        _vm.RtcBase = rtcBase;
        _vm.RtcDateTime = rtcDateTime;
        _vm.RtcClock = rtcClock;
        _vm.RtcDriftfix = rtcDriftfix;

        _vm.Hdd1 = (Hdd1Box.Text ?? "").Trim().Trim('"');
        _vm.Hdd1Format = Hdd1FormatBox.SelectedValue as string ?? "qcow2";
        _vm.Hdd2 = (Hdd2Box.Text ?? "").Trim().Trim('"');
        _vm.Hdd2Format = Hdd2FormatBox.SelectedValue as string ?? "qcow2";
        _vm.Cdrom = (CdromBox.Text ?? "").Trim().Trim('"');

        _vm.Mpu401Enabled = Mpu401EnabledBox.IsChecked == true;
        _vm.Mpu401Output = mpuOutput;
        var romText = (Sii3114RomBox.Text ?? "").Trim().Trim('"');
        if (!TryInstallSiiRom(romText, out var installedRom))
        {
            Sii3114RomBox.Focus();
            return;
        }
        _vm.Sii3114Rom = installedRom;

        _vm.UsbEnabled = UsbEnabledBox.IsChecked == true;
        _vm.UsbTablet = UsbTabletBox.IsChecked == true;
        _vm.UsbMouse = UsbMouseBox.IsChecked == true;
        _vm.UsbKeyboard = UsbKeyboardBox.IsChecked == true;

        var vtSataSources = new[]
        {
            (VtSata1Box, VtSata1FormatBox),
            (VtSata2Box, VtSata2FormatBox),
        };
        var vtSataList = new List<SataDiskConfig>();
        foreach (var (pathBox, formatBox) in vtSataSources)
        {
            vtSataList.Add(new SataDiskConfig
            {
                Path = (pathBox.Text ?? "").Trim().Trim('"'),
                Format = formatBox.SelectedValue as string ?? "qcow2",
            });
        }
        _vm.VtSataDisks = vtSataList;
        _vm.VtSataEnabled = VtSataEnabledBox.IsChecked == true;

        var sataSources = new[]
        {
            (Sata1Box, Sata1FormatBox),
            (Sata2Box, Sata2FormatBox),
            (Sata3Box, Sata3FormatBox),
            (Sata4Box, Sata4FormatBox),
        };
        var sataList = new List<SataDiskConfig>();
        foreach (var (pathBox, formatBox) in sataSources)
        {
            sataList.Add(new SataDiskConfig
            {
                Path = (pathBox.Text ?? "").Trim().Trim('"'),
                Format = formatBox.SelectedValue as string ?? "qcow2",
            });
        }
        _vm.SataDisks = sataList;

        // 填写了 SATA 硬盘或 ROM 时自动启用 SiI3114 控制器，避免配置与设备不一致
        var sataEnabled = Sii3114EnabledBox.IsChecked == true;
        if (!sataEnabled && (sataList.Any(s => !string.IsNullOrWhiteSpace(s.Path)) || !string.IsNullOrWhiteSpace(_vm.Sii3114Rom)))
        {
            sataEnabled = true;
        }
        _vm.Sii3114Enabled = sataEnabled;

        _vm.BatteryEnabled = BatteryEnabledBox.IsChecked == true;
        _vm.BatteryCharge = charge;
        _vm.BatteryCharging = BatteryChargingBox.IsChecked == true;
        _vm.ModemEnabled = ModemEnabledBox.IsChecked == true;
        _vm.ModemComPort = ModemPortBox.SelectedItem as string ?? "COM2";
        _vm.ExtraArgs = (ExtraArgsBox.Text ?? "").Trim();

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
