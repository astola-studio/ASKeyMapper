using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ASKeyMapper
{
    public class KeyMapCanvas : Control
    {
        private Image _image;
        private KeyProfile _profile;
        private KeyBindItem _selectedItem;
        private bool _isDraggingNode = false;
        private bool _isDraggingEndNode = false;
        private Point _dragOffset;

        public Image CurrentImage
        {
            get { return _image; }
            set
            {
                _image = value;
                Invalidate();
            }
        }

        public KeyProfile Profile
        {
            get { return _profile; }
            set
            {
                _profile = value;
                _selectedItem = null;
                Invalidate();
            }
        }

        public KeyBindItem SelectedItem
        {
            get { return _selectedItem; }
            set
            {
                _selectedItem = value;
                Invalidate();
                if (OnSelectionChanged != null) OnSelectionChanged(_selectedItem);
            }
        }

        public KeyBindType? PendingAddType { get; set; }
        public bool IsPlayMode { get; set; }

        public event Action<KeyBindItem> OnSelectionChanged;
        public event Action<KeyBindItem> OnKeyBindAdded;
        public event Action<KeyBindItem> OnKeyBindModified;

        public KeyMapCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);

            BackColor = Color.FromArgb(18, 18, 24);
            Cursor = Cursors.Default;
            _profile = new KeyProfile();
            this.TabStop = true;
        }

        public Rectangle GetImageDestRect()
        {
            if (_image == null || Width <= 0 || Height <= 0)
                return Rectangle.Empty;

            float scale = Math.Min((float)Width / _image.Width, (float)Height / _image.Height);
            int drawW = Math.Max(1, (int)(_image.Width * scale));
            int drawH = Math.Max(1, (int)(_image.Height * scale));
            int offsetX = (Width - drawW) / 2;
            int offsetY = (Height - drawH) / 2;

            return new Rectangle(offsetX, offsetY, drawW, drawH);
        }

        public Point ImageToClient(Point imgPt)
        {
            if (_image == null) return Point.Empty;
            Rectangle rect = GetImageDestRect();
            if (rect.IsEmpty) return Point.Empty;

            float scale = (float)rect.Width / _image.Width;
            int cx = rect.X + (int)(imgPt.X * scale);
            int cy = rect.Y + (int)(imgPt.Y * scale);
            return new Point(cx, cy);
        }

        public Point ClientToImage(Point clientPt)
        {
            if (_image == null) return Point.Empty;
            Rectangle rect = GetImageDestRect();
            if (rect.IsEmpty) return Point.Empty;

            float scale = (float)rect.Width / _image.Width;
            int ix = (int)((clientPt.X - rect.X) / scale);
            int iy = (int)((clientPt.Y - rect.Y) / scale);

            ix = Math.Max(0, Math.Min(_image.Width - 1, ix));
            iy = Math.Max(0, Math.Min(_image.Height - 1, iy));
            return new Point(ix, iy);
        }

        public Point GetItemClientPosition(KeyBindItem item)
        {
            int imgW = _image != null ? _image.Width : 1280;
            int imgH = _image != null ? _image.Height : 720;
            Point imgPt = item.GetPixelPosition(imgW, imgH);
            return ImageToClient(imgPt);
        }

        public Point GetItemEndClientPosition(KeyBindItem item)
        {
            int imgW = _image != null ? _image.Width : 1280;
            int imgH = _image != null ? _image.Height : 720;
            Point imgPt = item.GetPixelEndPosition(imgW, imgH);
            return ImageToClient(imgPt);
        }

        private KeyBindItem HitTest(Point clientPt, out bool isEndNode)
        {
            isEndNode = false;
            if (_profile == null || _image == null) return null;

            int nodeRadius = 24;

            for (int i = _profile.Items.Count - 1; i >= 0; i--)
            {
                var item = _profile.Items[i];
                Point nodePt = GetItemClientPosition(item);
                int distSq = (clientPt.X - nodePt.X) * (clientPt.X - nodePt.X) +
                             (clientPt.Y - nodePt.Y) * (clientPt.Y - nodePt.Y);

                int hitR = item.Type == KeyBindType.DPad ? Math.Max(36, GetDPadClientRadius(item)) : nodeRadius;
                if (distSq <= hitR * hitR)
                {
                    isEndNode = false;
                    return item;
                }

                if (item.Type == KeyBindType.Swipe)
                {
                    Point endPt = GetItemEndClientPosition(item);
                    int endDistSq = (clientPt.X - endPt.X) * (clientPt.X - endPt.X) +
                                    (clientPt.Y - endPt.Y) * (clientPt.Y - endPt.Y);

                    if (endDistSq <= nodeRadius * nodeRadius)
                    {
                        isEndNode = true;
                        return item;
                    }
                }
            }

            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();

            if (IsPlayMode) return;

            if (e.Button == MouseButtons.Left)
            {
                if (PendingAddType.HasValue)
                {
                    int imgW = _image != null ? _image.Width : 1280;
                    int imgH = _image != null ? _image.Height : 720;
                    Point imgPt = ClientToImage(e.Location);

                    var newItem = new KeyBindItem
                    {
                        Type = PendingAddType.Value
                    };
                    newItem.SetFromPixelPosition(imgPt.X, imgPt.Y, imgW, imgH);
                    newItem.SetEndFromPixelPosition(Math.Min(imgW, imgPt.X + 100), imgPt.Y, imgW, imgH);

                    switch (PendingAddType.Value)
                    {
                        case KeyBindType.Click:
                            newItem.TriggerKey = Keys.Space;
                            newItem.Name = "Tap";
                            break;
                        case KeyBindType.LongClick:
                            newItem.TriggerKey = Keys.F;
                            newItem.DurationMs = 800;
                            newItem.Name = "Hold Key";
                            break;
                        case KeyBindType.Swipe:
                            newItem.TriggerKey = Keys.G;
                            newItem.DurationMs = 200;
                            newItem.Name = "Swipe";
                            break;
                        case KeyBindType.MouseLock:
                            newItem.MouseLockToggleKey = Keys.F1;
                            newItem.Sensitivity = 1.0f;
                            newItem.Name = "Mouse Look";
                            break;
                        case KeyBindType.DPad:
                            newItem.UpKey = Keys.W;
                            newItem.DownKey = Keys.S;
                            newItem.LeftKey = Keys.A;
                            newItem.RightKey = Keys.D;
                            newItem.DPadRadiusRel = 0.11f;
                            newItem.Name = "Move Pad";
                            break;
                    }

                    _profile.Items.Add(newItem);
                    PendingAddType = null;
                    Cursor = Cursors.Default;

                    if (OnKeyBindAdded != null) OnKeyBindAdded(newItem);
                    SelectedItem = newItem;
                    Invalidate();
                    return;
                }

                bool isEnd;
                KeyBindItem hit = HitTest(e.Location, out isEnd);
                if (hit != null)
                {
                    SelectedItem = hit;
                    _isDraggingNode = !isEnd;
                    _isDraggingEndNode = isEnd;

                    Point nodeClient = isEnd ? GetItemEndClientPosition(hit) : GetItemClientPosition(hit);
                    _dragOffset = new Point(e.Location.X - nodeClient.X, e.Location.Y - nodeClient.Y);
                    Invalidate();
                }
                else
                {
                    SelectedItem = null;
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (IsPlayMode) return;

            if ((_isDraggingNode || _isDraggingEndNode) && _selectedItem != null && e.Button == MouseButtons.Left && _image != null)
            {
                Point targetClient = new Point(e.Location.X - _dragOffset.X, e.Location.Y - _dragOffset.Y);
                Point imgPt = ClientToImage(targetClient);

                if (_isDraggingEndNode)
                {
                    _selectedItem.SetEndFromPixelPosition(imgPt.X, imgPt.Y, _image.Width, _image.Height);
                }
                else
                {
                    _selectedItem.SetFromPixelPosition(imgPt.X, imgPt.Y, _image.Width, _image.Height);
                }

                if (OnKeyBindModified != null) OnKeyBindModified(_selectedItem);
                Invalidate();
            }
            else
            {
                if (PendingAddType.HasValue)
                {
                    Cursor = Cursors.Cross;
                }
                else
                {
                    bool isEnd;
                    Cursor = HitTest(e.Location, out isEnd) != null ? Cursors.Hand : Cursors.Default;
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _isDraggingNode = false;
            _isDraggingEndNode = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            if (_image != null)
            {
                Rectangle destRect = GetImageDestRect();
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.DrawImage(_image, destRect);

                using (var pen = new Pen(Color.FromArgb(50, 50, 70), 1))
                {
                    g.DrawRectangle(pen, destRect);
                }
            }
            else
            {
                using (var brush = new SolidBrush(Color.FromArgb(140, 140, 160)))
                using (var font = new Font("Segoe UI", 12f))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("No game screen loaded yet.\nClick 'Refresh Screen' above to capture your game.", font, brush, ClientRectangle, sf);
                }
            }

            // Draw all keybind nodes
            if (_profile != null && _image != null)
            {
                foreach (var item in _profile.Items)
                {
                    DrawKeyBindNode(g, item, item == _selectedItem);
                }
            }

            if (PendingAddType.HasValue)
            {
                using (var bgBrush = new SolidBrush(Color.FromArgb(200, 20, 20, 30)))
                using (var textBrush = new SolidBrush(Color.FromArgb(120, 220, 255)))
                using (var borderPen = new Pen(Color.DeepSkyBlue, 1.5f))
                using (var font = new Font("Segoe UI", 10.5f, FontStyle.Bold))
                {
                    Rectangle banner = new Rectangle(Width / 2 - 180, 15, 360, 34);
                    g.FillRectangle(bgBrush, banner);
                    g.DrawRectangle(borderPen, banner);

                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("Click on your game screen to place control", font, textBrush, banner, sf);
                }
            }
        }

        private void DrawKeyBindNode(Graphics g, KeyBindItem item, bool isSelected)
        {
            Point pt = GetItemClientPosition(item);
            if (item.Type == KeyBindType.DPad)
            {
                DrawDPadNode(g, item, pt, isSelected);
                return;
            }

            int r = 24;

            Color baseColor;

            switch (item.Type)
            {
                case KeyBindType.Click:
                    baseColor = Color.FromArgb(14, 116, 212); // Blue
                    break;
                case KeyBindType.LongClick:
                    baseColor = Color.FromArgb(168, 85, 247); // Purple
                    break;
                case KeyBindType.Swipe:
                    baseColor = Color.FromArgb(249, 115, 22); // Orange
                    break;
                case KeyBindType.MouseLock:
                    baseColor = Color.FromArgb(16, 185, 129); // Emerald
                    break;
                default:
                    baseColor = Color.FromArgb(100, 100, 120);
                    break;
            }

            // If Swipe, draw arrow line to end node
            if (item.Type == KeyBindType.Swipe)
            {
                Point endPt = GetItemEndClientPosition(item);
                using (var linePen = new Pen(baseColor, 3f))
                {
                    linePen.DashStyle = DashStyle.Dash;
                    linePen.CustomEndCap = new AdjustableArrowCap(6, 6, true);
                    g.DrawLine(linePen, pt, endPt);
                }

                int endR = 14;
                using (var endBrush = new SolidBrush(Color.FromArgb(220, baseColor)))
                using (var endPen = new Pen(Color.White, 2f))
                {
                    g.FillEllipse(endBrush, endPt.X - endR, endPt.Y - endR, endR * 2, endR * 2);
                    g.DrawEllipse(endPen, endPt.X - endR, endPt.Y - endR, endR * 2, endR * 2);
                }
            }

            // Selection glow halo
            if (isSelected)
            {
                using (var haloPen = new Pen(Color.Yellow, 3f))
                {
                    haloPen.DashStyle = DashStyle.Dot;
                    g.DrawEllipse(haloPen, pt.X - r - 5, pt.Y - r - 5, (r + 5) * 2, (r + 5) * 2);
                }
            }

            // Node Circle
            using (var fillBrush = new SolidBrush(Color.FromArgb(210, baseColor)))
            using (var borderPen = new Pen(isSelected ? Color.Yellow : Color.White, 2f))
            {
                g.FillEllipse(fillBrush, pt.X - r, pt.Y - r, r * 2, r * 2);
                g.DrawEllipse(borderPen, pt.X - r, pt.Y - r, r * 2, r * 2);
            }

            // Trigger Key Label Badge
            string keyText = item.Type == KeyBindType.MouseLock ? item.MouseLockToggleKey.ToString() : item.TriggerKey.ToString();
            using (var font = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var textBrush = new SolidBrush(Color.White))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(keyText, font, textBrush, new Rectangle(pt.X - r, pt.Y - r + 2, r * 2, r * 2), sf);
            }

            // Subtitle pill below the node
            string subText;
            switch (item.Type)
            {
                case KeyBindType.Click: subText = "Tap"; break;
                case KeyBindType.LongClick: subText = string.Format("Hold {0}ms", item.DurationMs); break;
                case KeyBindType.Swipe: subText = "Swipe"; break;
                case KeyBindType.MouseLock: subText = "Mouse Look"; break;
                default: subText = item.Type.ToString(); break;
            }
            using (var subFont = new Font("Segoe UI", 7.5f, FontStyle.Regular))
            using (var pillBg = new SolidBrush(Color.FromArgb(220, 20, 20, 28)))
            using (var pillText = new SolidBrush(Color.LightGray))
            using (var pillBorder = new Pen(Color.FromArgb(70, 70, 95), 1))
            {
                SizeF size = g.MeasureString(subText, subFont);
                int pillW = (int)size.Width + 8;
                int pillH = (int)size.Height + 2;
                Rectangle pillRect = new Rectangle(pt.X - pillW / 2, pt.Y + r + 2, pillW, pillH);

                g.FillRectangle(pillBg, pillRect);
                g.DrawRectangle(pillBorder, pillRect);
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(subText, subFont, pillText, pillRect, sf);
            }
        }

        private int GetDPadClientRadius(KeyBindItem item)
        {
            Rectangle rect = GetImageDestRect();
            int baseDim = rect.IsEmpty ? 500 : Math.Min(rect.Width, rect.Height);
            return Math.Max(32, (int)(item.DPadRadiusRel * baseDim));
        }

        private void DrawDPadNode(Graphics g, KeyBindItem item, Point pt, bool isSelected)
        {
            int r = GetDPadClientRadius(item);
            Color baseColor = Color.FromArgb(20, 184, 166); // Teal

            if (isSelected)
            {
                using (var haloPen = new Pen(Color.Yellow, 3f))
                {
                    haloPen.DashStyle = DashStyle.Dot;
                    g.DrawEllipse(haloPen, pt.X - r - 6, pt.Y - r - 6, (r + 6) * 2, (r + 6) * 2);
                }
            }

            using (var fillBrush = new SolidBrush(Color.FromArgb(95, baseColor)))
            using (var borderPen = new Pen(isSelected ? Color.Yellow : Color.FromArgb(220, baseColor), 2.5f))
            {
                g.FillEllipse(fillBrush, pt.X - r, pt.Y - r, r * 2, r * 2);
                g.DrawEllipse(borderPen, pt.X - r, pt.Y - r, r * 2, r * 2);
            }

            // Inner stick circle
            int innerR = Math.Max(12, r / 4);
            using (var centerBrush = new SolidBrush(Color.FromArgb(200, baseColor)))
            using (var centerPen = new Pen(Color.White, 1.5f))
            {
                g.FillEllipse(centerBrush, pt.X - innerR, pt.Y - innerR, innerR * 2, innerR * 2);
                g.DrawEllipse(centerPen, pt.X - innerR, pt.Y - innerR, innerR * 2, innerR * 2);
            }

            // W / A / S / D Labels
            int labelOff = (int)(r * 0.65f);
            using (var font = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (var textBrush = new SolidBrush(Color.White))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(item.UpKey.ToString(), font, textBrush, pt.X, pt.Y - labelOff, sf);
                g.DrawString(item.DownKey.ToString(), font, textBrush, pt.X, pt.Y + labelOff, sf);
                g.DrawString(item.LeftKey.ToString(), font, textBrush, pt.X - labelOff, pt.Y, sf);
                g.DrawString(item.RightKey.ToString(), font, textBrush, pt.X + labelOff, pt.Y, sf);
            }
        }
    }
}
