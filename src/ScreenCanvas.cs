using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ASKeyMapper
{
    public class ScreenCanvas : Control
    {
        private Image _image;
        private Point? _lastTouchClientPoint;
        private Point? _lastTouchDevicePoint;
        private bool _isMouseDown;
        private Point _mouseDownDevicePoint;
        private Point _lastMoveDevicePoint;
        private DateTime _mouseDownTime;

        public Image CurrentImage
        {
            get { return _image; }
            set
            {
                _image = value;
                Invalidate();
            }
        }

        public Point CropOffset { get; set; }
        public Rectangle CropRect { get; set; }

        public string TargetSerial { get; set; }
        public bool UseMotionEvents { get; set; }

        public event Action<int, int, int, int> OnDeviceHover; // devX, devY, localX, localY
        public event Action<string> OnTouchEventLog;

        public ScreenCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);

            BackColor = Color.FromArgb(20, 20, 28);
            Cursor = Cursors.Cross;
            UseMotionEvents = true;
            CropOffset = Point.Empty;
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

        public bool ClientToDevice(Point clientPoint, out Point devicePoint, out Point localPoint)
        {
            devicePoint = Point.Empty;
            localPoint = Point.Empty;
            if (_image == null) return false;

            Rectangle rect = GetImageDestRect();
            if (rect.IsEmpty || !rect.Contains(clientPoint))
                return false;

            float scale = (float)rect.Width / _image.Width;
            int localX = (int)((clientPoint.X - rect.X) / scale);
            int localY = (int)((clientPoint.Y - rect.Y) / scale);

            localX = Math.Max(0, Math.Min(_image.Width - 1, localX));
            localY = Math.Max(0, Math.Min(_image.Height - 1, localY));

            localPoint = new Point(localX, localY);
            // Translate local cropped image coordinate to full Android device coordinate!
            devicePoint = new Point(CropOffset.X + localX, CropOffset.Y + localY);
            return true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();

            if (e.Button != MouseButtons.Left) return;

            Point devPt, localPt;
            if (ClientToDevice(e.Location, out devPt, out localPt))
            {
                _isMouseDown = true;
                _mouseDownDevicePoint = devPt;
                _lastMoveDevicePoint = devPt;
                _lastTouchClientPoint = e.Location;
                _lastTouchDevicePoint = devPt;
                _mouseDownTime = DateTime.UtcNow;

                if (!string.IsNullOrEmpty(TargetSerial))
                {
                    if (UseMotionEvents)
                    {
                        AdbService.Instance.SendTouchDown(TargetSerial, devPt.X, devPt.Y);
                        if (OnTouchEventLog != null)
                        {
                            string offsetInfo = (CropOffset.X > 0 || CropOffset.Y > 0)
                                ? string.Format(" (Local: {0},{1} + Offset: {2},{3})", localPt.X, localPt.Y, CropOffset.X, CropOffset.Y)
                                : "";
                            OnTouchEventLog(string.Format("Touch DOWN -> WSA: ({0}, {1}){2}", devPt.X, devPt.Y, offsetInfo));
                        }
                    }
                }

                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            Point devPt, localPt;
            if (ClientToDevice(e.Location, out devPt, out localPt))
            {
                if (OnDeviceHover != null)
                    OnDeviceHover(devPt.X, devPt.Y, localPt.X, localPt.Y);

                if (_isMouseDown && e.Button == MouseButtons.Left)
                {
                    int dx = Math.Abs(devPt.X - _lastMoveDevicePoint.X);
                    int dy = Math.Abs(devPt.Y - _lastMoveDevicePoint.Y);

                    if (dx > 4 || dy > 4)
                    {
                        _lastMoveDevicePoint = devPt;
                        _lastTouchClientPoint = e.Location;
                        _lastTouchDevicePoint = devPt;

                        if (!string.IsNullOrEmpty(TargetSerial) && UseMotionEvents)
                        {
                            AdbService.Instance.SendTouchMove(TargetSerial, devPt.X, devPt.Y);
                            if (OnTouchEventLog != null)
                                OnTouchEventLog(string.Format("Touch MOVE -> WSA: ({0}, {1})", devPt.X, devPt.Y));
                        }

                        Invalidate();
                    }
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (!_isMouseDown) return;
            _isMouseDown = false;

            Point devPt, localPt;
            if (!ClientToDevice(e.Location, out devPt, out localPt))
            {
                devPt = _lastMoveDevicePoint;
            }

            _lastTouchClientPoint = e.Location;
            _lastTouchDevicePoint = devPt;

            if (!string.IsNullOrEmpty(TargetSerial))
            {
                if (UseMotionEvents)
                {
                    AdbService.Instance.SendTouchUp(TargetSerial, devPt.X, devPt.Y);
                    if (OnTouchEventLog != null)
                        OnTouchEventLog(string.Format("Touch UP -> WSA: ({0}, {1})", devPt.X, devPt.Y));
                }
                else
                {
                    int distSq = (devPt.X - _mouseDownDevicePoint.X) * (devPt.X - _mouseDownDevicePoint.X) +
                                 (devPt.Y - _mouseDownDevicePoint.Y) * (devPt.Y - _mouseDownDevicePoint.Y);

                    if (distSq < 100)
                    {
                        AdbService.Instance.SendTap(TargetSerial, devPt.X, devPt.Y);
                        if (OnTouchEventLog != null)
                            OnTouchEventLog(string.Format("Tap -> WSA: ({0}, {1})", devPt.X, devPt.Y));
                    }
                    else
                    {
                        int duration = (int)(DateTime.UtcNow - _mouseDownTime).TotalMilliseconds;
                        duration = Math.Max(50, Math.Min(duration, 1000));
                        AdbService.Instance.SendSwipe(TargetSerial, _mouseDownDevicePoint.X, _mouseDownDevicePoint.Y, devPt.X, devPt.Y, duration);
                        if (OnTouchEventLog != null)
                            OnTouchEventLog(string.Format("Swipe -> WSA: ({0},{1}) -> ({2},{3}) [{4}ms]", _mouseDownDevicePoint.X, _mouseDownDevicePoint.Y, devPt.X, devPt.Y, duration));
                    }
                }
            }

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);

            if (_image == null)
            {
                using (var brush = new SolidBrush(Color.FromArgb(140, 140, 160)))
                using (var font = new Font("Segoe UI", 12f, FontStyle.Regular))
                {
                    string msg = "No screenshot captured yet.\nClick 'Take Screenshot' to capture the active WSA window.";
                    var sf = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center
                    };
                    g.DrawString(msg, font, brush, ClientRectangle, sf);
                }
                return;
            }

            Rectangle destRect = GetImageDestRect();
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(_image, destRect);

            // Subtle border around image
            using (var pen = new Pen(Color.FromArgb(70, 70, 95), 1))
            {
                g.DrawRectangle(pen, destRect);
            }

            // Draw last touch marker
            if (_lastTouchClientPoint.HasValue)
            {
                Point pt = _lastTouchClientPoint.Value;
                int r = 16;
                using (var fillBrush = new SolidBrush(Color.FromArgb(120, 0, 200, 255)))
                using (var pen = new Pen(Color.Cyan, 2f))
                {
                    g.FillEllipse(fillBrush, pt.X - r, pt.Y - r, r * 2, r * 2);
                    g.DrawEllipse(pen, pt.X - r, pt.Y - r, r * 2, r * 2);
                    g.DrawLine(pen, pt.X - r - 4, pt.Y, pt.X + r + 4, pt.Y);
                    g.DrawLine(pen, pt.X, pt.Y - r - 4, pt.X, pt.Y + r + 4);
                }
            }
        }
    }
}
