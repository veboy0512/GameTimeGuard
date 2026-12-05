using System;
using System.Threading;

namespace GameTimeGuard.Service
{
    internal static class Program
    {
        private static void Main(string[] args)
        {
            ServiceLog.Initialize(new GuardStateStore().LogPath);

            if (Array.Exists(args, a => string.Equals(a, "--test-pin", StringComparison.OrdinalIgnoreCase)))
            {
                TestPin();
                return;
            }

            if (Array.Exists(args, a => string.Equals(a, "--test-state", StringComparison.OrdinalIgnoreCase)))
            {
                TestState();
                return;
            }

            if (Array.Exists(args, a => string.Equals(a, "--console", StringComparison.OrdinalIgnoreCase)))
            {
                RunConsole();
                return;
            }

            try
            {
                NativeServiceHost.Run();
            }
            catch (Exception ex)
            {
                ServiceLog.Write("服务启动失败：" + ex);
                Console.Error.WriteLine(ex.Message);
            }
        }

        private static void TestPin()
        {
            string hash;
            string salt;
            PinHasher.Create("1234", out hash, out salt);
            Console.WriteLine("good=" + PinHasher.Verify("1234", hash, salt));
            Console.WriteLine("bad=" + PinHasher.Verify("0000", hash, salt));
            Console.WriteLine("valid=" + PinHasher.IsValidPin("1234"));
            Console.WriteLine("invalid=" + PinHasher.IsValidPin("12"));
        }

        private static void TestState()
        {
            var service = new GuardService(consoleMode: true);
            service.Start();
            Console.WriteLine("enable=" + service.Enable("1234"));
            Console.WriteLine("unlock=" + service.Unlock("1234"));
            Console.WriteLine("wrong=" + service.Unlock("0000"));
            Console.WriteLine("change=" + service.ChangePin("1234", "5678"));
            Console.WriteLine("unlock2=" + service.Unlock("5678"));
            Console.WriteLine("disable=" + service.Disable("5678"));
            Console.WriteLine("status=" + service.StatusJson());
            service.Stop();
        }

        private static void RunConsole()
        {
            var service = new GuardService(consoleMode: true);
            service.Start();
            Console.WriteLine("GameTimeGuardGuard console mode. Press Ctrl+C to stop.");
            var stop = new ManualResetEvent(false);
            Console.CancelKeyPress += delegate(object sender, ConsoleCancelEventArgs args)
            {
                args.Cancel = true;
                stop.Set();
            };

            stop.WaitOne();
            service.Stop();
        }
    }
}
