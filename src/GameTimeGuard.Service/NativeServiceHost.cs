using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace GameTimeGuard.Service
{
    internal static class NativeServiceHost
    {
        public const string ServiceName = "GameTimeGuardGuard";

        private const uint ServiceWin32OwnProcess = 0x00000010;
        private const uint ServiceAcceptStop = 0x00000001;
        private const uint ServiceAcceptShutdown = 0x00000004;
        private const uint ServiceStartPending = 0x00000002;
        private const uint ServiceStopPending = 0x00000003;
        private const uint ServiceRunning = 0x00000004;
        private const uint ServiceStopped = 0x00000001;
        private const uint ServiceControlStop = 0x00000001;
        private const uint ServiceControlShutdown = 0x00000005;

        private static readonly ManualResetEvent StopEvent = new ManualResetEvent(false);
        private static ServiceMainDelegate _serviceMain;
        private static HandlerExDelegate _handler;
        private static IntPtr _statusHandle;
        private static GuardService _service;

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceStatus
        {
            public uint dwServiceType;
            public uint dwCurrentState;
            public uint dwControlsAccepted;
            public uint dwWin32ExitCode;
            public uint dwServiceSpecificExitCode;
            public uint dwCheckPoint;
            public uint dwWaitHint;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ServiceTableEntry
        {
            [MarshalAs(UnmanagedType.LPWStr)]
            public string ServiceName;

            public ServiceMainDelegate ServiceProc;
        }

        private delegate void ServiceMainDelegate(int argc, IntPtr argv);

        private delegate uint HandlerExDelegate(uint control, uint eventType, IntPtr eventData, IntPtr context);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool StartServiceCtrlDispatcher(ServiceTableEntry[] serviceTable);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr RegisterServiceCtrlHandlerEx(
            string serviceName,
            HandlerExDelegate handler,
            IntPtr context);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool SetServiceStatus(IntPtr handle, ref ServiceStatus status);

        public static void Run()
        {
            _serviceMain = ServiceMain;
            var table = new[]
            {
                new ServiceTableEntry { ServiceName = ServiceName, ServiceProc = _serviceMain },
                new ServiceTableEntry()
            };

            if (!StartServiceCtrlDispatcher(table))
            {
                var error = Marshal.GetLastWin32Error();
                if (error == 1063)
                {
                    throw new InvalidOperationException(
                        "This executable must be started by the Windows Service Control Manager. Use --console for a local test.");
                }

                throw new Win32Exception(error);
            }
        }

        private static void ServiceMain(int argc, IntPtr argv)
        {
            _handler = HandleControl;
            _statusHandle = RegisterServiceCtrlHandlerEx(ServiceName, _handler, IntPtr.Zero);
            if (_statusHandle == IntPtr.Zero)
            {
                ServiceLog.Write("RegisterServiceCtrlHandlerEx failed: " + Marshal.GetLastWin32Error());
                return;
            }

            ReportStatus(ServiceStartPending, 0, 5000);
            try
            {
                _service = new GuardService();
                _service.Start();
                ReportStatus(ServiceRunning, ServiceAcceptStop | ServiceAcceptShutdown, 0);
                StopEvent.WaitOne();
            }
            catch (Exception ex)
            {
                ServiceLog.Write("ServiceMain failed: " + ex);
                ReportStatus(ServiceStopped, 0, 0, 1);
                return;
            }
            finally
            {
                ReportStatus(ServiceStopPending, 0, 5000);
                try
                {
                    if (_service != null) _service.Stop();
                }
                catch (Exception ex)
                {
                    ServiceLog.Write("Service stop failed: " + ex.Message);
                }
            }

            ReportStatus(ServiceStopped, 0, 0);
        }

        private static uint HandleControl(uint control, uint eventType, IntPtr eventData, IntPtr context)
        {
            if (control == ServiceControlStop || control == ServiceControlShutdown)
            {
                StopEvent.Set();
            }

            return 0;
        }

        private static void ReportStatus(uint state, uint acceptedControls, uint waitHint, uint exitCode = 0)
        {
            if (_statusHandle == IntPtr.Zero) return;
            var status = new ServiceStatus
            {
                dwServiceType = ServiceWin32OwnProcess,
                dwCurrentState = state,
                dwControlsAccepted = acceptedControls,
                dwWin32ExitCode = exitCode,
                dwServiceSpecificExitCode = 0,
                dwCheckPoint = 0,
                dwWaitHint = waitHint
            };
            SetServiceStatus(_statusHandle, ref status);
        }
    }
}
