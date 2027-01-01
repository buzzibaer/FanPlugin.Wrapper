using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web.Script.Serialization;

namespace FanPlugin.Wrapper
{
    /// <summary>HTTP interface for app-controlled SD-card playback on Missyou fans.</summary>
    [System.Runtime.InteropServices.Guid("915a8650-dfcd-3c57-91ca-c83e69ea1b92")]
    public class FanHttp
    {
        public const string DefaultServerIp = "192.168.4.1";
        public const int DefaultServerPort = 80;
        private const int MaximumResponseBytes = 1024 * 1024;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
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
            return playVideoWithName(id.ToString("D6", CultureInfo.InvariantCulture) + ".bin");
        }

        [System.Runtime.InteropServices.ComVisible(false)]
        public string playVideoWithName(string filename)
        {
            if (string.IsNullOrWhiteSpace(filename) || filename == "." || filename == ".."
                || filename.IndexOfAny(new[] { '/', '\\', '\0' }) >= 0)
                return "Invalid file name";

            try
            {
                EnsureSession();
                if (!ReadFileNames().Contains(filename))
                    return "File not found on fan: " + filename;

                ParseResponse(Get("/DCIM/" + EncodeName(filename) + "?act=play"));
                return "Command successfull";
            }
            catch (Exception ex) { Reset(); return NetworkError(ex); }
        }

        public string getFileListFromFan()
        {
            try
            {
                EnsureSession();
                return Json.Serialize(ReadFileNames());
            }
            catch (Exception ex) { Reset(); return NetworkError(ex); }
        }

        private List<string> ReadFileNames()
        {
            var response = ParseResponse(Get("/DCIM"));
            object[] files = response.ContainsKey("files") ? response["files"] as object[] : null;
            if (files == null) throw new InvalidDataException("Device file list is missing.");
            var names = new List<string>();
            foreach (object file in files)
            {
                string encoded = file as string;
                if (encoded == null) throw new InvalidDataException("Invalid device file entry.");
                names.Add(DecodeName(encoded));
            }
            return names;
        }

        public string getPlaybackStatus()
        {
            try
            {
                EnsureSession();
                var status = ParseResponse(Get("/ctrl/play?action=status"));
                object current;
                if (status.TryGetValue("current", out current) && current is string)
                    status["current"] = DecodeName((string)current);
                return Json.Serialize(status);
            }
            catch (Exception ex) { Reset(); return NetworkError(ex); }
        }

        private void EnsureSession()
        {
            if (sessionReady && sessionEndpoint == Endpoint) return;
            IPAddress address;
            if (!IPAddress.TryParse(serverIp, out address) || serverPort < 1 || serverPort > 65535)
                throw new InvalidOperationException("ServerIp must be a literal IP address and ServerPort must be 1..65535.");
            if (connectTimeoutMs <= 0 || socketTimeoutMs <= 0) throw new InvalidOperationException("Timeout values must be positive.");
            ParseResponse(Get("/ctrl/session"));
            ParseResponse(Get("/info"), allowMissingCode: true);
            sessionEndpoint = Endpoint;
            sessionReady = true;
        }

        private string Endpoint { get { return serverIp + ":" + serverPort.ToString(CultureInfo.InvariantCulture); } }
        private string Get(string path)
        {
            int queryIndex = path.IndexOf('?');
            var builder = new UriBuilder(Uri.UriSchemeHttp, serverIp, serverPort)
            {
                Path = queryIndex < 0 ? path : path.Substring(0, queryIndex),
                Query = queryIndex < 0 ? string.Empty : path.Substring(queryIndex + 1)
            };
            var request = (HttpWebRequest)WebRequest.Create(builder.Uri);
            request.Method = "GET";
            request.Timeout = connectTimeoutMs;
            request.ReadWriteTimeout = socketTimeoutMs;
            request.Proxy = null;
            request.AllowAutoRedirect = false;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var input = response.GetResponseStream())
                using (var output = new MemoryStream())
                {
                    if ((int)response.StatusCode < 200 || (int)response.StatusCode >= 300)
                        throw new InvalidDataException("HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture));
                    byte[] buffer = new byte[8192];
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        if (output.Length + count > MaximumResponseBytes) throw new InvalidDataException("HTTP response exceeds 1 MiB.");
                        output.Write(buffer, 0, count);
                    }
                    return Encoding.UTF8.GetString(output.ToArray());
                }
            }
            catch (WebException exception)
            {
                if (exception.Response != null)
                {
                    var response = exception.Response as HttpWebResponse;
                    int status = response == null ? 0 : (int)response.StatusCode;
                    exception.Response.Dispose();
                    if (status != 0) throw new InvalidDataException("HTTP " + status.ToString(CultureInfo.InvariantCulture));
                }
                throw;
            }
        }

        private static System.Collections.Generic.Dictionary<string, object> ParseResponse(string json, bool allowMissingCode = false)
        {
            var data = Json.DeserializeObject(json) as System.Collections.Generic.Dictionary<string, object>;
            if (data == null) throw new InvalidDataException("Invalid JSON response.");
            object code;
            if (!data.TryGetValue("code", out code))
            {
                if (allowMissingCode) return data;
                throw new InvalidDataException("Response code is missing.");
            }
            if (!(code is int) || (int)code != 0) throw new InvalidDataException("Device rejected HTTP command.");
            return data;
        }

        private static string DecodeName(string hex)
        {
            if ((hex.Length & 1) != 0) throw new InvalidDataException("Invalid hex file name.");
            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Encoding.GetEncoding(936).GetString(bytes);
        }

        private static string EncodeName(string name)
        {
            byte[] bytes = Encoding.GetEncoding(936).GetBytes(name);
            var result = new StringBuilder(bytes.Length * 2);
            foreach (byte value in bytes) result.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return result.ToString();
        }

        private void Reset() { sessionReady = false; sessionEndpoint = null; }
        private static string NetworkError(Exception ex)
        {
            var web = ex as WebException;
            if (web != null && web.Status == WebExceptionStatus.Timeout) return "Network timeout: read/write";
            if (ex is InvalidDataException && ex.Message.StartsWith("HTTP ", StringComparison.Ordinal)) return "Network error: " + ex.Message;
            if (ex is InvalidOperationException) return "Network error: " + ex.Message;
            if (web != null && web.Response != null) return "Network error: HTTP " + (int)((HttpWebResponse)web.Response).StatusCode;
            var socket = ex as SocketException;
            return "Network error: " + (socket == null ? ex.Message : socket.SocketErrorCode.ToString());
        }
    }
}
