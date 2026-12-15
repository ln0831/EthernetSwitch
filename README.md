# 以太网开关 · EthernetSwitch

在 Windows 上一键查看有线网卡状态，确认后关闭以太网，离线也能重新开启。适合需要在有线网络和 Wi-Fi 之间切换，或临时断开网线连接的场景。

A portable Windows utility to enable or disable a physical Ethernet adapter without changing Wi-Fi settings. The interface is in Simplified Chinese.

**[下载 Windows 免安装版](https://github.com/ln0831/EthernetSwitch/releases/latest/download/EthernetSwitch.exe)**　·　[版本记录及校验值](https://github.com/ln0831/EthernetSwitch/releases)　·　[反馈问题](https://github.com/ln0831/EthernetSwitch/issues)

<p>
  <img src="docs/on.png" width="48%" alt="以太网已开启，链路速率为 1 Gbps">
  <img src="docs/off.png" width="48%" alt="以太网已关闭，可点击开关重新启用">
</p>

## 使用

适用于安装了 .NET Framework 4.8 的 Windows 10 和 11。程序无需安装，不要求启动时联网，也不会添加开机启动项。

1. 双击 `EthernetSwitch.exe`，核对网卡名称。如果有多张有线网卡，点「切换」选择目标。
2. 点绿色开关，选择「确认关闭」。按 Esc 或点「取消」可返回。切换网卡需要管理员权限，Windows 可能弹出授权提示。
3. 点灰色开关重新启用。网卡启用后，建立连接和获取 IP 地址可能还需要几秒。

> [!WARNING]
> 如果你通过这张网卡远程连接电脑，禁用它可能导致会话中断。关闭窗口不会自动恢复网卡，请确保能在本机操作。

**从 Windows 恢复**　点右下角「网络连接」，或按 Win + R，输入 `ncpa.cpl` 后回车。右键单击已禁用的有线网卡，选择「启用」。

## 状态与范围

- 「已开启」表示系统允许使用网卡。未插网线时，界面会同时提示「有线网络未连接」。
- 连接速率表示本地链路的协商速率。程序不会向互联网发送测速请求。
- 只操作所选的物理以太网适配器，按接口 GUID 定位。Wi-Fi、蓝牙和虚拟网卡不在控制范围内。如果其他连接可用，电脑仍然可能访问互联网。
- 程序通过 Windows 的 `MSFT_NetAdapter` 读取网卡状态。驱动未正确报告接口类型的设备可能不会出现在列表里。

## 从源码构建

在 Windows 上把仓库完整下载并解压，或使用 Git 克隆。打开项目目录，在 PowerShell 中运行以下命令。

```powershell
.\build.cmd
.\test.cmd
```

构建脚本使用 .NET Framework 自带的 C# 编译器和 WPF，在项目根目录生成 `EthernetSwitch.exe`。无需下载 NuGet 包。

测试使用模拟网卡，覆盖网卡筛选、断开与禁用的区别、取消操作、重新启用和设备移除等情况。测试截图保存在 `tests/`。自动化测试不会修改主机网络配置，实际切换仍需在可本地恢复的 Windows 设备上验证。

## 参与开发

界面在 `Main.xaml`，交互逻辑在 `App.cs`，网卡识别和操作在 `Ethernet.cs`。欢迎提交 Issue 或 Pull Request。反馈问题时请提供 Windows 版本、复现步骤和错误提示，截图前请遮挡个人信息。

本项目采用 [MIT 许可证](LICENSE)。
