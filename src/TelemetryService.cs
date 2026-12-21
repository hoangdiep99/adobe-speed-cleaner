using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace AdobeSpeedCleaner
{
    public static class TelemetryService
    {
        public const string AppName = "AdobeSpeedCleaner";
        public const string AppVersion = "2.5.0";
        public const string DefaultEndpoint = "https://diprecover-analytics.diephoang1295-801.workers.dev/api/track";
        private const string Salt = "AdobeSpeedCleaner::AnonDevice::v1";

        private static string GetConfigFilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdobeSpeedCleaner");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "telemetry_enabled.flag");
        }

        public static bool IsTelemetryEnabled()
        {
            try
            {
                string path = GetConfigFilePath();
                if (!File.Exists(path)) return true; // Enabled by default like DriveFlow & DIPRecover
                string val = File.ReadAllText(path, Encoding.UTF8).Trim();
                return !string.Equals(val, "0", StringComparison.OrdinalIgnoreCase) &&
                       !string.Equals(val, "false", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return true;
            }
        }

        public static void SetTelemetryEnabled(bool enabled)
        {
            try
            {
                File.WriteAllText(GetConfigFilePath(), enabled ? "1" : "0", Encoding.UTF8);
            }
            catch { }
        }

        public static string GetAnonymousDeviceId()
        {
            string rawGuid = ReadMachineGuid();
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes(Salt + ":" + rawGuid);
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString().Substring(0, 16);
            }
        }

        private static string ReadMachineGuid()
        {
            try
            {
                using (RegistryKey localMachine64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey key = localMachine64.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography", false))
                {
                    if (key != null)
                    {
                        string val = Convert.ToString(key.GetValue("MachineGuid") ?? "").Trim();
                        if (!string.IsNullOrEmpty(val)) return val;
                    }
                }
            }
            catch { }

            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdobeSpeedCleaner");
                Directory.CreateDirectory(dir);
                string fallbackFile = Path.Combine(dir, "local_device.uid");
                if (File.Exists(fallbackFile))
                {
                    string saved = File.ReadAllText(fallbackFile, Encoding.UTF8).Trim();
                    if (!string.IsNullOrEmpty(saved)) return saved;
                }
                string generated = Guid.NewGuid().ToString();
                File.WriteAllText(fallbackFile, generated, Encoding.UTF8);
                return generated;
            }
            catch
            {
                return Environment.MachineName ?? "unknown";
            }
        }

        public static string GetWindowsVersionLabel()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
                {
                    if (key != null)
                    {
                        int build = 0;
                        int.TryParse(Convert.ToString(key.GetValue("CurrentBuildNumber") ?? "0"), out build);
                        if (build >= 22000) return "Windows 11";
                        if (build >= 10240) return "Windows 10";
                    }
                }
            }
            catch { }
            return "Windows";
        }

        private static string EscapeJsonString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
        }

        public static void TrackAppOpenAsync()
        {
            if (!IsTelemetryEnabled()) return;

            Task.Run(delegate
            {
                SendAppOpenSync();
            });
        }

        public static bool SendAppOpenSync()
        {
            try
            {
                // Ensure TLS 1.2+ on .NET Framework 4.x
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;

                string deviceId = GetAnonymousDeviceId();
                string deviceName = (Environment.MachineName ?? "").Trim();
                if (deviceName.Length > 64) deviceName = deviceName.Substring(0, 64);
                string osLabel = GetWindowsVersionLabel();
                string arch = Environment.Is64BitOperatingSystem ? "AMD64" : "x86";

                string json = string.Format(
                    "{{\"app_name\":\"{0}\",\"device_id\":\"{1}\",\"device_name\":\"{2}\",\"event\":\"app_open\",\"version\":\"{3}\",\"os\":\"{4}\",\"arch\":\"{5}\",\"count_val\":0}}",
                    EscapeJsonString(AppName),
                    EscapeJsonString(deviceId),
                    EscapeJsonString(deviceName),
                    EscapeJsonString(AppVersion),
                    EscapeJsonString(osLabel),
                    EscapeJsonString(arch));

                byte[] payload = Encoding.UTF8.GetBytes(json);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(DefaultEndpoint);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.ContentLength = payload.Length;
                req.Timeout = 3500;
                req.ReadWriteTimeout = 3500;
                req.UserAgent = AppName + "/" + AppVersion;

                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(payload, 0, payload.Length);
                }

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    return (int)resp.StatusCode >= 200 && (int)resp.StatusCode < 300;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
