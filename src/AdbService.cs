using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ASKeyMapper
{
    public enum CropMode
    {
        AutoWsaWindow,
        TrimBlackBorders,
        FullDisplay
    }

    public class AdbDevice
    {
        public string Serial { get; set; }
        public string State { get; set; }
        public string Model { get; set; }
        public string Product { get; set; }
        public string TransportId { get; set; }

        public bool IsOnline
        {
            get { return string.Equals(State, "device", StringComparison.OrdinalIgnoreCase); }
        }

        public override string ToString()
        {
            string display = Serial;
            if (!string.IsNullOrEmpty(Model)) display += " (" + Model + ")";
            display += " [" + State + "]";
            return display;
        }
    }

    public class AdbService
    {
        private static AdbService _instance;
        public static AdbService Instance
        {
            get
            {
                if (_instance == null) _instance = new AdbService();
                return _instance;
            }
        }

        public string AdbPath { get; set; }

        public AdbService()
        {
            AdbPath = FindAdb();
        }

        private string FindAdb()
        {
            string[] commonPaths = new string[]
            {
                @"C:\Windows\adb.exe",
                @"C:\Program Files (x86)\Minimal ADB and Fastboot\adb.exe",
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) + @"\Android\Sdk\platform-tools\adb.exe"
            };

            foreach (var path in commonPaths)
            {
                if (File.Exists(path))
                {
                    return path;
                }
            }

            return "adb"; // Fall back to PATH
        }

        public string RunCommand(string arguments, int timeoutMs = 10000)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = AdbPath,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8
                };

                using (var proc = Process.Start(psi))
                {
                    string output = proc.StandardOutput.ReadToEnd();
                    string error = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(timeoutMs);

                    if (!string.IsNullOrEmpty(error))
                    {
                        return (output + Environment.NewLine + error).Trim();
                    }
                    return output.Trim();
                }
            }
            catch (Exception ex)
            {
                return "Error executing adb: " + ex.Message;
            }
        }

        public List<AdbDevice> GetDevices()
        {
            var list = new List<AdbDevice>();
            string output = RunCommand("devices -l");

            string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.StartsWith("List of devices attached", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("* daemon", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var parts = Regex.Split(line, @"\s+");
                if (parts.Length >= 2)
                {
                    var dev = new AdbDevice
                    {
                        Serial = parts[0],
                        State = parts[1]
                    };

                    for (int i = 2; i < parts.Length; i++)
                    {
                        if (parts[i].StartsWith("model:"))
                            dev.Model = parts[i].Substring("model:".Length);
                        else if (parts[i].StartsWith("product:"))
                            dev.Product = parts[i].Substring("product:".Length);
                        else if (parts[i].StartsWith("transport_id:"))
                            dev.TransportId = parts[i].Substring("transport_id:".Length);
                    }

                    list.Add(dev);
                }
            }

            return list;
        }

        public string Connect(string host, int port)
        {
            string target = host.Trim() + ":" + port;
            return RunCommand("connect " + target);
        }

        public string Disconnect(string host, int port)
        {
            string target = host.Trim() + ":" + port;
            return RunCommand("disconnect " + target);
        }

        public string Pair(string host, int port, string pairingCode)
        {
            string target = host.Trim() + ":" + port;
            return RunCommand("pair " + target + " " + pairingCode.Trim());
        }

        public Size? GetScreenResolution(string serial)
        {
            string cmd = (string.IsNullOrEmpty(serial) ? "" : "-s " + serial + " ") + "shell wm size";
            string res = RunCommand(cmd);

            Match m = Regex.Match(res, @"size:\s*(\d+)x(\d+)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                int w = int.Parse(m.Groups[1].Value);
                int h = int.Parse(m.Groups[2].Value);
                return new Size(w, h);
            }
            return null;
        }

        public Rectangle? GetActiveWindowBounds(string serial)
        {
            try
            {
                string cmd = (string.IsNullOrEmpty(serial) ? "" : "-s " + serial + " ") + "shell dumpsys window displays";
                string outStr = RunCommand(cmd, 3000);

                // Parse all standard tasks, ignoring WSA internal placeholder/home tasks
                MatchCollection matches = Regex.Matches(
                    outStr,
                    @"Task\{([^\}]+)\}\s*[\r\n]+\s*bounds=\[(-?\d+),(-?\d+)\]\[(-?\d+),(-?\d+)\]",
                    RegexOptions.IgnoreCase);

                Rectangle? firstVisibleApp = null;
                Rectangle? firstAnyApp = null;

                foreach (Match m in matches)
                {
                    string header = m.Groups[1].Value;
                    if (header.IndexOf("type=standard", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (header.IndexOf("com.microsoft.windows.placeholder", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (header.IndexOf("com.microsoft.windows.home", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    int left = int.Parse(m.Groups[2].Value);
                    int top = int.Parse(m.Groups[3].Value);
                    int right = int.Parse(m.Groups[4].Value);
                    int bottom = int.Parse(m.Groups[5].Value);
                    if (right <= left || bottom <= top) continue;

                    var rect = new Rectangle(left, top, right - left, bottom - top);
                    if (firstAnyApp == null) firstAnyApp = rect;

                    if (header.IndexOf("visible=true", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        firstVisibleApp = rect;
                        break;
                    }
                }

                if (firstVisibleApp.HasValue) return firstVisibleApp.Value;

                // Check 2: Touch exclude region (WSA window region), if smaller than full display
                Match touchMatch = Regex.Match(outStr, @"mTouchExcludeRegion=SkRegion\(\((-?\d+),(-?\d+),(-?\d+),(-?\d+)\)\)", RegexOptions.IgnoreCase);
                if (touchMatch.Success)
                {
                    int left = int.Parse(touchMatch.Groups[1].Value);
                    int top = int.Parse(touchMatch.Groups[2].Value);
                    int right = int.Parse(touchMatch.Groups[3].Value);
                    int bottom = int.Parse(touchMatch.Groups[4].Value);
                    if (right > left && bottom > top && (left > 0 || top > 0 || right < 1920 || bottom < 1200))
                    {
                        return new Rectangle(left, top, right - left, bottom - top);
                    }
                }

                // Check 3: Fallback to most recent real app task even if temporarily not visible
                if (firstAnyApp.HasValue) return firstAnyApp.Value;
            }
            catch { }

            return null;
        }

        public Rectangle DetectContentBounds(Bitmap bmp, int threshold = 8)
        {
            int width = bmp.Width;
            int height = bmp.Height;

            int minX = width, minY = height, maxX = 0, maxY = 0;

            BitmapData data = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int bytes = Math.Abs(data.Stride) * height;
                byte[] rgbValues = new byte[bytes];
                Marshal.Copy(data.Scan0, rgbValues, 0, bytes);

                int stride = data.Stride;

                // Step-sampled fast scan
                for (int y = 0; y < height; y += 4)
                {
                    int rowIdx = y * stride;
                    for (int x = 0; x < width; x += 4)
                    {
                        int idx = rowIdx + x * 4;
                        byte b = rgbValues[idx];
                        byte g = rgbValues[idx + 1];
                        byte r = rgbValues[idx + 2];

                        if (r > threshold || g > threshold || b > threshold)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }

            if (maxX > minX && maxY > minY)
            {
                minX = Math.Max(0, minX - 4);
                minY = Math.Max(0, minY - 4);
                maxX = Math.Min(width - 1, maxX + 4);
                maxY = Math.Min(height - 1, maxY + 4);
                return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
            }

            return new Rectangle(0, 0, width, height);
        }

        public Bitmap CropBitmap(Bitmap src, Rectangle cropRect)
        {
            // Clamp cropRect to src dimensions
            int x = Math.Max(0, Math.Min(cropRect.X, src.Width - 1));
            int y = Math.Max(0, Math.Min(cropRect.Y, src.Height - 1));
            int w = Math.Max(1, Math.Min(cropRect.Width, src.Width - x));
            int h = Math.Max(1, Math.Min(cropRect.Height, src.Height - y));

            var safeRect = new Rectangle(x, y, w, h);
            return src.Clone(safeRect, src.PixelFormat);
        }

        public Bitmap CaptureScreenRaw(string serial)
        {
            string targetArg = string.IsNullOrEmpty(serial) ? "" : "-s " + serial + " ";
            var psi = new ProcessStartInfo
            {
                FileName = AdbPath,
                Arguments = targetArg + "exec-out screencap -p",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using (var proc = Process.Start(psi))
            {
                using (var ms = new MemoryStream())
                {
                    byte[] buffer = new byte[65536];
                    int read;
                    Stream baseStream = proc.StandardOutput.BaseStream;
                    while ((read = baseStream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        ms.Write(buffer, 0, read);
                    }
                    proc.WaitForExit(7000);

                    if (ms.Length > 0)
                    {
                        ms.Position = 0;
                        using (var img = Image.FromStream(ms))
                        {
                            return new Bitmap(img);
                        }
                    }
                }
            }

            return null;
        }

        public Bitmap CaptureScreenWithCrop(string serial, CropMode mode, out Rectangle cropRect)
        {
            cropRect = Rectangle.Empty;
            Bitmap fullBmp = CaptureScreenRaw(serial);
            if (fullBmp == null) return null;

            if (mode == CropMode.FullDisplay)
            {
                cropRect = new Rectangle(0, 0, fullBmp.Width, fullBmp.Height);
                return fullBmp;
            }

            Rectangle targetRect = Rectangle.Empty;

            if (mode == CropMode.AutoWsaWindow)
            {
                Rectangle? wsaBounds = GetActiveWindowBounds(serial);
                if (wsaBounds.HasValue && wsaBounds.Value.Width > 50 && wsaBounds.Value.Height > 50)
                {
                    targetRect = wsaBounds.Value;
                }
                else
                {
                    // Fall back to pixel trimming
                    targetRect = DetectContentBounds(fullBmp);
                }
            }
            else if (mode == CropMode.TrimBlackBorders)
            {
                targetRect = DetectContentBounds(fullBmp);
            }

            if (!targetRect.IsEmpty &&
                (targetRect.Width < fullBmp.Width - 10 || targetRect.Height < fullBmp.Height - 10))
            {
                try
                {
                    Bitmap cropped = CropBitmap(fullBmp, targetRect);
                    cropRect = targetRect;
                    fullBmp.Dispose();
                    return cropped;
                }
                catch
                {
                    cropRect = new Rectangle(0, 0, fullBmp.Width, fullBmp.Height);
                    return fullBmp;
                }
            }

            cropRect = new Rectangle(0, 0, fullBmp.Width, fullBmp.Height);
            return fullBmp;
        }

        private readonly object _mtLock = new object();
        private readonly Queue<string> _mtCmdQueue = new Queue<string>();
        private readonly Dictionary<int, string> _mtPendingMoves = new Dictionary<int, string>();
        private string _mtSerial = null;
        private string _mtPushedSerial = null;
        private Thread _mtThread = null;
        private Process _mtProc = null;
        private bool _mtReady = false;

        public void WarmUpTouchServer(string serial)
        {
            if (string.IsNullOrEmpty(serial)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (_mtLock)
                {
                    if (_mtSerial != serial)
                    {
                        _mtCmdQueue.Clear();
                        _mtPendingMoves.Clear();
                        _mtSerial = serial;
                        CloseMultiTouchLocked();
                    }
                    EnsureMultiTouchThreadLocked();
                    Monitor.PulseAll(_mtLock);
                }
            });
        }

        private void EnqueueMultiTouch(string serial, int slot, string cmd, bool isMove)
        {
            if (string.IsNullOrEmpty(serial)) return;
            lock (_mtLock)
            {
                if (_mtSerial != serial)
                {
                    _mtCmdQueue.Clear();
                    _mtPendingMoves.Clear();
                    _mtSerial = serial;
                    CloseMultiTouchLocked();
                }

                if (isMove)
                {
                    _mtPendingMoves[slot] = cmd;
                }
                else
                {
                    // Flush any pending move for this slot before down/up
                    string pending;
                    if (_mtPendingMoves.TryGetValue(slot, out pending))
                    {
                        _mtPendingMoves.Remove(slot);
                        // Only flush move if not immediately releasing
                        if (!cmd.StartsWith("u ")) _mtCmdQueue.Enqueue(pending);
                    }
                    _mtCmdQueue.Enqueue(cmd);
                }

                EnsureMultiTouchThreadLocked();
                Monitor.PulseAll(_mtLock);
            }
        }

        private void EnsureMultiTouchThreadLocked()
        {
            if (_mtThread == null || !_mtThread.IsAlive)
            {
                _mtThread = new Thread(MultiTouchWorker);
                _mtThread.IsBackground = true;
                _mtThread.Start();
            }
        }

        private void CloseMultiTouchLocked()
        {
            _mtReady = false;
            if (_mtProc != null)
            {
                try
                {
                    if (!_mtProc.HasExited)
                    {
                        try { _mtProc.StandardInput.WriteLine("c"); _mtProc.StandardInput.WriteLine("exit"); _mtProc.StandardInput.Flush(); } catch { }
                        if (!_mtProc.WaitForExit(300)) _mtProc.Kill();
                    }
                    _mtProc.Dispose();
                }
                catch { }
                _mtProc = null;
            }
        }

        private bool StartTouchServerLocked(string serial)
        {
            CloseMultiTouchLocked();
            try
            {
                if (_mtPushedSerial != serial)
                {
                    string localDex = Path.Combine(Path.GetTempPath(), "wsa_touch.dex");
                    File.WriteAllBytes(localDex, TouchServerDex.GetBytes());

                    var pushPsi = new ProcessStartInfo
                    {
                        FileName = AdbPath,
                        Arguments = string.Format("-s {0} push \"{1}\" /data/local/tmp/wsa_touch.dex", serial, localDex),
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (var pushProc = Process.Start(pushPsi))
                    {
                        pushProc.WaitForExit(5000);
                        if (pushProc.ExitCode == 0) _mtPushedSerial = serial;
                    }
                }

                var psi = new ProcessStartInfo
                {
                    FileName = AdbPath,
                    Arguments = string.Format("-s {0} shell CLASSPATH=/data/local/tmp/wsa_touch.dex app_process /system/bin TouchServer", serial),
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                _mtProc = Process.Start(psi);

                // Wait briefly for READY line
                string readyLine = null;
                var readThread = new Thread((ThreadStart)delegate
                {
                    try { readyLine = _mtProc.StandardOutput.ReadLine(); } catch { }
                });
                readThread.IsBackground = true;
                readThread.Start();
                readThread.Join(3000);

                if (readyLine != null && readyLine.Trim() == "READY" && !_mtProc.HasExited)
                {
                    _mtReady = true;
                    return true;
                }
            }
            catch { }

            CloseMultiTouchLocked();
            return false;
        }

        private void MultiTouchWorker()
        {
            while (true)
            {
                string cmd = null;
                string serial = null;

                lock (_mtLock)
                {
                    serial = _mtSerial;
                    // Ensure server warms up immediately if serial is set and proc isn't started yet
                    if (!string.IsNullOrEmpty(serial) && (_mtProc == null || _mtProc.HasExited))
                    {
                        // Start outside? No, keep startup quick or do under a separate check
                    }

                    while (_mtCmdQueue.Count == 0 && _mtPendingMoves.Count == 0)
                    {
                        if (!string.IsNullOrEmpty(_mtSerial) && (_mtProc == null || _mtProc.HasExited))
                        {
                            break;
                        }
                        Monitor.Wait(_mtLock, 5000);
                    }

                    serial = _mtSerial;
                    if (_mtCmdQueue.Count > 0)
                    {
                        cmd = _mtCmdQueue.Dequeue();
                    }
                    else if (_mtPendingMoves.Count > 0)
                    {
                        foreach (var kvp in _mtPendingMoves)
                        {
                            cmd = kvp.Value;
                            _mtPendingMoves.Remove(kvp.Key);
                            break;
                        }
                    }
                }

                if (string.IsNullOrEmpty(serial)) continue;

                try
                {
                    Process proc = null;
                    bool ready = false;
                    lock (_mtLock)
                    {
                        if (_mtProc == null || _mtProc.HasExited || _mtSerial != serial)
                        {
                            StartTouchServerLocked(serial);
                        }
                        proc = _mtProc;
                        ready = _mtReady;
                    }

                    if (string.IsNullOrEmpty(cmd)) continue;

                    if (ready && proc != null && !proc.HasExited)
                    {
                        proc.StandardInput.WriteLine(cmd);
                        proc.StandardInput.Flush();
                    }
                }
                catch
                {
                    lock (_mtLock)
                    {
                        CloseMultiTouchLocked();
                    }
                }
            }
        }

        public void SendPointerDown(string serial, int slot, int x, int y)
        {
            EnqueueMultiTouch(serial, slot, string.Format("d {0} {1} {2}", slot, x, y), false);
        }

        public void SendPointerMove(string serial, int slot, int x, int y)
        {
            EnqueueMultiTouch(serial, slot, string.Format("m {0} {1} {2}", slot, x, y), true);
        }

        public void SendPointerUp(string serial, int slot)
        {
            EnqueueMultiTouch(serial, slot, string.Format("u {0}", slot), false);
        }

        public void ClearAllPointers(string serial)
        {
            EnqueueMultiTouch(serial, 0, "c", false);
        }

        public void SendShellCommandAsync(string serial, string shellCommand)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string targetArg = string.IsNullOrEmpty(serial) ? "" : "-s " + serial + " ";
                    var psi = new ProcessStartInfo
                    {
                        FileName = AdbPath,
                        Arguments = targetArg + "shell " + shellCommand,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (var proc = Process.Start(psi))
                    {
                        proc.WaitForExit(3000);
                    }
                }
                catch { }
            });
        }

        public void SendTouchDown(string serial, int x, int y)
        {
            SendPointerDown(serial, 0, x, y);
        }

        public void SendTouchMove(string serial, int x, int y)
        {
            SendPointerMove(serial, 0, x, y);
        }

        public void SendTouchUp(string serial, int x, int y)
        {
            SendPointerUp(serial, 0);
        }

        public void SendTap(string serial, int x, int y)
        {
            SendShellCommandAsync(serial, string.Format("input tap {0} {1}", x, y));
        }

        public void SendSwipe(string serial, int x1, int y1, int x2, int y2, int durationMs = 150)
        {
            SendShellCommandAsync(serial, string.Format("input swipe {0} {1} {2} {3} {4}", x1, y1, x2, y2, durationMs));
        }

        public void SendKeyEvent(string serial, int keyCode)
        {
            SendShellCommandAsync(serial, string.Format("input keyevent {0}", keyCode));
        }

        public void SendText(string serial, string text)
        {
            string escaped = text.Replace(" ", "%s").Replace("&", "\\&").Replace("<", "\\<").Replace(">", "\\>");
            SendShellCommandAsync(serial, string.Format("input text \"{0}\"", escaped));
        }

        public void Shutdown()
        {
            lock (_mtLock)
            {
                CloseMultiTouchLocked();
            }
        }
    }
}
