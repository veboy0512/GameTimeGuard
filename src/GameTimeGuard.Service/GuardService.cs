using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace GameTimeGuard.Service
{
    internal sealed class GuardService
    {
        private readonly object _gate = new object();
        private readonly GuardStateStore _store = new GuardStateStore();
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly bool _consoleMode;
        private GuardState _state;
        private Timer _timer;
        private NamedPipeServer _pipe;
        private DateTime _lockoutUntil = DateTime.MinValue;
        private int _failedAttempts;

        public GuardService(bool consoleMode = false)
        {
            _consoleMode = consoleMode;
            ServiceLog.Initialize(_store.LogPath);
        }

        public void Start()
        {
            Directory.CreateDirectory(_store.DirectoryPath);
            Directory.CreateDirectory(Path.GetDirectoryName(_store.LogPath));

            _state = _store.Load();
            var agent = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GameTimeGuard.exe");
            if (string.IsNullOrWhiteSpace(_state.AgentPath) || !File.Exists(_state.AgentPath))
            {
                _state.AgentPath = agent;
                _store.Save(_state);
            }

            ServiceLog.Write("守护服务启动。Enabled=" + _state.Enabled + " Agent=" + _state.AgentPath);
            _pipe = new NamedPipeServer(this);
            _pipe.Start();

            if (!_consoleMode)
            {
                _timer = new Timer(WatchdogTick, null, 1000, 5000);
            }
        }

        public void Stop()
        {
            _stop.Set();
            if (_timer != null)
            {
                _timer.Dispose();
                _timer = null;
            }

            if (_pipe != null)
            {
                _pipe.Stop();
                _pipe = null;
            }

            ServiceLog.Write("守护服务停止。");
        }

        public void WaitForStop()
        {
            _stop.WaitOne();
        }

        private void WatchdogTick(object state)
        {
            try
            {
                var sessionId = ProcessLauncher.GetActiveSessionId();
                if (sessionId < 0) return;
                var path = GetAgentPath();
                if (ProcessLauncher.IsAgentRunning(sessionId, path)) return;

                if (ProcessLauncher.LaunchAgent(path, sessionId))
                {
                    ServiceLog.Write("守护服务已重新启动游戏时间管家。");
                }
            }
            catch (Exception ex)
            {
                ServiceLog.Write("守护检查失败：" + ex.Message);
            }
        }

        public string StatusJson()
        {
            lock (_gate)
            {
                var session = ProcessLauncher.GetActiveSessionId();
                var running = session >= 0 && ProcessLauncher.IsAgentRunning(session, GetAgentPath());
                var version = typeof(GuardService).Assembly.GetName().Version?.ToString(3) ?? "0.2.1";
                return "{\"enabled\":" + (_state.Enabled ? "true" : "false") +
                       ",\"pinSet\":" + (_state.HasPin ? "true" : "false") +
                       ",\"agentRunning\":" + (running ? "true" : "false") +
                       ",\"version\":\"" + version + "\"}";
            }
        }

        public string Unlock(string pin)
        {
            lock (_gate)
            {
                if (!_state.Enabled) return "ERR 家长控制未启用";
                if (!_state.HasPin) return "ERR 尚未设置家长密码";
                if (DateTime.UtcNow < _lockoutUntil)
                {
                    return "ERR 尝试次数过多，请稍后再试";
                }

                if (!PinHasher.Verify(pin, _state.PinHash, _state.PinSalt))
                {
                    _failedAttempts++;
                    if (_failedAttempts >= 5)
                    {
                        _lockoutUntil = DateTime.UtcNow.AddSeconds(30);
                        _failedAttempts = 0;
                    }

                    return "ERR 家长密码不正确";
                }

                _failedAttempts = 0;
                return "OK";
            }
        }

        public string Enable(string pin)
        {
            lock (_gate)
            {
                if (_state.Enabled) return "ERR 家长控制已启用";
                if (!PinHasher.IsValidPassword(pin)) return "ERR 家长密码需要 4-32 位";

                string hash;
                string salt;
                PinHasher.Create(pin, out hash, out salt);
                _state.Enabled = true;
                _state.PinHash = hash;
                _state.PinSalt = salt;
                _store.Save(_state);
                ServiceLog.Write("家长控制已启用。");
                return "OK";
            }
        }

        public string ChangePin(string oldPin, string newPin)
        {
            lock (_gate)
            {
                if (!_state.Enabled || !_state.HasPin) return "ERR 家长控制未启用";
                if (DateTime.UtcNow < _lockoutUntil) return "ERR 尝试次数过多，请稍后再试";
                if (!PinHasher.Verify(oldPin, _state.PinHash, _state.PinSalt))
                {
                    RecordFailedAttempt();
                    return "ERR 原 PIN 不正确";
                }

                _failedAttempts = 0;
                if (!PinHasher.IsValidPassword(newPin)) return "ERR 新家长密码需要 4-32 位";
                string hash;
                string salt;
                PinHasher.Create(newPin, out hash, out salt);
                _state.PinHash = hash;
                _state.PinSalt = salt;
                _store.Save(_state);
                ServiceLog.Write("家长密码已修改。");
                return "OK";
            }
        }

        public string Disable(string pin)
        {
            lock (_gate)
            {
                if (!_state.Enabled) return "ERR 家长控制未启用";
                if (DateTime.UtcNow < _lockoutUntil) return "ERR 尝试次数过多，请稍后再试";
                if (!_state.HasPin || !PinHasher.Verify(pin, _state.PinHash, _state.PinSalt))
                {
                    RecordFailedAttempt();
                    return "ERR 家长密码不正确";
                }

                _failedAttempts = 0;
                _state.Enabled = false;
                _state.PinHash = null;
                _state.PinSalt = null;
                _store.Save(_state);
                ServiceLog.Write("家长控制已关闭。");
                return "OK";
            }
        }

        private void RecordFailedAttempt()
        {
            _failedAttempts++;
            if (_failedAttempts >= 5)
            {
                _lockoutUntil = DateTime.UtcNow.AddSeconds(30);
                _failedAttempts = 0;
            }
        }

        public string GetAgentPath()
        {
            if (!string.IsNullOrWhiteSpace(_state.AgentPath) && File.Exists(_state.AgentPath))
            {
                return _state.AgentPath;
            }

            var local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GameTimeGuard.exe");
            return File.Exists(local) ? local : string.Empty;
        }
    }
}
