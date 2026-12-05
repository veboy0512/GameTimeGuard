using System.Diagnostics;
using Microsoft.Win32;

namespace GameTimeGuard.Services;

public static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "GameTimeGuard";

    /// <summary>All-users autostart is stored in HKLM; legacy HKCU is still recognized.</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var machine = Registry.LocalMachine.OpenSubKey(RunKey, false);
            if (machine?.GetValue(ValueName) is string machineValue && machineValue.Length > 0)
            {
                return true;
            }
        }
        catch (Exception ex)
        {
            Log.Error("读取所有用户开机自启设置失败。", ex);
        }

        try
        {
            using var user = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return user?.GetValue(ValueName) is string value && value.Length > 0;
        }
        catch (Exception ex)
        {
            Log.Error("读取当前用户开机自启设置失败。", ex);
            return false;
        }
    }

    /// <summary>
    /// Writes the all-users HKLM Run entry. If the current process is not
    /// elevated, retries through a UAC-elevated reg.exe.
    /// </summary>
    public static bool SetAllUsersElevated(bool enabled, out string error)
    {
        error = string.Empty;
        if (SetAllUsersDirect(enabled, out error)) return true;

        try
        {
            var command = BuildCommand();
            if (enabled && string.IsNullOrWhiteSpace(command))
            {
                error = "无法确定程序路径。";
                return false;
            }

            var arguments = enabled
                ? $"add \"HKLM\\{RunKey}\" /v {ValueName} /t REG_SZ /d \"{command.Replace("\"", "\\\"")}\" /f"
                : $"delete \"HKLM\\{RunKey}\" /v {ValueName} /f";

            var startInfo = new ProcessStartInfo
            {
                FileName = "reg.exe",
                Arguments = arguments,
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var process = Process.Start(startInfo);
            if (process == null)
            {
                error = "未能启动管理员授权。";
                return false;
            }

            process.WaitForExit(60000);
            if (!process.HasExited || process.ExitCode != 0)
            {
                error = "管理员授权被取消，或写入注册表失败。";
                return false;
            }

            RemoveCurrentUserValue();
            return true;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            error = "已取消管理员授权。";
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("设置所有用户开机自启失败。", ex);
            error = ex.Message;
            return false;
        }
    }

    private static bool SetAllUsersDirect(bool enabled, out string error)
    {
        error = string.Empty;
        try
        {
            if (enabled)
            {
                var command = BuildCommand();
                if (string.IsNullOrWhiteSpace(command))
                {
                    error = "无法确定程序路径。";
                    return false;
                }

                using var key = Registry.LocalMachine.CreateSubKey(RunKey, true);
                if (key == null)
                {
                    error = "无法写入 HKLM Run。";
                    return false;
                }

                key.SetValue(ValueName, command, RegistryValueKind.String);
            }
            else
            {
                using var key = Registry.LocalMachine.OpenSubKey(RunKey, true);
                key?.DeleteValue(ValueName, false);
            }

            RemoveCurrentUserValue();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static void RemoveCurrentUserValue()
    {
        try
        {
            using var readOnly = Registry.CurrentUser.OpenSubKey(RunKey, false);
            if (readOnly?.GetValue(ValueName) == null) return;
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
            key?.DeleteValue(ValueName, false);
        }
        catch (Exception ex)
        {
            Log.Error("清理当前用户开机自启失败。", ex);
        }
    }

    private static string BuildCommand()
    {
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) &&
            !Path.GetFileName(processPath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return $"\"{processPath}\"";
        }

        var entry = System.Reflection.Assembly.GetEntryAssembly()?.Location;
        if (!string.IsNullOrWhiteSpace(entry) && entry!.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            var apphost = Path.ChangeExtension(entry, ".exe");
            if (File.Exists(apphost)) return $"\"{apphost}\"";
            return $"\"{processPath ?? "dotnet"}\" \"{entry}\"";
        }

        return string.IsNullOrWhiteSpace(processPath) ? string.Empty : $"\"{processPath}\"";
    }
}
