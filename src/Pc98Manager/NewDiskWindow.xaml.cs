using System.Windows.Input;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Pc98Manager.Services;

namespace Pc98Manager;

public partial class NewDiskWindow : Window
{
    private readonly string _folder;
    private readonly bool _hddOnly;

    public string ResultPath { get; private set; } = "";

    private sealed record FormatItem(DiskImageFormat Format)
    {
        public string DisplayName => Format.DisplayName;
    }

    private static readonly IReadOnlyList<int> HddSizes = new List<int> { 5, 10, 20, 40, 80, 120, 200, 300, 500, 1000, 2000, 4096 };

    public NewDiskWindow(string folder, bool hddOnly)
    {
        InitializeComponent();
        _folder = folder;
        _hddOnly = hddOnly;
        FolderText.Text = folder;

        var formats = DiskImageService.Formats
            .Where(f => !hddOnly || f.Kind is DiskImageKind.Nhd or DiskImageKind.Hdi)
            .Select(f => new FormatItem(f))
            .ToList();
        FormatBox.ItemsSource = formats;
        FormatBox.SelectedIndex = 0;
        FormatBox.SelectionChanged += (_, _) => UpdateFormat();
        UpdateFormat();
    }

    private DiskImageFormat CurrentFormat =>
        (FormatBox.SelectedItem as FormatItem)?.Format ?? DiskImageService.Formats[0];

    private void UpdateFormat()
    {
        var format = CurrentFormat;
        var sizes = format.Kind switch
        {
            DiskImageKind.Nhd or DiskImageKind.Hdi => HddSizes,
            _ => null
        };

        if (sizes == null)
        {
            SizeBox.ItemsSource = new[] { "固定容量（软盘）" };
            SizeBox.SelectedIndex = 0;
            SizeBox.IsEnabled = false;
        }
        else
        {
            SizeBox.ItemsSource = sizes.Select(s => $"{s} MB").ToList();
            SizeBox.SelectedIndex = sizes.ToList().IndexOf(80);
            SizeBox.IsEnabled = true;
        }

        var baseName = Path.GetFileNameWithoutExtension(format.DefaultName);
        var existingDir = Path.GetDirectoryName(NameBox.Text ?? "");
        var currentName = Path.GetFileName(NameBox.Text ?? "");
        var currentExt = Path.GetExtension(currentName);
        if (string.IsNullOrWhiteSpace(currentName))
        {
            NameBox.Text = format.DefaultName;
        }
        else if (!string.Equals(currentExt, format.Extension, StringComparison.OrdinalIgnoreCase))
        {
            NameBox.Text = baseName + format.Extension;
        }
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        var format = CurrentFormat;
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
        if (!name.EndsWith(format.Extension, StringComparison.OrdinalIgnoreCase))
        {
            name += format.Extension;
        }

        var path = Path.Combine(_folder, name);
        if (File.Exists(path))
        {
            MessageBox.Show(this, "同名文件已存在，请更换文件名。", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var sizeMb = 0;
        if (format.Kind is DiskImageKind.Nhd or DiskImageKind.Hdi)
        {
            var text = SizeBox.SelectedItem?.ToString() ?? "";
            var digits = new string(text.TakeWhile(char.IsDigit).ToArray());
            int.TryParse(digits, out sizeMb);
        }

        try
        {
            Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
            DiskImageService.Create(path, format.Kind, sizeMb);
            ResultPath = path;
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "创建磁盘映像失败：\n\n" + ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
