using System;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;

namespace VexBloxLauncher
{
    internal sealed class PresenceInfo
    {
        public string UserName;
        public string UserId;
        public string GameName;
        public string PlaceId;
        public string Year;
        public string JoinUrl;
    }

    internal sealed class DiscordPresence : IDisposable
    {
        public const string ApplicationId = "1578770716336324748";
        public const string DiscordInvite = "https://discord.com/invite/34ec7rGYMu";
        public const string SiteUrl = "https://vexblx.fun";

        private readonly long _start = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        private NamedPipeClientStream _pipe;

        public bool Connected => _pipe != null && _pipe.IsConnected;

        public bool TryConnect()
        {
            Close();
            for (var i = 0; i < 10; i++)
            {
                NamedPipeClientStream pipe = null;
                try
                {
                    pipe = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.None);
                    pipe.Connect(300);
                    _pipe = pipe;
                    Write(0, "{\"v\":1,\"client_id\":\"" + ApplicationId + "\"}");
                    var reply = Read();
                    if (reply == null || reply.IndexOf("\"READY\"", StringComparison.Ordinal) < 0)
                    {
                        Close();
                        continue;
                    }
                    return true;
                }
                catch (Exception)
                {
                    if (pipe != null)
                        pipe.Dispose();
                    _pipe = null;
                }
            }
            return false;
        }

        public bool Update(PresenceInfo info)
        {
            if (!Connected)
                return false;
            try
            {
                var user = string.IsNullOrEmpty(info.UserName) ? "Player" : info.UserName;
                var details = "Playing " + Clip(info.GameName, 110);
                var state = Clip(user + " (ID " + info.UserId + ") - " + info.Year, 120);

                var json = new StringBuilder();
                json.Append("{\"cmd\":\"SET_ACTIVITY\",\"nonce\":\"").Append(Guid.NewGuid().ToString("N")).Append("\",");
                json.Append("\"args\":{\"pid\":").Append(System.Diagnostics.Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture)).Append(",");
                json.Append("\"activity\":{");
                json.Append("\"details\":").Append(Quote(details)).Append(",");
                json.Append("\"state\":").Append(Quote(state)).Append(",");
                json.Append("\"timestamps\":{\"start\":").Append(_start.ToString(CultureInfo.InvariantCulture)).Append("},");
                json.Append("\"buttons\":[");
                json.Append("{\"label\":").Append(Quote(Clip("Join " + user, 32))).Append(",\"url\":").Append(Quote(info.JoinUrl)).Append("},");
                json.Append("{\"label\":\"Join the discord\",\"url\":").Append(Quote(DiscordInvite)).Append("}");
                json.Append("]}}}");

                Write(1, json.ToString());
                Read();
                return true;
            }
            catch (Exception)
            {
                Close();
                return false;
            }
        }

        public void Clear()
        {
            if (!Connected)
                return;
            try
            {
                var pid = System.Diagnostics.Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture);
                Write(1, "{\"cmd\":\"SET_ACTIVITY\",\"nonce\":\"" + Guid.NewGuid().ToString("N") + "\",\"args\":{\"pid\":" + pid + "}}");
                Read();
            }
            catch (Exception)
            {
            }
        }

        public void Dispose()
        {
            Clear();
            Close();
        }

        private void Close()
        {
            if (_pipe != null)
            {
                try { _pipe.Dispose(); } catch (Exception) { }
                _pipe = null;
            }
        }

        private void Write(int opcode, string payload)
        {
            var body = Encoding.UTF8.GetBytes(payload);
            var frame = new byte[8 + body.Length];
            BitConverter.GetBytes(opcode).CopyTo(frame, 0);
            BitConverter.GetBytes(body.Length).CopyTo(frame, 4);
            body.CopyTo(frame, 8);
            _pipe.Write(frame, 0, frame.Length);
            _pipe.Flush();
        }

        private string Read()
        {
            var header = new byte[8];
            if (!Fill(header))
                return null;
            var length = BitConverter.ToInt32(header, 4);
            if (length < 0 || length > 1024 * 1024)
                return null;
            var body = new byte[length];
            if (!Fill(body))
                return null;
            return Encoding.UTF8.GetString(body);
        }

        private bool Fill(byte[] buffer)
        {
            var done = 0;
            while (done < buffer.Length)
            {
                var read = _pipe.Read(buffer, done, buffer.Length - done);
                if (read <= 0)
                    return false;
                done += read;
            }
            return true;
        }

        private static string Clip(string value, int max)
        {
            value = value ?? "";
            return value.Length <= max ? value : value.Substring(0, max - 1) + ".";
        }

        private static string Quote(string value)
        {
            var sb = new StringBuilder("\"");
            foreach (var c in value ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
