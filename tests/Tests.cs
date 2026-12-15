using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using EthernetSwitch;

internal sealed class Mock : IAdapters {
  public int Calls;
  public Guid Last;
  public bool LastState;
  public Result Next = Result.Ok;
  public List<Adapter> List;
  public Result Set(Guid id, bool enable) {
    Calls++;
    Last=id;
    LastState=enable;
    if (Next==Result.Ok) {
      Adapter a=List.Find(x => x.Id==id);
      a.Enabled = enable;
      a.Connected = false;
    }
    return Next;
  }
  public List<Adapter> Read() { return List; }
}
class Tests {
  static Window w;
  static T Get<T>(string k){return (T)w.FindName(k);}
  static string Label(string k){return Get<TextBlock>(k).Text;}
  static void Click(string k){ Get<Button>(k).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
  static void Assert(bool pass,string name){if (!pass)throw new Exception(name); Console.WriteLine("PASS " + name);}
  static void Save(string filename){
    var v=(FrameworkElement)w.Content;
    w.UpdateLayout();
    var r=new RenderTargetBitmap((int)v.ActualWidth*2,(int)v.ActualHeight*2,192,192,PixelFormats.Pbgra32);
    r.Render(w);
    var p=new PngBitmapEncoder();
    p.Frames.Add(BitmapFrame.Create(r));
    using(var f=File.Create(filename+".png"))p.Save(f);
  }
  static async Task WaitPending(){
    for(int i=0;i<120;i++){ if(Get<Button>("Switch").IsEnabled)return; await Task.Delay(20); }
    throw new Exception("UI did not refresh successfully.");
  }
  static async Task Check() {
    Assert(Ethernet.IsWired(6,0,14,true,false,false),"physical Ethernet");
    Assert(!Ethernet.IsWired(6,0,10,false,true,false),"Bluetooth excluded");
    Assert(!Ethernet.IsWired(71,16,9,true,false,false),"WLAN excluded");
    Assert(!Ethernet.IsWired(6,0,14,true,true,false),"virtual excluded");
    Assert(!Ethernet.IsWired(6,0,14,true,false,true),"hidden excluded");
    Assert(Ethernet.SwitchState(1,2)==true,"no cable stays enabled");
    Assert(Ethernet.SwitchState(2,2)==false,"disabled state");
    Assert(Ethernet.SwitchState(2,6)==null,"device absent");
    Assert(Ethernet.Helper(new string[]{"--invalid", "test"})==Result.Failed, "invalid input rejected");
    // Use the same fixture on developer machines and in CI. No access to a real NIC.
    var nic = new Adapter {
      Id = Guid.NewGuid(), Name = "以太网", Description = "Gigabit Ethernet Adapter",
      Enabled = true, Connected = true, BitsPerSecond = 1000000000
    };
    var m = new Mock { List = new List<Adapter> { nic } };
    var ui = new SwitchWindow(m);
    w=ui.Window;
    w.WindowStartupLocation=WindowStartupLocation.Manual;
    w.ShowActivated=false;w.ShowInTaskbar=false;w.Left=-15000;w.Top=-15000;w.Show();
    await WaitPending();
    Assert(Label("Status")=="已开启" && Label("Link").EndsWith("1 Gbps"), "status and rate");
    Save("on");
    Click("Switch");
    Assert(Get<Grid>("Prompt").IsVisible && m.Calls == 0, "confirmation without change");
    Save("confirm");
    Click("Cancel");
    await Task.Delay(100);
    Assert(!Get<Grid>("Prompt").IsVisible && m.Calls == 0, "cancel");
    Click("Switch"); Click("Confirm");
    await WaitPending();
    Assert(Label("Status")=="已关闭" && m.Calls==1 && m.Last==nic.Id && !m.LastState,"disable selected mock only");
    Save("off");
    Click("Switch"); await WaitPending();
    Assert(Label("Status")=="已开启" && m.Calls==2 && m.Last==nic.Id && m.LastState,"re-enable when disconnected");
    Assert(Label("Link")=="有线网络未连接","unplugged indicator");
    Save("unplugged");
    m.Next=Result.Cancelled; Click("Switch"); Click("Confirm"); await WaitPending();
    Assert(Label("Status")=="已开启" && m.Calls==3, "elevation cancelled");
    m.List.Add(new Adapter{Id=Guid.NewGuid(),Name="Ethernet 2",Description="USB",Enabled=true});
    ui.Display(m.List,false);
    Assert(Get<Button>("Choose").IsVisible,"multiple physical Ethernet adapters");
    Save("multi");
    m.List.RemoveAt(0);ui.Display(m.List,false);
    Assert(!Get<Button>("Switch").IsEnabled && Get<Button>("Choose").IsVisible,"removed target does not switch another device");
    ui.Display(new List<Adapter>(),false);
    Assert(!Get<Button>("Switch").IsEnabled,"no adapters");
    Save("missing");
    ui.Display(new List<Adapter>(),true);
    Assert(Label("Status")=="读取失败" && !Get<Button>("Switch").IsEnabled,"read failure");
    w.Close();
  }
  [STAThread] static int Main(){
   try{
    var app=new Application();
    app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
    int result=1;
    app.Startup+=async delegate{
        try{await Check();result=0;}catch(Exception ex){Console.WriteLine(ex.ToString());}
        finally{app.Shutdown(result);}
    };
    return app.Run();
   }catch(Exception ex){Console.WriteLine(ex.ToString());return 1;}
  }
}
