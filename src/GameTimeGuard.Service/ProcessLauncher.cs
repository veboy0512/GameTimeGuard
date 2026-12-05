using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace GameTimeGuard.Service
{
    internal static class ProcessLauncher
    {
        private const uint TokenAllAccess = 0x000F01FF;
        private const uint TokenAdjustPrivileges = 0x0020;
        private const uint TokenQuery = 0x0008;
        private const uint SecurityImpersonation = 2;
        private const uint TokenPrimary = 1;
        private const uint CreateUnicodeEnvironment = 0x00000400;
        private const int StartfUseShowWindow = 0x00000001;
        private const short SwShowNormal = 1;
        private const uint ProcessQueryLimitedInformation = 0x1000;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StartupInfo
        {
            public int cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInformation
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public int dwProcessId;
            public int dwThreadId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Luid
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TokenPrivileges
        {
            public uint PrivilegeCount;
            public Luid Luid;
            public uint Attributes;
        }

        [DllImport("kernel32.dll")]
        private static extern uint WTSGetActiveConsoleSessionId();

        [DllImport("wtsapi32.dll", SetLastError = true)]
        private static extern bool WTSQueryUserToken(uint sessionId, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool DuplicateTokenEx(
            IntPtr existingToken,
            uint desiredAccess,
            IntPtr tokenAttributes,
            uint impersonationLevel,
            uint tokenType,
            out IntPtr newToken);

        [DllImport("userenv.dll", SetLastError = true)]
        private static extern bool CreateEnvironmentBlock(
            out IntPtr environment,
            IntPtr token,
            bool inherit);

        [DllImport("userenv.dll", SetLastError = true)]
        private static extern bool DestroyEnvironmentBlock(IntPtr environment);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessAsUser(
            IntPtr token,
            string applicationName,
            StringBuilder commandLine,
            IntPtr processAttributes,
            IntPtr threadAttributes,
            bool inheritHandles,
            uint creationFlags,
            IntPtr environment,
            string currentDirectory,
            ref StartupInfo startupInfo,
            out ProcessInformation processInformation);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool LookupPrivilegeValue(string systemName, string name, out Luid luid);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(
            IntPtr tokenHandle,
            bool disableAllPrivileges,
            ref TokenPrivileges newState,
            uint bufferLength,
            IntPtr previousState,
            IntPtr returnLength);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        public static int GetActiveSessionId()
        {
            var session = WTSGetActiveConsoleSessionId();
            return session == 0xFFFFFFFF ? -1 : (int)session;
        }

        public static bool IsAgentRunning(int sessionId, string expectedPath = null)
        {
            try
            {
                foreach (var process in Process.GetProcessesByName("GameTimeGuard"))
                {
                    try
                    {
                        if (process.SessionId != sessionId) continue;
                        if (string.IsNullOrWhiteSpace(expectedPath)) return true;

                        var actual = process.MainModule == null ? null : process.MainModule.FileName;
                        if (!string.IsNullOrWhiteSpace(actual) &&
                            string.Equals(
                                System.IO.Path.GetFullPath(actual),
                                System.IO.Path.GetFullPath(expectedPath),
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                    catch
                    {
                        // Access to a process module can fail; do not treat it as the agent.
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                ServiceLog.Write("检查游戏时间管家进程失败：" + ex.Message);
            }

            return false;
        }

        public static bool LaunchAgent(string agentPath, int sessionId)
        {
            if (string.IsNullOrWhiteSpace(agentPath) || !System.IO.File.Exists(agentPath))
            {
                ServiceLog.Write("找不到游戏时间管家主程序：" + agentPath);
                return false;
            }

            IntPtr userToken = IntPtr.Zero;
            IntPtr primaryToken = IntPtr.Zero;
            IntPtr environment = IntPtr.Zero;
            try
            {
                if (!WTSQueryUserToken((uint)sessionId, out userToken))
                {
                    ServiceLog.Write("WTSQueryUserToken 失败：" + Marshal.GetLastWin32Error());
                    return false;
                }

                if (!DuplicateTokenEx(
                        userToken,
                        TokenAllAccess,
                        IntPtr.Zero,
                        SecurityImpersonation,
                        TokenPrimary,
                        out primaryToken))
                {
                    ServiceLog.Write("DuplicateTokenEx 失败：" + Marshal.GetLastWin32Error());
                    return false;
                }

                EnablePrivilege("SeAssignPrimaryTokenPrivilege");
                EnablePrivilege("SeIncreaseQuotaPrivilege");

                if (!CreateEnvironmentBlock(out environment, primaryToken, false))
                {
                    environment = IntPtr.Zero;
                }

                var startup = new StartupInfo
                {
                    cb = Marshal.SizeOf(typeof(StartupInfo)),
                    lpDesktop = "winsta0\\default",
                    dwFlags = StartfUseShowWindow,
                    wShowWindow = SwShowNormal
                };

                var commandLine = new StringBuilder("\"" + agentPath + "\" --service");
                var workingDirectory = System.IO.Path.GetDirectoryName(agentPath);
                ProcessInformation processInfo;
                var ok = CreateProcessAsUser(
                    primaryToken,
                    null,
                    commandLine,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    CreateUnicodeEnvironment,
                    environment,
                    workingDirectory,
                    ref startup,
                    out processInfo);

                if (!ok)
                {
                    ServiceLog.Write("CreateProcessAsUser 失败：" + Marshal.GetLastWin32Error());
                    return false;
                }

                CloseHandle(processInfo.hThread);
                CloseHandle(processInfo.hProcess);
                ServiceLog.Write("已启动游戏时间管家，进程 " + processInfo.dwProcessId + "，会话 " + sessionId);
                return true;
            }
            catch (Exception ex)
            {
                ServiceLog.Write("启动游戏时间管家失败：" + ex);
                return false;
            }
            finally
            {
                if (environment != IntPtr.Zero) DestroyEnvironmentBlock(environment);
                if (primaryToken != IntPtr.Zero) CloseHandle(primaryToken);
                if (userToken != IntPtr.Zero) CloseHandle(userToken);
            }
        }

        private static void EnablePrivilege(string privilegeName)
        {
            IntPtr token = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(
                        GetCurrentProcess(),
                        TokenAdjustPrivileges | TokenQuery,
                        out token))
                {
                    return;
                }

                Luid luid;
                if (!LookupPrivilegeValue(null, privilegeName, out luid)) return;
                var privileges = new TokenPrivileges
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = 0x00000002
                };
                AdjustTokenPrivileges(token, false, ref privileges, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch
            {
                // EnablePrivilege is best effort; CreateProcessAsUser reports the real error.
            }
            finally
            {
                if (token != IntPtr.Zero) CloseHandle(token);
            }
        }
    }
}
