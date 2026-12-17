using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Diagnostics;

namespace FanPlugin.Wrapper
{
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
            bool readResponse)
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

                        string terminator = message != null && message.Contains("bfb5d2a2")
                            ? "bfb5d2a2"
                            : message != null && message.Contains("a4a8c2e3") ? "a4a8c2e3" : null;
                        if (terminator == null)
                        {
                            return FanTcpResult.Failure("Network error: Unknown response framing.");
                        }

                        byte[] marker = Encoding.ASCII.GetBytes(terminator);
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
                                response.Write(buffer, 0, bytes);
                                if (EndsWith(response, marker))
                                    return FanTcpResult.Success(Encoding.ASCII.GetString(response.ToArray()));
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

        private static bool EndsWith(MemoryStream stream, byte[] marker)
        {
            if (stream.Length < marker.Length) return false;
            byte[] buffer = stream.GetBuffer();
            int offset = (int)stream.Length - marker.Length;
            for (int i = 0; i < marker.Length; i++)
                if (buffer[offset + i] != marker[i]) return false;
            return true;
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
