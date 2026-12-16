using System.Windows;
using System.Windows.Input;
using Kt600Manager.Services;

namespace Kt600Manager;

public partial class MonitorWindow : Window
{
    private readonly RunningVm _running;
    private readonly List<string> _history = new();
    private int _historyIndex;
    private bool _stopped;

    public MonitorWindow(RunningVm running)
    {
        InitializeComponent();
        _running = running;
        Title = $"QEMU Monitor - {running.Vm.Name}";
        HeaderText.Text = $"QEMU HMP Monitor · {running.Vm.Name}";
        PortText.Text = $"127.0.0.1:{running.MonitorPort}";
        OutputBox.AppendText(
            $"已连接到 QEMU HMP 监控口 127.0.0.1:{running.MonitorPort}\n" +
            "输入 help 查看可用命令。\n\n");
        Loaded += (_, _) => InputBox.Focus();
    }

    public void NotifyStopped()
    {
        if (_stopped)
        {
            return;
        }
        _stopped = true;
        InputBox.IsEnabled = false;
        SendButton.IsEnabled = false;
        OutputBox.AppendText("\n[虚拟机已停止，监控连接已断开]\n");
        OutputBox.ScrollToEnd();
    }

    private void SendCurrent()
    {
        var command = (InputBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(command))
        {
            return;
        }
        if (_stopped || _running.Process.HasExited)
        {
            NotifyStopped();
            return;
        }

        InputBox.Clear();
        if (_history.Count == 0 || !string.Equals(_history[^1], command, StringComparison.Ordinal))
        {
            _history.Add(command);
            if (_history.Count > 100)
            {
                _history.RemoveAt(0);
            }
        }
        _historyIndex = _history.Count;

        OutputBox.AppendText($"(qemu) {command}\n");
        OutputBox.ScrollToEnd();

        Mouse.OverrideCursor = Cursors.Wait;
        bool ok;
        string response;
        try
        {
            ok = QemuLauncher.SendMonitorCommand(_running.MonitorPort, command, out response, 6000);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }

        if (!ok)
        {
            OutputBox.AppendText($"[无法连接 QEMU 监控口 127.0.0.1:{_running.MonitorPort}]\n\n");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(response))
            {
                response = "(无输出)";
            }
            OutputBox.AppendText(response + "\n\n");
        }
        OutputBox.ScrollToEnd();
        InputBox.Focus();
    }

    private void Send_Click(object sender, RoutedEventArgs e)
    {
        SendCurrent();
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        OutputBox.Clear();
        OutputBox.AppendText(
            $"QEMU HMP 监控口 127.0.0.1:{_running.MonitorPort}\n");
        InputBox.Focus();
    }

    private void InputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SendCurrent();
            return;
        }
        if (e.Key == Key.Up && _history.Count > 0)
        {
            _historyIndex = Math.Max(0, _historyIndex - 1);
            InputBox.Text = _history[_historyIndex];
            InputBox.CaretIndex = InputBox.Text.Length;
            e.Handled = true;
        }
        else if (e.Key == Key.Down && _history.Count > 0)
        {
            _historyIndex = Math.Min(_history.Count, _historyIndex + 1);
            InputBox.Text = _historyIndex < _history.Count ? _history[_historyIndex] : "";
            InputBox.CaretIndex = InputBox.Text.Length;
            e.Handled = true;
        }
    }
}
