using System.IO;
using System.Windows;
using System.Windows.Input;
using Kt600Manager.Services;

namespace Kt600Manager;

public partial class NewDiskWindow : Window
{
    private sealed record Option(string Value, string Label);

    private readonly string _folder;
    private static readonly IReadOnlyList<int> SizesGb = new List<int> { 2, 4, 8, 12, 16, 20, 32, 40, 64, 80, 100, 128, 200, 256 };

    public string ResultPath { get; private set; } = "";
    public string ResultFormat { get; private set; } = "qcow2";

    public NewDiskWindow(string folder, string defaultFormat = "qcow2")
    {
        InitializeComponent();
        _folder = folder;
        FolderText.Text = folder;

        FormatBox.ItemsSource = QemuOptions.DiskFormatOptions.Select(o => new Option(o.Value, o.Label)).ToList();
        FormatBox.SelectedValue = defaultFormat;
        if (FormatBox.SelectedItem == null)
        {
            FormatBox.SelectedIndex = 0;
        }
        SizeBox.ItemsSource = SizesGb.Select(s => $"{s} GB").ToList();
        SizeBox.SelectedItem = "8 GB";

        UpdateDefaultName();
        EnsureUniqueDefaultName();
        FormatBox.SelectionChanged += (_, _) => UpdateDefaultName();
    }

    private void EnsureUniqueDefaultName()
    {
        var name = (NameBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name))
        {
            return;
        }
        var ext = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        var candidate = name;
        var index = 2;
        while (File.Exists(Path.Combine(_folder, candidate)))
        {
            candidate = $"{stem}-{index}{ext}";
            index++;
        }
        NameBox.Text = candidate;
    }

    private Option? CurrentFormat => FormatBox.SelectedItem as Option;

    private void UpdateDefaultName()
    {
        var format = CurrentFormat?.Value ?? "qcow2";
        var ext = format switch
        {
            "vpc" => ".vhd",
            "raw" => ".raw",
            _ => ".qcow2"
        };
        var current = (NameBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(current))
        {
            NameBox.Text = "disk" + ext;
        }
        else
        {
            NameBox.Text = Path.GetFileNameWithoutExtension(current) + ext;
        }
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        var format = CurrentFormat?.Value ?? "qcow2";
        var ext = format switch
        {
            "vpc" => ".vhd",
            "raw" => ".raw",
            _ => ".qcow2"
        };

        var name = (NameBox.Text ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show(this, "请输入文件名。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(invalid, '_');
        }
        if (!name.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
        {
            name += ext;
        }

        var path = Path.Combine(_folder, name);
        if (File.Exists(path))
        {
            MessageBox.Show(this, "同名文件已存在，请更换文件名。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var text = SizeBox.SelectedItem?.ToString() ?? "8 GB";
        var digits = new string(text.TakeWhile(char.IsDigit).ToArray());
        if (!int.TryParse(digits, out var sizeGb))
        {
            sizeGb = 8;
        }

        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            // 创建期间禁用窗口按钮，避免重复点击
            IsEnabled = false;
            QemuImageService.CreateImage(path, format, sizeGb);
            ResultPath = path;
            ResultFormat = format;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "创建虚拟硬盘失败：\n\n" + ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsEnabled = true;
            Mouse.OverrideCursor = null;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
