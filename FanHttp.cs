using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace FanPlugin.Wrapper
{
    /// <summary>HTTP interface for app-controlled SD-card playback on Missyou fans.</summary>
    public class FanHttp
    {
        public const string DefaultServerIp = "192.168.4.1";
        public const int DefaultServerPort = 80;
        private string serverIp = DefaultServerIp;
        private int serverPort = DefaultServerPort;
        private int connectTimeoutMs = 3000;
        private int socketTimeoutMs = 3000;
        private bool sessionReady;
        private string sessionEndpoint;

        public string ServerIp { get { return serverIp; } set { if (serverIp != value) { serverIp = value; Reset(); } } }
        public int ServerPort { get { return serverPort; } set { if (serverPort != value) { serverPort = value; Reset(); } } }
        public int ConnectTimeoutMs { get { return connectTimeoutMs; } set { if (connectTimeoutMs != value) { connectTimeoutMs = value; Reset(); } } }
        public int SocketTimeoutMs { get { return socketTimeoutMs; } set { if (socketTimeoutMs != value) { socketTimeoutMs = value; Reset(); } } }

        public string playVideoWithId(string videoID)
        {
            int id;
            if (!FanVideoId.TryParse(videoID, out id)) return "Invalid videoID";
            try
            {
                EnsureSession();
                Get("/DCIM/D" + id.ToString(CultureInfo.InvariantCulture) + ".bin?act=play");
                return "Command successfull";
            }
            catch (Exception ex) { Reset(); return NetworkError(ex); }
        }

        public string getFileListFromFan()
        {
            try
            {
                EnsureSession();
                string json = Get("/DCIM");
                Match match = Regex.Match(json, "\"files\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
                if (!match.Success) return "[]";
                var names = new System.Collections.Generic.List<string>();
                foreach (Match item in Regex.Matches(match.Groups[1].Value, "\"((?:\\\\.|[^\"])*)\""))
                {
                    string value = item.Groups[1].Value;
                    names.Add(DecodeName(value));
                }
                return "[" + string.Join(",", names.ConvertAll(name => "\"" + Escape(name) + "\"").ToArray()) + "]";
            }
            catch (Exception ex) { Reset(); return NetworkError(ex); }
        }

        public string getPlaybackStatus()
        {
            try
            {
                EnsureSession();
                string json = Get("/ctrl/play?action=status");
                Match current = Regex.Match(json, "\"current\"\\s*:\\s*\"([^\"]*)\"");
                if (!current.Success) return json;
                string decoded = DecodeName(current.Groups[1].Value);
                return json.Substring(0, current.Groups[1].Index) + decoded
                    + json.Substring(current.Groups[1].Index + current.Groups[1].Length);
            }
            catch (Exception ex) { Reset(); return NetworkError(ex); }
        }

        private void EnsureSession()
        {
            if (sessionReady && sessionEndpoint == Endpoint) return;
            if (connectTimeoutMs <= 0 || socketTimeoutMs <= 0) throw new InvalidOperationException("Timeout values must be positive.");
            string session = Get("/ctrl/session");
            if (!HasSuccessCode(session)) throw new InvalidDataException("Session request rejected.");
            string info = Get("/info");
            if (!HasSuccessCode(info)) throw new InvalidDataException("Device info request rejected.");
            sessionEndpoint = Endpoint;
            sessionReady = true;
        }

        private string Endpoint { get { return serverIp + ":" + serverPort.ToString(CultureInfo.InvariantCulture); } }
        private string Get(string path)
        {
            var request = (HttpWebRequest)WebRequest.Create("http://" + serverIp + ":" + serverPort.ToString(CultureInfo.InvariantCulture) + path);
            request.Method = "GET";
            request.Timeout = Math.Min(connectTimeoutMs, socketTimeoutMs);
            request.ReadWriteTimeout = socketTimeoutMs;
            request.Proxy = null;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                return reader.ReadToEnd();
        }

        private static bool HasSuccessCode(string json) { return Regex.IsMatch(json, "\"code\"\\s*:\\s*0(?:\\s*[,}])"); }
        private void Reset() { sessionReady = false; sessionEndpoint = null; }
        private static string NetworkError(Exception ex)
        {
            var web = ex as WebException;
            if (web != null && web.Status == WebExceptionStatus.Timeout) return "Network timeout: read/write";
            if (ex is InvalidOperationException) return "Network error: " + ex.Message;
            if (web != null && web.Response != null) return "Network error: HTTP " + (int)((HttpWebResponse)web.Response).StatusCode;
            return "Network error: " + ex.Message;
        }

        private static string DecodeName(string name)
        {
            if ((name.Length & 1) != 0 || name.Length == 0) return name;
            try
            {
                byte[] bytes = new byte[name.Length / 2];
                for (int i = 0; i < bytes.Length; i++) bytes[i] = byte.Parse(name.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                string decoded = Encoding.UTF8.GetString(bytes);
                return decoded.IndexOf('\uFFFD') >= 0 ? name : decoded;
            }
            catch { return name; }
        }

        private static string Escape(string value) { return value.Replace("\\", "\\\\").Replace("\"", "\\\""); }
    }
}
