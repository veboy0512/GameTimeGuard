using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace GameTimeGuard.Service
{
    [DataContract]
    internal sealed class GuardState
    {
        [DataMember(Name = "enabled")]
        public bool Enabled { get; set; }

        [DataMember(Name = "pinHash")]
        public string PinHash { get; set; }

        [DataMember(Name = "pinSalt")]
        public string PinSalt { get; set; }

        [DataMember(Name = "agentPath")]
        public string AgentPath { get; set; }

        [DataMember(Name = "updatedUtc")]
        public string UpdatedUtc { get; set; }

        public bool HasPin
        {
            get { return !string.IsNullOrWhiteSpace(PinHash) && !string.IsNullOrWhiteSpace(PinSalt); }
        }
    }

    internal sealed class GuardStateStore
    {
        private static readonly object Gate = new object();
        private readonly string _directory;
        private readonly string _path;

        public GuardStateStore()
        {
            var custom = Environment.GetEnvironmentVariable("GAMETIMEGUARD_GUARD_DIR");
            _directory = string.IsNullOrWhiteSpace(custom)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GameTimeGuard")
                : custom;
            _path = Path.Combine(_directory, "guard.json");
        }

        public string DirectoryPath
        {
            get { return _directory; }
        }

        public string LogPath
        {
            get { return Path.Combine(_directory, "logs", "service.log"); }
        }

        public GuardState Load()
        {
            lock (Gate)
            {
                if (!File.Exists(_path)) return new GuardState();
                try
                {
                    using (var stream = File.OpenRead(_path))
                    {
                        var serializer = new DataContractJsonSerializer(typeof(GuardState));
                        return (GuardState)serializer.ReadObject(stream) ?? new GuardState();
                    }
                }
                catch (Exception ex)
                {
                    ServiceLog.Write("读取 guard.json 失败：" + ex.Message);
                    return new GuardState();
                }
            }
        }

        public void Save(GuardState state)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(_directory);
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));

                state.UpdatedUtc = DateTime.UtcNow.ToString("o");
                var temp = _path + ".tmp";
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var serializer = new DataContractJsonSerializer(typeof(GuardState));
                    serializer.WriteObject(stream, state);
                }

                if (File.Exists(_path)) File.Delete(_path);
                File.Move(temp, _path);
            }
        }
    }

    internal static class ServiceLog
    {
        private static readonly object Gate = new object();
        private static string _path;

        public static void Initialize(string path)
        {
            _path = path;
        }

        public static void Write(string message)
        {
            try
            {
                lock (Gate)
                {
                    if (string.IsNullOrWhiteSpace(_path)) return;
                    var directory = Path.GetDirectoryName(_path);
                    if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
                    File.AppendAllText(
                        _path,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine,
                        new UTF8Encoding(false));
                }
            }
            catch
            {
                // The service must survive a logging failure.
            }
        }
    }
}
