using System;
using System.Diagnostics;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace GameTimeGuard.App;

public sealed class GuardStatus
{
    public bool Enabled { get; init; }
    public bool PinSet { get; init; }
    public bool AgentRunning { get; init; }
    public string Version { get; init; } = string.Empty;
}

public sealed class GuardResponse
{
    public bool Ok { get; init; }
    public string Message { get; init; } = string.Empty;

    public static GuardResponse Success(string message = "") => new() { Ok = true, Message = message };
    public static GuardResponse Fail(string message) => new() { Ok = false, Message = message };
}

public sealed class GuardianClient
{
    private const string PipeName = "GameTimeGuard.Guard";

    public GuardStatus? GetStatus()
    {
        var response = Send("STATUS");
        if (response == null || !response.Ok || string.IsNullOrWhiteSpace(response.Message))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(response.Message);
            return new GuardStatus
            {
                Enabled = doc.RootElement.GetProperty("enabled").GetBoolean(),
                PinSet = doc.RootElement.GetProperty("pinSet").GetBoolean(),
                AgentRunning = doc.RootElement.GetProperty("agentRunning").GetBoolean(),
                Version = doc.RootElement.GetProperty("version").GetString() ?? string.Empty
            };
        }
        catch
        {
            return null;
        }
    }

    public GuardResponse Unlock(string password) => Send("UNLOCK " + Encode(password)) ?? GuardResponse.Fail(LanguageService.T("守护服务未运行"));
    public GuardResponse Enable(string password) => Send("ENABLE " + Encode(password)) ?? GuardResponse.Fail(LanguageService.T("守护服务未运行"));
    public GuardResponse ChangePin(string oldPassword, string newPassword) =>
        Send("SETPIN " + Encode(oldPassword) + " " + Encode(newPassword)) ?? GuardResponse.Fail(LanguageService.T("守护服务未运行"));
    public GuardResponse Disable(string password) => Send("DISABLE " + Encode(password)) ?? GuardResponse.Fail(LanguageService.T("守护服务未运行"));

    private static string Encode(string value)
    {
        value ??= string.Empty;
        // Keep the old numeric PIN wire format compatible with existing services.
        if (value.Length is >= 4 and <= 8 && value.All(char.IsDigit))
        {
            return value;
        }

        return "b64:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
    }

    private static GuardResponse? Send(string command)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut);
            pipe.Connect(300);
            var encoding = new UTF8Encoding(false);
            using var writer = new StreamWriter(pipe, encoding, 4096, true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, encoding, false, 4096, true);
            writer.WriteLine(command);
            var line = reader.ReadLine() ?? string.Empty;
            if (line.StartsWith("OK", StringComparison.Ordinal))
            {
                return GuardResponse.Success(line.Length > 3 ? line[3..] : string.Empty);
            }

            if (line.StartsWith("ERR", StringComparison.Ordinal))
            {
                return GuardResponse.Fail(line.Length > 4 ? line[4..] : LanguageService.T("操作失败"));
            }

            return GuardResponse.Fail(LanguageService.T("守护服务返回了未知响应"));
        }
        catch
        {
            return null;
        }
    }
}
