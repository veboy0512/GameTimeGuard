using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace GameTimeGuard.Service
{
    internal sealed class NamedPipeServer
    {
        private const string PipeName = "GameTimeGuard.Guard";
        private readonly GuardService _service;
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private Thread _thread;

        public NamedPipeServer(GuardService service)
        {
            _service = service;
        }

        public void Start()
        {
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Start();
        }

        public void Stop()
        {
            _stop.Set();
            try
            {
                using (var wake = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut))
                {
                    wake.Connect(250);
                }
            }
            catch
            {
                // ignored
            }

            if (_thread != null)
            {
                try
                {
                    _thread.Join(1500);
                }
                catch
                {
                    // ignored
                }
            }
        }

        private void Loop()
        {
            while (!_stop.WaitOne(0))
            {
                try
                {
                    using (var server = CreatePipe())
                    {
                        server.WaitForConnection();
                        Handle(server);
                    }
                }
                catch (Exception ex)
                {
                    if (!_stop.WaitOne(0)) ServiceLog.Write("管道服务错误：" + ex.Message);
                }
            }
        }

        private static NamedPipeServerStream CreatePipe()
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(
                new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
                PipeAccessRights.FullControl,
                AccessControlType.Allow));

            return new NamedPipeServerStream(
                PipeName,
                PipeDirection.InOut,
                4,
                PipeTransmissionMode.Byte,
                PipeOptions.None,
                4096,
                4096,
                security);
        }

        private void Handle(NamedPipeServerStream server)
        {
            using (var reader = new StreamReader(server, Encoding.UTF8, false, 4096, true))
            using (var writer = new StreamWriter(server, new UTF8Encoding(false), 4096, true))
            {
                writer.AutoFlush = true;
                var line = reader.ReadLine();
                if (line == null) return;

                var parts = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) return;

                string response;
                switch (parts[0].ToUpperInvariant())
                {
                    case "STATUS":
                        response = "OK " + _service.StatusJson();
                        break;
                    case "UNLOCK":
                        response = parts.Length >= 2 ? _service.Unlock(Decode(parts[1])) : "ERR 参数错误";
                        break;
                    case "ENABLE":
                        response = parts.Length >= 2 ? _service.Enable(Decode(parts[1])) : "ERR 参数错误";
                        break;
                    case "SETPIN":
                        response = parts.Length >= 3
                            ? _service.ChangePin(Decode(parts[1]), Decode(parts[2]))
                            : "ERR 参数错误";
                        break;
                    case "DISABLE":
                        response = parts.Length >= 2 ? _service.Disable(Decode(parts[1])) : "ERR 参数错误";
                        break;
                    case "PING":
                        response = "OK";
                        break;
                    default:
                        response = "ERR 未知命令";
                        break;
                }

                writer.WriteLine(response);
            }
        }

        private static string Decode(string value)
        {
            if (value == null || !value.StartsWith("b64:", StringComparison.Ordinal))
            {
                return value ?? string.Empty;
            }

            try
            {
                return Encoding.UTF8.GetString(Convert.FromBase64String(value.Substring(4)));
            }
            catch
            {
                return value;
            }
        }
    }
}
