using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace FanPlugin.Wrapper.Tests
{
    [TestClass]
    public class FanPlaybackTests
    {
        [TestMethod]
        public void Fan_PlayVideoWithId_RejectsInvalidIdBeforeNetworkAccess()
        {
            var fan = new Fan { ServerIp = "", ServerPort = 0 };

            Assert.AreEqual("Invalid videoID", fan.playVideoWithId("abc"));
        }

        [TestMethod]
        public void FanV3_PlayVideoWithId_RejectsInvalidIdBeforeNetworkAccess()
        {
            var fan = new FanV3 { ServerIp = "", ServerPort = 0 };

            Assert.AreEqual("Invalid videoID", fan.playVideoWithId("abc"));
        }

        [TestMethod]
        public void Fan_PlayVideoWithId_ReturnsConnectionFailure()
        {
            var fan = new Fan { ServerIp = "127.0.0.1", ServerPort = ClosedLoopbackPort.Get() };

            string result = fan.playVideoWithId("6");

            StringAssert.StartsWith(result, "Network error:");
        }

        [TestMethod]
        public void FanV3_PlayVideoWithId_ReturnsConnectionFailure()
        {
            var fan = new FanV3 { ServerIp = "127.0.0.1", ServerPort = ClosedLoopbackPort.Get() };

            string result = fan.playVideoWithId("6");

            StringAssert.StartsWith(result, "Network error:");
        }

        [TestMethod]
        public void FanAndFanV3_PlayOldSendsPreviousZeroIdOnceAndKeepsHistoryInstanceLocal()
        {
            AssertHistoryBehavior(false);
            AssertHistoryBehavior(true);
        }

        private static void AssertHistoryBehavior(bool version3)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var received = new List<string>();
            Task server = Task.Run(() =>
            {
                for (int i = 0; i < 3; i++)
                {
                    using (TcpClient client = listener.AcceptTcpClient())
                    using (NetworkStream stream = client.GetStream())
                    {
                        var data = new byte[256];
                        int count;
                        var message = new StringBuilder();
                        while ((count = stream.Read(data, 0, data.Length)) > 0)
                            message.Append(Encoding.ASCII.GetString(data, 0, count));
                        received.Add(message.ToString());
                    }
                }
            });
            object fan = version3
                ? (object)new FanV3 { ServerIp = "127.0.0.1", ServerPort = port }
                : new Fan { ServerIp = "127.0.0.1", ServerPort = port };
            Func<string, string> play = id => version3
                ? ((FanV3)fan).playVideoWithId(id)
                : ((Fan)fan).playVideoWithId(id);
            Action old = () =>
            {
                if (version3) ((FanV3)fan).playOldFromFan();
                else ((Fan)fan).playOldFromFan();
            };
            Assert.AreEqual("No previous video ID", version3
                ? ((FanV3)fan).playOldFromFan()
                : ((Fan)fan).playOldFromFan());
            play("0");
            play("5");
            old();
            Assert.IsTrue(server.Wait(3000));
            listener.Stop();
            Assert.AreEqual(3, received.Count);
            StringAssert.Contains(received[2], version3 ? "40abe00" : "40lfj00");
            Assert.IsFalse(received[2].StartsWith("Old ID = "));
        }
    }

    internal static class ClosedLoopbackPort
    {
        internal static int Get()
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}
