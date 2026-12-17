using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Diagnostics;

namespace FanPlugin.Wrapper
{
    internal sealed class FanPlaybackHistory
    {
        private string serverIp;
        private int serverPort;
        private int? previousVideoId;
        private int? actualVideoId;

        internal FanPlaybackHistory(string serverIp, int serverPort)
        {
            this.serverIp = serverIp;
            this.serverPort = serverPort;
        }

        internal void EndpointChanged(string newServerIp, int newServerPort)
        {
            if (serverPort == newServerPort && string.Equals(serverIp, newServerIp, StringComparison.Ordinal)) return;
            serverIp = newServerIp;
            serverPort = newServerPort;
            previousVideoId = null;
            actualVideoId = null;
        }

        internal void Record(int videoId)
        {
            previousVideoId = actualVideoId;
            actualVideoId = videoId;
        }

        internal bool TryGetPrevious(out int videoId)
        {
            videoId = previousVideoId.GetValueOrDefault();
            return previousVideoId.HasValue;
        }

        internal bool TryGetActual(out int videoId)
        {
            videoId = actualVideoId.GetValueOrDefault();
            return actualVideoId.HasValue;
        }
    }

    internal sealed class FanTcpResult
    {
        private FanTcpResult(bool succeeded, string value, string error)
        {
            Succeeded = succeeded;
            Value = value;
            Error = error;
        }

        internal bool Succeeded { get; private set; }
        internal string Value { get; private set; }
        internal string Error { get; private set; }

        internal static FanTcpResult Success(string value)
        {
            return new FanTcpResult(true, value, null);
        }

        internal static FanTcpResult Failure(string error)
        {
            return new FanTcpResult(false, null, error);
        }
    }

    internal static class FanTcpTransport
    {
        private const int MaximumResponseSize = 64 * 1024;
        internal static FanTcpResult Send(
            string serverIp,
            int serverPort,
            int connectTimeoutMs,
            int socketTimeoutMs,
            string message,
            bool readResponse,
            string responseTerminator = null)
        {
            if (connectTimeoutMs <= 0 || socketTimeoutMs <= 0)
            {
                return FanTcpResult.Failure("Network error: Timeout values must be positive.");
            }

            using (var client = new TcpClient())
            {
                IAsyncResult connectAttempt = null;
                WaitHandle connectWaitHandle = null;

                try
                {
                    connectAttempt = client.BeginConnect(serverIp, serverPort, null, null);
                    connectWaitHandle = connectAttempt.AsyncWaitHandle;
                    if (!connectWaitHandle.WaitOne(connectTimeoutMs))
                    {
                        client.Close();
                        try
                        {
                            client.EndConnect(connectAttempt);
                        }
                        catch
                        {
                            // Closing the client cancels the pending connect attempt.
                        }

                        return FanTcpResult.Failure("Network timeout: connect");
                    }

                    client.EndConnect(connectAttempt);
                    using (NetworkStream stream = client.GetStream())
                    {
                        stream.ReadTimeout = socketTimeoutMs;
                        stream.WriteTimeout = socketTimeoutMs;

                        byte[] data = Encoding.ASCII.GetBytes(message);
                        stream.Write(data, 0, data.Length);

                        if (!readResponse)
                        {
                            return FanTcpResult.Success("Command successfull");
                        }

                        if (string.IsNullOrEmpty(responseTerminator))
                        {
                            return FanTcpResult.Failure("Network error: Unknown response framing.");
                        }

                        byte[] marker = Encoding.ASCII.GetBytes(responseTerminator);
                        using (var response = new MemoryStream())
                        {
                            var buffer = new byte[1024];
                            var deadline = Stopwatch.StartNew();
                            while (response.Length < MaximumResponseSize)
                            {
                                int remaining = socketTimeoutMs - (int)deadline.ElapsedMilliseconds;
                                if (remaining <= 0) return FanTcpResult.Failure("Network timeout: read");
                                stream.ReadTimeout = remaining;
                                int bytes = stream.Read(buffer, 0, Math.Min(buffer.Length, MaximumResponseSize - (int)response.Length));
                                if (bytes == 0) return FanTcpResult.Failure("Network error: Empty or truncated response.");
                                int priorLength = (int)response.Length;
                                response.Write(buffer, 0, bytes);
                                int frameEnd = FindTerminator(response.GetBuffer(), priorLength, (int)response.Length, marker);
                                if (frameEnd >= 0)
                                {
                                    return FanTcpResult.Success(Encoding.ASCII.GetString(response.GetBuffer(), 0, frameEnd));
                                }
                            }
                            return FanTcpResult.Failure("Network error: Response exceeds 64 KiB.");
                        }
                    }
                }
                catch (ArgumentNullException e)
                {
                    return FanTcpResult.Failure("Network error: " + e.Message);
                }
                catch (ArgumentException e)
                {
                    return FanTcpResult.Failure("Network error: " + e.Message);
                }
                catch (SocketException e)
                {
                    if (e.SocketErrorCode == SocketError.TimedOut)
                    {
                        return FanTcpResult.Failure("Network timeout: " + e.SocketErrorCode);
                    }
                    return FanTcpResult.Failure("Network error: " + e.SocketErrorCode);
                }
                catch (IOException e)
                {
                    SocketException socketException = FindSocketException(e);
                    if (socketException != null && socketException.SocketErrorCode == SocketError.TimedOut)
                    {
                        return FanTcpResult.Failure("Network timeout: read/write");
                    }
                    return FanTcpResult.Failure("Network error: " + e.Message);
                }
                catch (ObjectDisposedException e)
                {
                    return FanTcpResult.Failure("Network error: " + e.Message);
                }
                finally
                {
                    if (connectWaitHandle != null)
                    {
                        connectWaitHandle.Close();
                    }
                }
            }
        }

        private static int FindTerminator(byte[] data, int start, int end, byte[] marker)
        {
            int first = Math.Max(0, start - marker.Length + 1);
            for (int offset = first; offset <= end - marker.Length; offset++)
            {
                int index = 0;
                while (index < marker.Length && data[offset + index] == marker[index]) index++;
                if (index == marker.Length) return offset + marker.Length;
            }
            return -1;
        }

        private static SocketException FindSocketException(Exception exception)
        {
            while (exception != null)
            {
                SocketException socketException = exception as SocketException;
                if (socketException != null)
                {
                    return socketException;
                }
                exception = exception.InnerException;
            }
            return null;
        }
    }
}
