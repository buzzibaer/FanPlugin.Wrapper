using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FanPlugin.Wrapper;

namespace FanPlugin.Wrapper.Tests
{
    [TestClass]
    public class FanHttpTests
    {
        [TestMethod]
        public void InvalidIdsAreRejectedWithoutConnecting()
        {
            var fan = new FanHttp { ServerIp = "127.0.0.1", ServerPort = 1 };
            foreach (string id in new[] { null, "", "-1", "100", "abc", "1.5" })
                Assert.AreEqual("Invalid videoID", fan.playVideoWithId(id));
        }

        [TestMethod]
        public void PlayListsAndStatusUseReadOnlyHttpEndpoints()
        {
            using (var server = new LoopbackServer())
            {
                var fan = new FanHttp { ServerIp = "127.0.0.1", ServerPort = server.Port };
                Assert.AreEqual("Command successfull", fan.playVideoWithId("5"));
                Assert.AreEqual("[\"a.bin\",\"你好.bin\",\"000005.bin\"]", fan.getFileListFromFan());
                Assert.AreEqual("{\"code\":0,\"current\":\"D6.bin\",\"state\":\"ing\"}", fan.getPlaybackStatus());
                Assert.IsTrue(server.Requests.Contains("GET /ctrl/session HTTP/1.1"));
                Assert.IsTrue(server.Requests.Contains("GET /info HTTP/1.1"));
                Assert.IsTrue(server.Requests.Contains("GET /DCIM/3030303030352e62696e?act=play HTTP/1.1"));
                Assert.IsTrue(server.Requests.Contains("GET /DCIM HTTP/1.1"));
                Assert.IsTrue(server.Requests.Contains("GET /ctrl/play?action=status HTTP/1.1"));
                Assert.IsFalse(server.Requests.Contains("POST "));
            }
        }

        [TestMethod]
        public void PlaybackByIdRejectsMissingFileWithoutSendingPlay()
        {
            using (var server = new LoopbackServer())
            {
                server.BodyFor = path => path == "/DCIM"
                    ? "{\"code\":0,\"files\":[\"3035616e676c6572666973682e62696e\"]}"
                    : "{\"code\":0}";
                var fan = new FanHttp { ServerIp = "127.0.0.1", ServerPort = server.Port };
                Assert.AreEqual("File not found on fan: 000005.bin", fan.playVideoWithId("5"));
                Assert.IsTrue(server.Requests.Contains("GET /DCIM HTTP/1.1"));
                Assert.IsFalse(server.Requests.Contains("?act=play"));
            }
        }

        [TestMethod]
        public void PlaybackByNameUsesExactNameIncludingSpaces()
        {
            using (var server = new LoopbackServer())
            {
                server.BodyFor = path => path == "/DCIM"
                    ? "{\"code\":0,\"files\":[\"303277696e65202e62696e\"]}"
                    : "{\"code\":0}";
                var fan = new FanHttp { ServerIp = "127.0.0.1", ServerPort = server.Port };
                Assert.AreEqual("Command successfull", fan.playVideoWithName("02wine .bin"));
                Assert.IsTrue(server.Requests.Contains("GET /DCIM/303277696e65202e62696e?act=play HTTP/1.1"));
                Assert.AreEqual("File not found on fan: 02Wine .bin", fan.playVideoWithName("02Wine .bin"));
            }
        }

        [TestMethod]
        public void PlaybackReturnsErrorWhenDeviceRejectsCommand()
        {
            using (var server = new LoopbackServer())
            {
                server.BodyFor = path => path == "/DCIM/3030303030352e62696e?act=play"
                    ? "{\"code\":2}" : "{\"code\":0,\"files\":[\"3030303030352e62696e\"]}";
                var fan = new FanHttp { ServerIp = "127.0.0.1", ServerPort = server.Port };
                StringAssert.StartsWith(fan.playVideoWithId("5"), "Network error:");
            }
        }

        [TestMethod]
        public void RedirectResponseIsNotAcceptedAsJsonSuccess()
        {
            using (var server = new LoopbackServer())
            {
                server.StatusCode = 302;
                var fan = new FanHttp { ServerIp = "127.0.0.1", ServerPort = server.Port };
                StringAssert.StartsWith(fan.getPlaybackStatus(), "Network error:");
            }
        }

        [TestMethod]
        public void MalformedAndRejectedResponsesAreErrorsNotEmptySuccess()
        {
            using (var server = new LoopbackServer())
            {
                var fan = new FanHttp { ServerIp = "127.0.0.1", ServerPort = server.Port };
                server.BodyFor = path => path == "/DCIM" ? "{\"code\":2,\"files\":[]}" : "{\"code\":0}";
                StringAssert.StartsWith(fan.getFileListFromFan(), "Network error:");
                server.BodyFor = path => path == "/ctrl/session" ? "{}" : "not json";
                StringAssert.StartsWith(fan.playVideoWithId("1"), "Network error:");
            }
        }

        [TestMethod]
        public void ReusesSessionUntilSettingsChangeAndRebootstrapsAfterError()
        {
            using (var server = new LoopbackServer())
            {
                var fan = new FanHttp { ServerIp = "127.0.0.1", ServerPort = server.Port };
                fan.getPlaybackStatus();
                int firstCount = server.RequestCount;
                fan.getPlaybackStatus();
                Assert.AreEqual(firstCount + 1, server.RequestCount);
                server.StatusCode = 503;
                StringAssert.StartsWith(fan.getFileListFromFan(), "Network error: HTTP 503");
                server.StatusCode = 200;
                fan.getPlaybackStatus();
                Assert.AreEqual(firstCount + 5, server.RequestCount);
                fan.SocketTimeoutMs = 3100;
                fan.getPlaybackStatus();
                Assert.AreEqual(firstCount + 8, server.RequestCount);
            }
        }

        [TestMethod]
        public void HttpFailureIsReturnedAsNetworkError()
        {
            using (var server = new LoopbackServer())
            {
                server.StatusCode = 503;
                var fan = new FanHttp { ServerIp = "127.0.0.1", ServerPort = server.Port };
                StringAssert.StartsWith(fan.getFileListFromFan(), "Network error:");
            }
        }

        private sealed class LoopbackServer : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly Thread thread;
            public int Port { get; private set; }
            public int StatusCode = 200;
            public string Requests = "";
            public Func<string, string> BodyFor;
            public int RequestCount;

            public LoopbackServer()
            {
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                thread = new Thread(Serve) { IsBackground = true };
                thread.Start();
            }

            private void Serve()
            {
                while (true)
                {
                    TcpClient client;
                    try { client = listener.AcceptTcpClient(); }
                    catch (SocketException) { return; }
                    using (client)
                    using (var stream = client.GetStream())
                    {
                        stream.ReadTimeout = 3000;
                        var bytes = new System.Collections.Generic.List<byte>();
                        while (true)
                        {
                            int b;
                            try { b = stream.ReadByte(); } catch { return; }
                            if (b < 0) return;
                            bytes.Add((byte)b);
                            int n = bytes.Count;
                            if (n >= 4 && bytes[n - 4] == 13 && bytes[n - 3] == 10 && bytes[n - 2] == 13 && bytes[n - 1] == 10) break;
                        }
                        string request = System.Text.Encoding.ASCII.GetString(bytes.ToArray());
                        lock (this) { Requests += request; RequestCount++; }
                        string path = request.Split(' ')[1];
                        string body = BodyFor != null ? BodyFor(path) : StatusCode == 503 ? "unavailable"
                            : path == "/ctrl/session" || path == "/info" ? "{\"code\":0}"
                            : path == "/DCIM" ? "{\"code\":0,\"files\":[\"612e62696e\",\"c4e3bac32e62696e\",\"3030303030352e62696e\"]}"
                            : path == "/ctrl/play?action=status" ? "{\"code\":0,\"current\":\"44362e62696e\",\"state\":\"ing\"}"
                            : "{\"code\":0}";
                        byte[] payload = System.Text.Encoding.UTF8.GetBytes(body);
                        byte[] header = System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 " + StatusCode + " Test\r\nContent-Type: application/json\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n\r\n");
                        stream.Write(header, 0, header.Length);
                        stream.Write(payload, 0, payload.Length);
                    }
                }
            }

            public void Dispose()
            {
                listener.Stop();
                thread.Join(1000);
            }
        }
    }
}
