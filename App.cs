using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("以太网开关")]
[assembly: AssemblyProduct("以太网开关")]
[assembly: AssemblyDescription("开启或关闭本机的有线网卡")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace EthernetSwitch
{
    internal class App
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0) return (int)Ethernet.Helper(args);
            var app = new Application();
            var ui = new SwitchWindow(new Ethernet());
            return app.Run(ui.Window);
        }
    }

    internal sealed class SwitchWindow
    {
        internal readonly Window Window;
        readonly IAdapters backend;
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        readonly Button toggle, choose;
        readonly Grid prompt, panel;
        readonly TextBlock status, link, name, description;
        readonly Ellipse dot, knob;
        readonly Border track;
        List<Adapter> devices = new List<Adapter>();
        Adapter current;
        Guid selectedId;
        bool confirming, busy, reading, closed;
        int generation;

        T Find<T>(string key) { return (T)Window.FindName(key); }
        static SolidColorBrush ColorBrush(string hex)
        {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        }

        internal SwitchWindow(IAdapters backend)
        {
            this.backend = backend;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                Window = (Window)XamlReader.Load(stream);
            toggle = Find<Button>("Switch");
            choose = Find<Button>("Choose");
            prompt = Find<Grid>("Prompt");
            panel = Find<Grid>("StatusPanel");
            status = Find<TextBlock>("Status");
            link = Find<TextBlock>("Link");
            name = Find<TextBlock>("Device");
            description = Find<TextBlock>("Description");
            dot = Find<Ellipse>("Dot");
            knob = Find<Ellipse>("Knob");
            track = Find<Border>("Track");

            Find<Button>("Minimize").Click += delegate { Window.WindowState = WindowState.Minimized; };
            Find<Button>("CloseApp").Click += delegate { Window.Close(); };
            Find<Button>("Network").Click += delegate {
                try
                {
                    Process.Start(System.IO.Path.Combine(Environment.SystemDirectory, "control.exe"), "ncpa.cpl");
                }
                catch (Exception) { Notice("请按 Win + R，输入 ncpa.cpl 后回车，打开网络连接。"); }
            };
            toggle.Click += delegate {
                if (busy || confirming || current == null || !current.Enabled.HasValue) return;
                if (current.Enabled.Value) ShowPrompt(true);
                else Change(true);
            };
            Find<Button>("Cancel").Click += delegate { ShowPrompt(false); Refresh(); };
            Find<Button>("Confirm").Click += delegate { if (confirming) Change(false); };
            Window.PreviewKeyDown += (s, e) => {
                if (e.Key == Key.Escape && confirming)
                {
                    ShowPrompt(false);
                    Refresh();
                    e.Handled = true;
                }
            };
            choose.Click += delegate { ChooseDevice(); };
            Window.Loaded += delegate { Refresh(); timer.Start(); };
            Window.Closed += delegate { closed = true; timer.Stop(); };
            Window.StateChanged += delegate { if (Window.WindowState == WindowState.Normal) Refresh(); };
            timer.Tick += delegate { if (Window.WindowState != WindowState.Minimized) Refresh(); };
        }

        void ShowPrompt(bool show)
        {
            generation++;
            confirming = show;
            prompt.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            panel.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            choose.IsEnabled = !show && !busy;
            if (show) Find<Button>("Cancel").Focus();
            else if (!busy) toggle.Focus();
        }

        void ChooseDevice()
        {
            if (busy || confirming) return;
            var menu = new ContextMenu { PlacementTarget = choose, Placement = PlacementMode.Bottom };
            foreach (var device in devices)
            {
                var item = new MenuItem {
                    Header = device.Name + "  ·  " + device.Description,
                    IsChecked = current != null && current.Id == device.Id
                };
                item.Click += delegate {
                    if (busy || confirming) return;
                    selectedId = device.Id;
                    Display(devices, false);
                };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        }

        internal async void Refresh()
        {
            if (closed || busy || confirming || reading) return;
            int snapshot = generation;
            reading = true;
            List<Adapter> list = null;
            try { list = await Task.Run(() => backend.Read()); }
            catch (Exception) { }
            finally { reading = false; }
            if (!closed && !busy && !confirming && snapshot == generation)
                Display(list ?? new List<Adapter>(), list == null);
        }

        internal void Display(List<Adapter> list, bool readError)
        {
            devices = list;
            if (selectedId == Guid.Empty && list.Count > 0) selectedId = list[0].Id;
            current = list.FirstOrDefault(a => a.Id == selectedId);
            bool canSwitch = current != null && current.Enabled.HasValue;
            bool on = canSwitch && current.Enabled.Value;
            choose.Visibility = list.Count > 1 || (current == null && list.Count != 0)
                ? Visibility.Visible : Visibility.Collapsed;
            choose.IsEnabled = !busy && !confirming;
            toggle.IsEnabled = canSwitch && !busy;
            knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            track.Background = ColorBrush(on ? "#38DEB0" : "#698698");
            dot.Fill = ColorBrush(on ? (current.Connected ? "#49E9BA" : "#FFCE7B") : "#B8CAD5");
            string action = canSwitch ? (on ? "关闭以太网" : "开启以太网") : "开关暂不可用";
            toggle.ToolTip = action;
            AutomationProperties.SetName(toggle, action);
            if (current != null)
            {
                status.Text = canSwitch ? (on ? "已开启" : "已关闭") : "暂不可用";
                link.Text = current.LinkText;
                name.Text = current.Name;
                description.Text = current.Description;
            }
            else
            {
                status.Text = readError ? "读取失败" : "未找到网卡";
                link.Text = list.Count > 0 ? "请选择其他有线网卡" : "正在自动重试";
                name.Text = "有线网卡";
                description.Text = readError ? "请在系统网络连接中查看网卡状态" :
                    (list.Count > 0 ? "原网卡已移除，请点击右侧切换" : "请检查设备或网卡驱动");
            }
            name.ToolTip = name.Text;
            description.ToolTip = description.Text;
        }

        async void Change(bool enable)
        {
            if (busy || current == null || current.Enabled != !enable) return;
            Guid target = current.Id;
            busy = true;
            ShowPrompt(false);
            toggle.IsEnabled = false;
            status.Text = enable ? "正在开启" : "正在关闭";
            link.Text = "等待 Windows 更新网卡状态";
            Result result;
            try { result = await Task.Run(() => backend.Set(target, enable)); }
            catch (Exception) { result = Result.Failed; }
            if (closed) return;
            List<Adapter> list = null;
            try { list = await Task.Run(() => backend.Read()); }
            catch (Exception) { }
            busy = false;
            if (closed) return;
            Display(list ?? new List<Adapter>(), list == null);
            if (result == Result.Cancelled || result == Result.Ok) return;
            if (current != null && current.Enabled == enable) return;
            if (result == Result.Permission) Notice("需要管理员权限才能切换网卡。请重试并允许 Windows 的权限请求。");
            else if (result == Result.Missing) Notice("所选网卡已移除或暂时不可用，请检查设备。");
            else if (result == Result.Busy) Notice("网卡正在切换状态，请稍后重试。");
            else if (result == Result.Timeout) Notice("尚未确认网卡状态，窗口会自动刷新。也可点击“网络连接”查看。");
            else Notice("切换未完成。请点击“网络连接”，右键单击所选网卡并选择“启用”或“禁用”。");
        }

        void Notice(string text)
        {
            MessageBox.Show(Window, text, "以太网开关", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
