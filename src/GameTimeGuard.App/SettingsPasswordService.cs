using System.Security.Cryptography;
using GameTimeGuard.Services;

namespace GameTimeGuard.App;

public sealed record PasswordCheckResult(
    bool Success,
    bool LockedOut,
    int LockoutRemainingSeconds,
    string Message);

/// <summary>
/// Local settings/exit password. The default is shown in the password dialog
/// until the user changes it. Five wrong attempts lock input for 60 seconds.
/// </summary>
public sealed class SettingsPasswordService
{
    public const string DefaultPassword = "1234";
    public const int MaxAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromSeconds(60);

    private readonly ConfigService _config;
    private readonly object _gate = new();
    private int _failedAttempts;
    private DateTime _lockoutUntil = DateTime.MinValue;
    private string _sessionPassword = string.Empty;

    public SettingsPasswordService(ConfigService config)
    {
        _config = config;
    }

    public bool IsDefaultPassword
    {
        get
        {
            var config = _config.Snapshot();
            return string.IsNullOrWhiteSpace(config.SettingsPasswordHash) ||
                   string.IsNullOrWhiteSpace(config.SettingsPasswordSalt);
        }
    }

    public string Hint => IsDefaultPassword ? LanguageService.T("默认密码：1234") : LanguageService.T("请输入设置密码");

    /// <summary>Password entered in the current UI session; used to authorize the guard service.</summary>
    public string SessionPassword => _sessionPassword;

    public int LockoutRemainingSeconds
    {
        get
        {
            lock (_gate)
            {
                var seconds = (_lockoutUntil - DateTime.UtcNow).TotalSeconds;
                return seconds <= 0 ? 0 : (int)Math.Ceiling(seconds);
            }
        }
    }

    public PasswordCheckResult Verify(string password)
    {
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            if (now < _lockoutUntil)
            {
                return LockedResult(now);
            }

            var ok = IsDefaultPassword
                ? FixedEquals(password, DefaultPassword)
                : VerifyHash(password);

            if (ok)
            {
                _failedAttempts = 0;
                _lockoutUntil = DateTime.MinValue;
                _sessionPassword = password;
                return new PasswordCheckResult(true, false, 0, string.Empty);
            }

            _failedAttempts++;
            if (_failedAttempts >= MaxAttempts)
            {
                _lockoutUntil = now.Add(LockoutDuration);
                _failedAttempts = 0;
                return LockedResult(now);
            }

            var remaining = MaxAttempts - _failedAttempts;
            return new PasswordCheckResult(
                false,
                false,
                0,
                $"密码错误，还可尝试 {remaining} 次。");
        }
    }

    public PasswordCheckResult ChangePassword(string currentPassword, string newPassword)
    {
        var current = Verify(currentPassword);
        if (!current.Success) return current;

        if (newPassword == null || newPassword.Length < 4 || newPassword.Length > 32)
        {
            return new PasswordCheckResult(false, false, 0, LanguageService.T("新密码长度需要 4–32 位。"));
        }

        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Derive(newPassword, salt);
        _config.Update(config =>
        {
            config.SettingsPasswordSalt = Convert.ToBase64String(salt);
            config.SettingsPasswordHash = Convert.ToBase64String(hash);
        });
        _sessionPassword = newPassword;

        return new PasswordCheckResult(true, false, 0, string.Empty);
    }

    private bool VerifyHash(string password)
    {
        try
        {
            var config = _config.Snapshot();
            var salt = Convert.FromBase64String(config.SettingsPasswordSalt);
            var expected = Convert.FromBase64String(config.SettingsPasswordHash);
            var actual = Derive(password, salt);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }

    private static byte[] Derive(string password, byte[] salt)
    {
        using var kdf = new Rfc2898DeriveBytes(
            password ?? string.Empty, salt, 100_000, HashAlgorithmName.SHA256);
        return kdf.GetBytes(32);
    }

    private static bool FixedEquals(string? left, string right)
    {
        var a = System.Text.Encoding.UTF8.GetBytes(left ?? string.Empty);
        var b = System.Text.Encoding.UTF8.GetBytes(right);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private PasswordCheckResult LockedResult(DateTime now)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling((_lockoutUntil - now).TotalSeconds));
        return new PasswordCheckResult(
            false,
            true,
            seconds,
            $"密码错误次数过多，请 {seconds} 秒后再试。");
    }
}
