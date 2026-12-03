using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ASKeyMapper
{
    public enum KeyBindType
    {
        Click,       // Tap on key down, release on key up
        LongClick,   // Hold at coordinate for specified duration
        Swipe,       // Swipe from Point A to Point B
        MouseLock,   // Lock mouse, hold touch, and move with mouse
        DPad         // 8-direction WASD virtual joystick
    }

    public class KeyBindItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public KeyBindType Type { get; set; }
        public Keys TriggerKey { get; set; }

        // Normalized relative coordinates (0.0f to 1.0f of app window bounds)
        public float RelX { get; set; }
        public float RelY { get; set; }
        public float EndRelX { get; set; }
        public float EndRelY { get; set; }

        public int DurationMs { get; set; }
        public float Sensitivity { get; set; }
        public Keys MouseLockToggleKey { get; set; }

        // D-Pad (WASD) settings
        public Keys UpKey { get; set; }
        public Keys DownKey { get; set; }
        public Keys LeftKey { get; set; }
        public Keys RightKey { get; set; }
        public float DPadRadiusRel { get; set; }

        public KeyBindItem()
        {
            Id = Guid.NewGuid().ToString("N").Substring(0, 8);
            Type = KeyBindType.Click;
            TriggerKey = Keys.Space;
            RelX = 0.5f;
            RelY = 0.5f;
            EndRelX = 0.6f;
            EndRelY = 0.5f;
            DurationMs = 800;
            Sensitivity = 1.0f;
            MouseLockToggleKey = Keys.F1;
            UpKey = Keys.W;
            DownKey = Keys.S;
            LeftKey = Keys.A;
            RightKey = Keys.D;
            DPadRadiusRel = 0.10f;
            Name = "KeyBind";
        }

        // Helper to get pixel coordinates for a specific window/canvas size
        public Point GetPixelPosition(int windowWidth, int windowHeight)
        {
            int w = Math.Max(1, windowWidth);
            int h = Math.Max(1, windowHeight);
            int x = (int)Math.Round(RelX * w);
            int y = (int)Math.Round(RelY * h);
            return new Point(Math.Max(0, Math.Min(w - 1, x)), Math.Max(0, Math.Min(h - 1, y)));
        }

        public Point GetPixelEndPosition(int windowWidth, int windowHeight)
        {
            int w = Math.Max(1, windowWidth);
            int h = Math.Max(1, windowHeight);
            int x = (int)Math.Round(EndRelX * w);
            int y = (int)Math.Round(EndRelY * h);
            return new Point(Math.Max(0, Math.Min(w - 1, x)), Math.Max(0, Math.Min(h - 1, y)));
        }

        public void SetFromPixelPosition(int x, int y, int windowWidth, int windowHeight)
        {
            int w = Math.Max(1, windowWidth);
            int h = Math.Max(1, windowHeight);
            RelX = Math.Max(0f, Math.Min(1f, (float)x / w));
            RelY = Math.Max(0f, Math.Min(1f, (float)y / h));
        }

        public void SetEndFromPixelPosition(int x, int y, int windowWidth, int windowHeight)
        {
            int w = Math.Max(1, windowWidth);
            int h = Math.Max(1, windowHeight);
            EndRelX = Math.Max(0f, Math.Min(1f, (float)x / w));
            EndRelY = Math.Max(0f, Math.Min(1f, (float)y / h));
        }

        public string GetDisplayString()
        {
            switch (Type)
            {
                case KeyBindType.Click:
                    return string.Format("[{0}] Tap", TriggerKey);
                case KeyBindType.LongClick:
                    return string.Format("[{0}] Hold ({1}ms)", TriggerKey, DurationMs);
                case KeyBindType.Swipe:
                    return string.Format("[{0}] Swipe ({1}ms)", TriggerKey, DurationMs);
                case KeyBindType.MouseLock:
                    return string.Format("[{0}] Mouse Look (x{1:0.0})", MouseLockToggleKey, Sensitivity);
                case KeyBindType.DPad:
                    return string.Format("[{0}/{1}/{2}/{3}] Move", UpKey, LeftKey, DownKey, RightKey);
                default:
                    return TriggerKey.ToString();
            }
        }
    }

    public class KeyProfile
    {
        public string Name { get; set; }
        public string ScreenshotFile { get; set; }
        public List<KeyBindItem> Items { get; set; }

        public KeyProfile()
        {
            Name = "Default";
            ScreenshotFile = "";
            Items = new List<KeyBindItem>();
        }

        public void SaveToFile(string filePath)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# ASKeyMapper Profile v3");
            sb.AppendLine("Name=" + (Name ?? "Default"));
            if (!string.IsNullOrEmpty(ScreenshotFile))
            {
                sb.AppendLine("Screenshot=" + ScreenshotFile);
            }
            var ci = CultureInfo.InvariantCulture;
            foreach (var item in Items)
            {
                // Format: item:Id|Name|Type|TriggerKey|RelX,RelY|EndRelX,EndRelY|DurationMs|Sensitivity|MouseLockToggleKey|Up,Down,Left,Right|DPadRadiusRel
                sb.AppendLine(string.Format(ci, "item:{0}|{1}|{2}|{3}|{4:F5},{5:F5}|{6:F5},{7:F5}|{8}|{9:F2}|{10}|{11},{12},{13},{14}|{15:F4}",
                    item.Id,
                    item.Name,
                    item.Type,
                    (int)item.TriggerKey,
                    item.RelX, item.RelY,
                    item.EndRelX, item.EndRelY,
                    item.DurationMs,
                    item.Sensitivity,
                    (int)item.MouseLockToggleKey,
                    (int)item.UpKey, (int)item.DownKey, (int)item.LeftKey, (int)item.RightKey,
                    item.DPadRadiusRel));
            }
            File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
        }

        public static KeyProfile LoadFromFile(string filePath)
        {
            var profile = new KeyProfile();
            if (!File.Exists(filePath)) return profile;

            profile.Name = Path.GetFileNameWithoutExtension(filePath);
            string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
            var ci = CultureInfo.InvariantCulture;

            foreach (var rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.StartsWith("Name="))
                {
                    profile.Name = line.Substring("Name=".Length).Trim();
                }
                else if (line.StartsWith("Screenshot="))
                {
                    profile.ScreenshotFile = line.Substring("Screenshot=".Length).Trim();
                }
                else if (line.StartsWith("item:"))
                {
                    string data = line.Substring("item:".Length);
                    string[] parts = data.Split('|');
                    if (parts.Length >= 9)
                    {
                        try
                        {
                            var item = new KeyBindItem
                            {
                                Id = parts[0],
                                Name = parts[1],
                                Type = (KeyBindType)Enum.Parse(typeof(KeyBindType), parts[2]),
                                TriggerKey = (Keys)int.Parse(parts[3])
                            };

                            string[] pos = parts[4].Split(',');
                            float rx = float.Parse(pos[0], ci);
                            float ry = float.Parse(pos[1], ci);
                            if (rx > 1f) rx /= 1280f;
                            if (ry > 1f) ry /= 720f;
                            item.RelX = Math.Max(0f, Math.Min(1f, rx));
                            item.RelY = Math.Max(0f, Math.Min(1f, ry));

                            string[] endPos = parts[5].Split(',');
                            float erx = float.Parse(endPos[0], ci);
                            float ery = float.Parse(endPos[1], ci);
                            if (erx > 1f) erx /= 1280f;
                            if (ery > 1f) ery /= 720f;
                            item.EndRelX = Math.Max(0f, Math.Min(1f, erx));
                            item.EndRelY = Math.Max(0f, Math.Min(1f, ery));

                            item.DurationMs = int.Parse(parts[6]);
                            item.Sensitivity = float.Parse(parts[7], ci);
                            item.MouseLockToggleKey = (Keys)int.Parse(parts[8]);

                            if (parts.Length >= 11)
                            {
                                string[] dpadKeys = parts[9].Split(',');
                                if (dpadKeys.Length == 4)
                                {
                                    item.UpKey = (Keys)int.Parse(dpadKeys[0]);
                                    item.DownKey = (Keys)int.Parse(dpadKeys[1]);
                                    item.LeftKey = (Keys)int.Parse(dpadKeys[2]);
                                    item.RightKey = (Keys)int.Parse(dpadKeys[3]);
                                }
                                item.DPadRadiusRel = float.Parse(parts[10], ci);
                            }

                            profile.Items.Add(item);
                        }
                        catch { }
                    }
                }
            }
            return profile;
        }

        public string ResolveScreenshotPath(string mapFilePath)
        {
            string dir = Path.GetDirectoryName(mapFilePath);
            if (!string.IsNullOrEmpty(ScreenshotFile))
            {
                string explicitPath = Path.Combine(dir, ScreenshotFile);
                if (File.Exists(explicitPath)) return explicitPath;
            }
            string fallback = Path.ChangeExtension(mapFilePath, ".png");
            return File.Exists(fallback) ? fallback : null;
        }

        public static Bitmap LoadBitmapUnlocked(string imagePath)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) return null;
            byte[] bytes = File.ReadAllBytes(imagePath);
            using (var ms = new MemoryStream(bytes))
            using (var img = Image.FromStream(ms))
            {
                return new Bitmap(img);
            }
        }
    }
}
