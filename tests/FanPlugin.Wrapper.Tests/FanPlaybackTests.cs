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
        public void FanAndFanV3_PlayOldAdvancesHistoryAndPreservesPreviousAfterFailedSend()
        {
            AssertHistoryBehavior(false);
            AssertHistoryBehavior(true);
        }

        [TestMethod]
        public void FanAndFanV3_PlayOldCanReplayZero()
        {
            AssertZeroHistory(false);
            AssertZeroHistory(true);
        }

        private static void AssertZeroHistory(bool version3)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var packets = new List<string>();
            Task server = Task.Run(() =>
            {
                for (int i = 0; i < 3; i++)
                {
                    using (TcpClient client = listener.AcceptTcpClient())
                    using (NetworkStream stream = client.GetStream())
                    {
                        var data = new byte[128];
                        int count;
                        var packet = new StringBuilder();
                        while ((count = stream.Read(data, 0, data.Length)) > 0)
                            packet.Append(Encoding.ASCII.GetString(data, 0, count));
                        packets.Add(packet.ToString());
                    }
                }
            });
            try
            {
                if (version3)
                {
                    var fan = new FanV3 { ServerIp = "127.0.0.1", ServerPort = port };
                    fan.playVideoWithId("0");
                    fan.playVideoWithId("7");
                    Assert.AreEqual("Command successfull", fan.playOldFromFan());
                }
                else
                {
                    var fan = new Fan { ServerIp = "127.0.0.1", ServerPort = port };
                    fan.playVideoWithId("0");
                    fan.playVideoWithId("7");
                    Assert.AreEqual("Command successfull", fan.playOldFromFan());
                }
                Assert.IsTrue(server.Wait(3000));
                Assert.IsFalse(listener.Pending(), "No extra connection should be opened for playback history.");
                string expected = version3 ? "c31c40abe00a4a8c2e3" : "c0eeb7c9baa3020000000014cc40lfj00bfb5d2a2";
                Assert.AreEqual(expected, packets[2]);
            }
            finally
            {
                listener.Stop();
                server.Wait(3000);
            }
        }

        private static void AssertHistoryBehavior(bool version3)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var received = new List<string>();
            Task server = Task.Run(() =>
            {
                for (int i = 0; i < 6; i++)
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
            try
            {
            object fan = version3
                ? (object)new FanV3 { ServerIp = "127.0.0.1", ServerPort = port }
                : new Fan { ServerIp = "127.0.0.1", ServerPort = port };
            Func<string, string> play = id => version3
                ? ((FanV3)fan).playVideoWithId(id)
                : ((Fan)fan).playVideoWithId(id);
            Assert.AreEqual("No previous video ID", version3
                ? ((FanV3)fan).playOldFromFan()
                : ((Fan)fan).playOldFromFan());
            object other = version3
                ? (object)new FanV3 { ServerIp = "127.0.0.1", ServerPort = port }
                : new Fan { ServerIp = "127.0.0.1", ServerPort = port };
            Assert.AreEqual("No previous video ID", version3
                ? ((FanV3)other).playOldFromFan()
                : ((Fan)other).playOldFromFan());
            play("3");
            play("5");
            if (version3) ((FanV3)fan).ServerPort = port;
            else ((Fan)fan).ServerPort = port;
            if (version3) ((FanV3)fan).SocketTimeoutMs = 0;
            else ((Fan)fan).SocketTimeoutMs = 0;
            StringAssert.StartsWith(play("6"), "Network error:");
            if (version3) ((FanV3)fan).SocketTimeoutMs = 1000;
            else ((Fan)fan).SocketTimeoutMs = 1000;
            if (version3) Assert.AreEqual("Command successfull", ((FanV3)fan).playOldFromFan());
            else Assert.AreEqual("Command successfull", ((Fan)fan).playOldFromFan());
            play("6");
            if (version3) Assert.AreEqual("Command successfull", ((FanV3)fan).playOldFromFan());
            else Assert.AreEqual("Command successfull", ((Fan)fan).playOldFromFan());
            if (version3) Assert.AreEqual("Command successfull", ((FanV3)fan).playOldFromFan());
            else Assert.AreEqual("Command successfull", ((Fan)fan).playOldFromFan());
            Assert.IsTrue(server.Wait(3000));
            Assert.AreEqual(6, received.Count);
            Assert.IsFalse(listener.Pending(), "No extra connection should be opened for missing history.");
            string[] expected = version3
                ? new[] { "c31c40abe03a4a8c2e3", "c31c40abe05a4a8c2e3", "c31c40abe03a4a8c2e3", "c31c40abe06a4a8c2e3", "c31c40abe03a4a8c2e3", "c31c40abe06a4a8c2e3" }
                : new[] { "c0eeb7c9baa3020000000014cc40lfj03bfb5d2a2", "c0eeb7c9baa3020000000014cc40lfj05bfb5d2a2", "c0eeb7c9baa3020000000014cc40lfj03bfb5d2a2", "c0eeb7c9baa3020000000014cc40lfj06bfb5d2a2", "c0eeb7c9baa3020000000014cc40lfj03bfb5d2a2", "c0eeb7c9baa3020000000014cc40lfj06bfb5d2a2" };
            for (int i = 0; i < expected.Length; i++)
                Assert.AreEqual(expected[i], received[i], "Packet " + i);

            if (version3)
            {
                ((FanV3)fan).ServerPort = port + 1;
                ((FanV3)fan).ServerPort = port;
                ((FanV3)fan).ServerIp = "127.0.0.2";
                ((FanV3)fan).ServerIp = "127.0.0.1";
                Assert.AreEqual("No previous video ID", ((FanV3)fan).playOldFromFan());
            }
            else
            {
                ((Fan)fan).ServerPort = port + 1;
                ((Fan)fan).ServerPort = port;
                ((Fan)fan).ServerIp = "127.0.0.2";
                ((Fan)fan).ServerIp = "127.0.0.1";
                Assert.AreEqual("No previous video ID", ((Fan)fan).playOldFromFan());
            }
            }
            finally
            {
                listener.Stop();
                server.Wait(3000);
            }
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
