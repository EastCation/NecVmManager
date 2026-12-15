using System.IO;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Pc98Manager.Services;

namespace Pc98Manager.Models;

public sealed class VmItem : INotifyPropertyChanged
{
    private static readonly Brush RunningBrush = new SolidColorBrush(Color.FromRgb(0x1A, 0x7F, 0x37));
    private static readonly Brush RunningBg = new SolidColorBrush(Color.FromRgb(0xDD, 0xF4, 0xE4));
    private static readonly Brush StoppedBrush = new SolidColorBrush(Color.FromRgb(0x6E, 0x77, 0x81));
    private static readonly Brush StoppedBg = new SolidColorBrush(Color.FromRgb(0xEA, 0xEE, 0xF2));
    private bool _isRunning;

    public VmItem(Pc98Vm vm, bool isRunning)
    {
        Vm = vm;
        _isRunning = isRunning;
    }

    public Pc98Vm Vm { get; }

    public string Name => Vm.Name;

    public string Subtitle
    {
        get
        {
            var model = Np21Config.ModelOptions.FirstOrDefault(o => o.Value == Vm.Model).Label ?? Vm.Model;
            var shortModel = model.Split('（')[0];
            return $"{shortModel} · {Vm.MemoryMb} MB · {(string.IsNullOrWhiteSpace(Vm.Hdd1) ? "无硬盘" : Path.GetFileName(Vm.Hdd1))}";
        }
    }

    public bool IsRunning => _isRunning;

    public string StatusText => _isRunning ? "运行中" : "已停止";

    public Brush StatusBrush => _isRunning ? RunningBrush : StoppedBrush;

    public Brush StatusBg => _isRunning ? RunningBg : StoppedBg;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void SetRunning(bool running)
    {
        if (_isRunning == running)
        {
            return;
        }
        _isRunning = running;
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusBrush));
        OnPropertyChanged(nameof(StatusBg));
    }

    public void RefreshInfo()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Subtitle));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
