using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Security.Principal;
using System.Threading;

namespace EthernetSwitch
{
    internal sealed class Adapter
    {
        internal Guid Id;
        internal string Name, Description;
        internal bool? Enabled;
        internal bool Connected;
        internal ulong BitsPerSecond;

        internal string LinkText
        {
            get
            {
                if (!Enabled.HasValue) return "等待网卡就绪";
                if (!Enabled.Value) return "点击开关即可重新启用";
                if (!Connected) return "有线网络未连接";
                string suffix = "";
                if (BitsPerSecond >= 1000000 && BitsPerSecond < 1000000000000000)
                {
                    bool giga = BitsPerSecond >= 1000000000;
                    double rate = BitsPerSecond / (giga ? 1e9 : 1e6);
                    suffix = "  ·  " + rate.ToString("0.##", CultureInfo.InvariantCulture) +
                        (giga ? " Gbps" : " Mbps");
                }
                return "有线网络已连接" + suffix;
            }
        }
    }

    internal enum Result { Ok, Cancelled, Permission, Missing, Busy, Failed, Timeout }

    internal interface IAdapters
    {
        List<Adapter> Read();
        Result Set(Guid id, bool enable);
    }

    internal sealed class Ethernet : IAdapters
    {
        // Match the Windows Ethernet interface type and NDIS Ethernet medium.
        // A physical medium of zero is reported by some older wired drivers.
        internal static bool IsWired(int type, int medium, int physical, bool hardware, bool virtualNic, bool hidden)
        {
            return type == 6 && medium == 0 && (physical == 14 || physical == 0)
                && hardware && !virtualNic && !hidden;
        }

        internal static bool? SwitchState(int admin, int operational)
        {
            if (operational == 6) return null; // Device not present
            if (admin == 2 && operational == 2) return false;
            if (admin == 1) return true; // Includes the cable-unplugged state
            return null;
        }

        static Adapter Describe(ManagementObject nic)
        {
            if (nic["HardwareInterface"] == null || nic["Virtual"] == null || nic["Hidden"] == null ||
                nic["NdisMedium"] == null || nic["NdisPhysicalMedium"] == null ||
                !IsWired(Convert.ToInt32(nic["InterfaceType"]), Convert.ToInt32(nic["NdisMedium"]),
                         Convert.ToInt32(nic["NdisPhysicalMedium"]), (bool)nic["HardwareInterface"],
                         (bool)nic["Virtual"], (bool)nic["Hidden"])) return null;
            Guid id;
            if (!Guid.TryParse(nic["InterfaceGuid"] as string, out id) || id == Guid.Empty) return null;
            int op = Convert.ToInt32(nic["InterfaceOperationalStatus"]);
            return new Adapter {
                Id = id,
                Name = nic["Name"] as string ?? "以太网",
                Description = nic["InterfaceDescription"] as string ?? "",
                Enabled = SwitchState(Convert.ToInt32(nic["InterfaceAdminStatus"]), op),
                Connected = op == 1,
                BitsPerSecond = op == 1 ? Convert.ToUInt64(nic["ReceiveLinkSpeed"]) : 0UL
            };
        }

        static ManagementObjectSearcher Search()
        {
            return new ManagementObjectSearcher(@"root\StandardCimv2",
                "SELECT * FROM MSFT_NetAdapter WHERE InterfaceType = 6 AND HardwareInterface = TRUE " +
                "AND Virtual = FALSE AND Hidden = FALSE");
        }

        public List<Adapter> Read()
        {
            var result = new List<Adapter>();
            using (var query = Search())
            using (var items = query.Get())
            {
                foreach (ManagementObject nic in items)
                using (nic)
                {
                    Adapter a = Describe(nic);
                    if (a != null) result.Add(a);
                }
            }
            return result.OrderByDescending(a => a.Connected).ThenByDescending(a => a.Enabled)
                .ThenBy(a => a.Name).ToList();
        }

        static bool IsAdmin()
        {
            using (var identity = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        // No adapter names are passed to a shell. Re-identify the physical NIC by GUID
        // in the elevated process, and request an absolute state so a stale click is safe.
        static Result Apply(Guid id, bool enable)
        {
            if (!IsAdmin()) return Result.Permission;
            using (var query = Search())
            using (var items = query.Get())
            {
                foreach (ManagementObject nic in items)
                using (nic)
                {
                    var a = Describe(nic);
                    if (a == null || a.Id != id) continue;
                    if (!a.Enabled.HasValue) return Result.Busy;
                    if (a.Enabled == enable) return Result.Ok;
                    var options = new InvokeMethodOptions { Timeout = TimeSpan.FromSeconds(20) };
                    using (var response = nic.InvokeMethod(enable ? "Enable" : "Disable", null, options))
                    {
                        if (response == null || response["ReturnValue"] == null) return Result.Failed;
                        uint code = Convert.ToUInt32(response["ReturnValue"]);
                        if (code == 0 || code == 4096) return Result.Ok;
                        return code == 5 ? Result.Permission : Result.Failed;
                    }
                }
            }
            return Result.Missing;
        }

        internal static Result Helper(string[] args)
        {
            Guid id;
            if (args.Length != 2 || (args[0] != "--enable" && args[0] != "--disable") ||
                !Guid.TryParseExact(args[1], "D", out id) || id == Guid.Empty) return Result.Failed;
            try { return Apply(id, args[0] == "--enable"); }
            catch (UnauthorizedAccessException) { return Result.Permission; }
            catch (ManagementException ex)
            {
                return ex.ErrorCode == ManagementStatus.AccessDenied ? Result.Permission : Result.Failed;
            }
            catch (Exception) { return Result.Failed; }
        }

        public Result Set(Guid id, bool enable)
        {
            string[] args = { enable ? "--enable" : "--disable", id.ToString("D") };
            Result result;
            if (IsAdmin()) result = Helper(args);
            else
            {
                var info = new ProcessStartInfo {
                    FileName = Assembly.GetExecutingAssembly().Location,
                    Arguments = String.Join(" ", args), UseShellExecute = true, Verb = "runas"
                };
                try
                {
                    using (var child = Process.Start(info))
                    {
                        if (child == null) return Result.Failed;
                        if (!child.WaitForExit(30000)) return Result.Timeout;
                        result = (Result)child.ExitCode;
                    }
                }
                catch (Win32Exception ex)
                {
                    return ex.NativeErrorCode == 1223 ? Result.Cancelled : Result.Permission;
                }
            }
            if (result != Result.Ok) return result;
            // Drivers can temporarily disappear while Windows changes their state.
            for (int i = 0; i < 24; ++i)
            {
                Thread.Sleep(400);
                try
                {
                    if (Read().Any(a => a.Id == id && a.Enabled == enable)) return Result.Ok;
                }
                catch (ManagementException) { }
            }
            return Result.Timeout;
        }
    }
}
