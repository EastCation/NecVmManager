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
        ModelBox.SelectedValue = vm.Model;

        SoundBox.ItemsSource = Np21Config.SoundBoardOptions.Select(o => new Option(o.Value, o.Label)).ToList();
        SoundBox.SelectedValue = NormalizeSound(vm.SoundBoard);

        ClockBox.ItemsSource = new[] { "8", "10", "16", "20", "25", "32", "40" };
        MemoryBox.ItemsSource = new[] { "1", "2", "4", "8", "13", "16", "32", "64", "128", "230" };
        RateBox.ItemsSource = new[] { "11025", "22050", "44100", "48000", "96000" };

        NameBox.Text = vm.Name;
        ClockBox.Text = vm.ClockMultiple.ToString();
        MemoryBox.Text = vm.MemoryMb.ToString();
        RateBox.Text = vm.SampleRate.ToString();
        FullscreenBox.IsChecked = vm.Fullscreen;
        Pc9821IoBox.IsChecked = vm.UsePc9821Io;

        BuildDriveRows();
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

    private void BuildDriveRows()
    {
        var rows = new List<DriveRow>
        {
            new() { Label = "FDD1（软驱 1）", Get = v => v.Fdd1, Set = (v, s) => v.Fdd1 = s, IsHdd = false,
                    Filter = "软盘映像|*.fdi;*.fdd;*.hdm;*.d88;*.xdf;*.img;*.hdi|所有文件|*.*" },
            new() { Label = "FDD2（软驱 2）", Get = v => v.Fdd2, Set = (v, s) => v.Fdd2 = s, IsHdd = false,
                    Filter = "软盘映像|*.fdi;*.fdd;*.hdm;*.d88;*.xdf;*.img;*.hdi|所有文件|*.*" },
            new() { Label = "HDD1（IDE #0）", Get = v => v.Hdd1, Set = (v, s) => v.Hdd1 = s, IsHdd = true,
                    Filter = "PC-98 硬盘映像|*.nhd;*.hdi;*.vhd;*.hdd;*.hdn;*.img|所有文件|*.*" },
            new() { Label = "HDD2（IDE #1）", Get = v => v.Hdd2, Set = (v, s) => v.Hdd2 = s, IsHdd = true,
                    Filter = "PC-98 硬盘映像|*.nhd;*.hdi;*.vhd;*.hdd;*.hdn;*.img|所有文件|*.*" },
            new() { Label = "HDD4（IDE #3）", Get = v => v.Hdd4, Set = (v, s) => v.Hdd4 = s, IsHdd = true,
                    Filter = "PC-98 硬盘映像|*.nhd;*.hdi;*.vhd;*.hdd;*.hdn;*.img|所有文件|*.*" },
            new() { Label = "光驱（IDE #2）", Get = v => v.Cdrom, Set = (v, s) => v.Cdrom = s, IsHdd = false,
                    Filter = "光盘映像|*.iso;*.cue;*.ccd;*.mds;*.nrg;*.cdm;*.img|所有文件|*.*" },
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
            MessageBox.Show(this, "CPU 倍频必须是 1 到 100 之间的整数（常用值为 20）。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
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

        _vm.Name = name;
        _vm.Model = ModelBox.SelectedValue as string ?? "VX";
        _vm.ClockMultiple = clock;
        _vm.MemoryMb = memory;
        _vm.UsePc9821Io = Pc9821IoBox.IsChecked == true;
        _vm.Fullscreen = FullscreenBox.IsChecked == true;
        _vm.SoundBoard = SoundBox.SelectedValue as string ?? "04";
        _vm.SampleRate = rate;

        foreach (var row in _drives)
        {
            var path = (row.Box?.Text ?? "").Trim().Trim('"');
            row.Set(_vm, path);
        }

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
