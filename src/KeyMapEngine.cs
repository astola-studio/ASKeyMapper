using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace ASKeyMapper
{
    public class KeyMapEngine
    {
        private const int MAX_POINTER_SLOTS = 16;

        private readonly HashSet<Keys> _pressedKeys = new HashSet<Keys>();
        private readonly object _boundsLock = new object();
        private readonly object _slotLock = new object();
        private readonly bool[] _usedSlots = new bool[MAX_POINTER_SLOTS];
        private readonly Dictionary<string, int> _activeItemSlots = new Dictionary<string, int>();

        private bool _isMouseLocked = false;
        private int _mouseLockSlot = -1;
        private int _isRefreshingBounds = 0;
        private Point _mouseLockAnchorDevice;
        private Point _currentTouchPos;
        private Point _lockCenterScreen;
        private Control _lockHostControl;
        private KeyBindItem _activeMouseLockItem;
        private System.Threading.Timer _boundsRefreshTimer;
        private Rectangle _activeWindowBounds = new Rectangle(0, 0, 1920, 1080);
        private CursorTrapOverlay _cursorOverlay;

        public bool IsRunning { get; set; }
        public string TargetSerial { get; set; }
        public Rectangle ActiveWindowBounds
        {
            get { lock (_boundsLock) { return _activeWindowBounds; } }
            set { lock (_boundsLock) { _activeWindowBounds = value; } }
        }
        public List<KeyBindItem> KeyBinds { get; set; }

        public bool IsMouseLocked
        {
            get { return _isMouseLocked; }
        }

        public event Action<string> OnLogEvent;
        public event Action<bool> OnMouseLockChanged;

        public KeyMapEngine()
        {
            KeyBinds = new List<KeyBindItem>();
            IsRunning = false;
            _cursorOverlay = new CursorTrapOverlay();
        }

        private int AllocateSlot()
        {
            lock (_slotLock)
            {
                for (int i = 0; i < MAX_POINTER_SLOTS; i++)
                {
                    if (!_usedSlots[i])
                    {
                        _usedSlots[i] = true;
                        return i;
                    }
                }
            }
            return -1;
        }

        private void ReleaseSlot(int slot)
        {
            if (slot < 0 || slot >= MAX_POINTER_SLOTS) return;
            lock (_slotLock)
            {
                _usedSlots[slot] = false;
            }
        }

        private void ClearAllSlots()
        {
            lock (_slotLock)
            {
                for (int i = 0; i < MAX_POINTER_SLOTS; i++) _usedSlots[i] = false;
                _activeItemSlots.Clear();
                _mouseLockSlot = -1;
            }
        }

        public void Start(Control hostControl, string serial, Rectangle initialWindowBounds)
        {
            _lockHostControl = hostControl;
            TargetSerial = serial;
            ActiveWindowBounds = initialWindowBounds.IsEmpty ? new Rectangle(0, 0, 1920, 1080) : initialWindowBounds;
            IsRunning = true;
            lock (_pressedKeys) { _pressedKeys.Clear(); }
            ClearAllSlots();

            // Warm up multi-touch TouchServer daemon on WSA so first press is instant
            AdbService.Instance.WarmUpTouchServer(serial);

            GlobalHook.OnKeyDown += ProcessKeyDown;
            GlobalHook.OnKeyUp += ProcessKeyUp;
            GlobalHook.OnMouseMove += ProcessGlobalMouseMove;
            GlobalHook.CaptureMouseButtons = false;
            GlobalHook.StartKeyboardHook();

            // Refresh window bounds every 500ms so moving/resizing WSA updates coordinates live
            _boundsRefreshTimer = new System.Threading.Timer(RefreshBoundsCallback, null, 500, 500);

            if (OnLogEvent != null)
            {
                OnLogEvent(GlobalHook.IsKeyboardHooked
                    ? "Controls are active! Switch to your game window to play."
                    : "Background keys could not start. Keep this window open or run as Administrator.");
            }
        }

        public void Stop()
        {
            if (_boundsRefreshTimer != null)
            {
                _boundsRefreshTimer.Dispose();
                _boundsRefreshTimer = null;
            }

            if (_isMouseLocked)
            {
                ExitMouseLock();
            }

            GlobalHook.CaptureMouseButtons = false;
            GlobalHook.StopAll();
            GlobalHook.OnKeyDown -= ProcessKeyDown;
            GlobalHook.OnKeyUp -= ProcessKeyUp;
            GlobalHook.OnMouseMove -= ProcessGlobalMouseMove;

            IsRunning = false;
            lock (_pressedKeys) { _pressedKeys.Clear(); }

            if (!string.IsNullOrEmpty(TargetSerial))
            {
                AdbService.Instance.ClearAllPointers(TargetSerial);
            }
            ClearAllSlots();

            if (OnLogEvent != null)
                OnLogEvent("Controls paused. You can now edit your layout.");
        }

        public void DisposeOverlay()
        {
            if (_cursorOverlay != null && !_cursorOverlay.IsDisposed)
            {
                _cursorOverlay.UnlockCursor();
                _cursorOverlay.Dispose();
                _cursorOverlay = null;
            }
        }

        private void RefreshBoundsCallback(object state)
        {
            if (!IsRunning || string.IsNullOrEmpty(TargetSerial)) return;
            if (Interlocked.CompareExchange(ref _isRefreshingBounds, 1, 0) != 0) return;

            try
            {
                Rectangle? bounds = AdbService.Instance.GetActiveWindowBounds(TargetSerial);
                if (bounds.HasValue && bounds.Value.Width > 50 && bounds.Value.Height > 50)
                {
                    ActiveWindowBounds = bounds.Value;
                }
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _isRefreshingBounds, 0);
            }
        }

        private Point RelToDevicePoint(float relX, float relY)
        {
            Rectangle bounds = ActiveWindowBounds;
            int bw = Math.Max(1, bounds.Width);
            int bh = Math.Max(1, bounds.Height);
            int x = bounds.X + (int)Math.Round(relX * bw);
            int y = bounds.Y + (int)Math.Round(relY * bh);
            return new Point(x, y);
        }

        public Point GetDevicePoint(KeyBindItem item)
        {
            return RelToDevicePoint(item.RelX, item.RelY);
        }

        public Point GetEndDevicePoint(KeyBindItem item)
        {
            return RelToDevicePoint(item.EndRelX, item.EndRelY);
        }

        private bool IsKeyBound(Keys key)
        {
            foreach (var item in KeyBinds)
            {
                if (item.Type == KeyBindType.MouseLock && item.MouseLockToggleKey == key) return true;
                if (item.Type == KeyBindType.DPad && (item.UpKey == key || item.DownKey == key || item.LeftKey == key || item.RightKey == key)) return true;
                if (item.Type != KeyBindType.MouseLock && item.Type != KeyBindType.DPad && item.TriggerKey == key) return true;
            }
            return false;
        }

        public void ProcessKeyDown(Keys key)
        {
            if (!IsRunning || string.IsNullOrEmpty(TargetSerial)) return;

            // Safety Escape hatch: if Mouse Lock is on and Escape isn't bound, Escape unlocks cursor
            if (_isMouseLocked && key == Keys.Escape && !IsKeyBound(Keys.Escape))
            {
                ExitMouseLock();
                return;
            }

            // Mouse Lock toggle check
            foreach (var item in KeyBinds)
            {
                if (item.Type == KeyBindType.MouseLock && item.MouseLockToggleKey == key)
                {
                    ToggleMouseLock(item);
                    return;
                }
            }

            // Ignore OS auto-repeat KeyDown if key is already held
            lock (_pressedKeys)
            {
                if (_pressedKeys.Contains(key)) return;
                _pressedKeys.Add(key);
            }

            foreach (var item in KeyBinds)
            {
                if (item.Type == KeyBindType.DPad)
                {
                    if (key == item.UpKey || key == item.DownKey || key == item.LeftKey || key == item.RightKey)
                    {
                        UpdateDPadState(item);
                    }
                }
                else if (item.Type != KeyBindType.MouseLock && item.TriggerKey == key)
                {
                    ExecuteKeyBindDown(item);
                }
            }
        }

        public void ProcessKeyUp(Keys key)
        {
            if (!IsRunning || string.IsNullOrEmpty(TargetSerial)) return;

            lock (_pressedKeys)
            {
                if (_pressedKeys.Contains(key))
                {
                    _pressedKeys.Remove(key);
                }
            }

            foreach (var item in KeyBinds)
            {
                if (item.Type == KeyBindType.DPad)
                {
                    if (key == item.UpKey || key == item.DownKey || key == item.LeftKey || key == item.RightKey)
                    {
                        UpdateDPadState(item);
                    }
                }
                else if (item.Type != KeyBindType.MouseLock && item.TriggerKey == key)
                {
                    ExecuteKeyBindUp(item);
                }
            }
        }

        private void UpdateDPadState(KeyBindItem item)
        {
            bool up, down, left, right;
            lock (_pressedKeys)
            {
                up = _pressedKeys.Contains(item.UpKey);
                down = _pressedKeys.Contains(item.DownKey);
                left = _pressedKeys.Contains(item.LeftKey);
                right = _pressedKeys.Contains(item.RightKey);
            }

            float vx = (right ? 1f : 0f) - (left ? 1f : 0f);
            float vy = (down ? 1f : 0f) - (up ? 1f : 0f);

            int existingSlot = -1;
            lock (_slotLock)
            {
                if (!_activeItemSlots.TryGetValue(item.Id, out existingSlot))
                    existingSlot = -1;
            }

            if (vx == 0f && vy == 0f)
            {
                // Release D-Pad pointer
                if (existingSlot >= 0)
                {
                    AdbService.Instance.SendPointerUp(TargetSerial, existingSlot);
                    lock (_slotLock) { _activeItemSlots.Remove(item.Id); }
                    ReleaseSlot(existingSlot);
                    if (OnLogEvent != null) OnLogEvent("Stopped moving.");
                }
                return;
            }

            // Normalize diagonal vector
            float len = (float)Math.Sqrt(vx * vx + vy * vy);
            if (len > 0f)
            {
                vx /= len;
                vy /= len;
            }

            Rectangle bounds = ActiveWindowBounds;
            Point center = GetDevicePoint(item);
            float radiusPx = Math.Max(20f, item.DPadRadiusRel * Math.Min(bounds.Width, bounds.Height));
            int targetX = center.X + (int)Math.Round(vx * radiusPx);
            int targetY = center.Y + (int)Math.Round(vy * radiusPx);

            if (existingSlot < 0)
            {
                int slot = AllocateSlot();
                if (slot < 0) return;

                lock (_slotLock) { _activeItemSlots[item.Id] = slot; }
                // Grab joystick center first, then slide to direction
                AdbService.Instance.SendPointerDown(TargetSerial, slot, center.X, center.Y);
                AdbService.Instance.SendPointerMove(TargetSerial, slot, targetX, targetY);
                if (OnLogEvent != null) OnLogEvent("Moving...");
            }
            else
            {
                AdbService.Instance.SendPointerMove(TargetSerial, existingSlot, targetX, targetY);
            }
        }

        private void ExecuteKeyBindDown(KeyBindItem item)
        {
            Point pt = GetDevicePoint(item);

            switch (item.Type)
            {
                case KeyBindType.Click:
                {
                    int slot;
                    lock (_slotLock)
                    {
                        if (_activeItemSlots.TryGetValue(item.Id, out slot)) return;
                    }
                    slot = AllocateSlot();
                    if (slot < 0) return;

                    lock (_slotLock) { _activeItemSlots[item.Id] = slot; }
                    AdbService.Instance.SendPointerDown(TargetSerial, slot, pt.X, pt.Y);
                    if (OnLogEvent != null)
                        OnLogEvent(string.Format("Pressed [{0}]", item.TriggerKey));
                    break;
                }

                case KeyBindType.LongClick:
                {
                    int slot = AllocateSlot();
                    if (slot < 0) return;
                    int duration = Math.Max(100, item.DurationMs);
                    string serial = TargetSerial;

                    AdbService.Instance.SendPointerDown(serial, slot, pt.X, pt.Y);
                    if (OnLogEvent != null)
                        OnLogEvent(string.Format("Holding [{0}] for {1}ms", item.TriggerKey, duration));

                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        Thread.Sleep(duration);
                        AdbService.Instance.SendPointerUp(serial, slot);
                        ReleaseSlot(slot);
                    });
                    break;
                }

                case KeyBindType.Swipe:
                {
                    int slot = AllocateSlot();
                    if (slot < 0) return;
                    Point endPt = GetEndDevicePoint(item);
                    int swipeDur = Math.Max(50, item.DurationMs);
                    string serial = TargetSerial;

                    if (OnLogEvent != null)
                        OnLogEvent(string.Format("Swiped [{0}]", item.TriggerKey));

                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        try
                        {
                            int steps = Math.Max(4, Math.Min(25, swipeDur / 16));
                            int stepDelay = Math.Max(10, swipeDur / steps);
                            AdbService.Instance.SendPointerDown(serial, slot, pt.X, pt.Y);
                            for (int i = 1; i <= steps; i++)
                            {
                                Thread.Sleep(stepDelay);
                                float t = (float)i / steps;
                                int mx = pt.X + (int)Math.Round((endPt.X - pt.X) * t);
                                int my = pt.Y + (int)Math.Round((endPt.Y - pt.Y) * t);
                                AdbService.Instance.SendPointerMove(serial, slot, mx, my);
                            }
                            AdbService.Instance.SendPointerUp(serial, slot);
                        }
                        finally
                        {
                            ReleaseSlot(slot);
                        }
                    });
                    break;
                }
            }
        }

        private void ExecuteKeyBindUp(KeyBindItem item)
        {
            if (item.Type != KeyBindType.Click) return;

            int slot = -1;
            lock (_slotLock)
            {
                if (_activeItemSlots.TryGetValue(item.Id, out slot))
                {
                    _activeItemSlots.Remove(item.Id);
                }
                else
                {
                    slot = -1;
                }
            }

            if (slot >= 0)
            {
                AdbService.Instance.SendPointerUp(TargetSerial, slot);
                ReleaseSlot(slot);
                if (OnLogEvent != null)
                    OnLogEvent(string.Format("Released [{0}]", item.TriggerKey));
            }
        }

        public void ToggleMouseLock(KeyBindItem mouseLockItem)
        {
            if (_isMouseLocked)
            {
                ExitMouseLock();
            }
            else
            {
                EnterMouseLock(mouseLockItem);
            }
        }

        public void EnterMouseLock(KeyBindItem item)
        {
            if (string.IsNullOrEmpty(TargetSerial)) return;

            int slot = AllocateSlot();
            if (slot < 0) return;

            _mouseLockSlot = slot;
            _activeMouseLockItem = item;
            _mouseLockAnchorDevice = GetDevicePoint(item);
            _currentTouchPos = _mouseLockAnchorDevice;

            _lockCenterScreen = new Point(Screen.PrimaryScreen.Bounds.Width / 2, Screen.PrimaryScreen.Bounds.Height / 2);

            _isMouseLocked = true;
            GlobalHook.CaptureMouseButtons = true;
            GlobalHook.StartMouseHook();

            // Show invisible topmost trap overlay so cursor is completely hidden over WSA too
            if (_cursorOverlay != null && !_cursorOverlay.IsDisposed)
            {
                if (_cursorOverlay.InvokeRequired)
                    _cursorOverlay.BeginInvoke((MethodInvoker)delegate { _cursorOverlay.LockCursor(_lockCenterScreen); });
                else
                    _cursorOverlay.LockCursor(_lockCenterScreen);
            }

            AdbService.Instance.SendPointerDown(TargetSerial, _mouseLockSlot, _mouseLockAnchorDevice.X, _mouseLockAnchorDevice.Y);

            if (OnLogEvent != null)
                OnLogEvent(string.Format("Mouse Look ON (cursor hidden). Press [{0}] or Esc to release.",
                    item.MouseLockToggleKey));

            if (OnMouseLockChanged != null) OnMouseLockChanged(true);
        }

        public void ExitMouseLock()
        {
            if (!_isMouseLocked) return;

            _isMouseLocked = false;
            GlobalHook.CaptureMouseButtons = false;
            GlobalHook.StopMouseHook();

            if (_cursorOverlay != null && !_cursorOverlay.IsDisposed)
            {
                if (_cursorOverlay.InvokeRequired)
                    _cursorOverlay.BeginInvoke((MethodInvoker)delegate { _cursorOverlay.UnlockCursor(); });
                else
                    _cursorOverlay.UnlockCursor();
            }

            if (_mouseLockSlot >= 0)
            {
                if (!string.IsNullOrEmpty(TargetSerial))
                {
                    AdbService.Instance.SendPointerUp(TargetSerial, _mouseLockSlot);
                }
                ReleaseSlot(_mouseLockSlot);
                _mouseLockSlot = -1;
            }

            if (OnLogEvent != null)
                OnLogEvent("Mouse Look OFF (cursor unlocked).");

            if (OnMouseLockChanged != null) OnMouseLockChanged(false);
        }

        public void ProcessMouseMoveInLock(Point currentScreenPoint)
        {
            ProcessGlobalMouseMove(currentScreenPoint.X, currentScreenPoint.Y);
        }

        private void ProcessGlobalMouseMove(int screenX, int screenY)
        {
            if (!_isMouseLocked || _activeMouseLockItem == null || _mouseLockSlot < 0 || string.IsNullOrEmpty(TargetSerial)) return;

            int dx = screenX - _lockCenterScreen.X;
            int dy = screenY - _lockCenterScreen.Y;

            if (dx == 0 && dy == 0) return;

            // Keep cursor centered inside the trap overlay
            Cursor.Position = _lockCenterScreen;

            float sens = _activeMouseLockItem.Sensitivity <= 0 ? 1.0f : _activeMouseLockItem.Sensitivity;
            _currentTouchPos.X += (int)(dx * sens);
            _currentTouchPos.Y += (int)(dy * sens);

            AdbService.Instance.SendPointerMove(TargetSerial, _mouseLockSlot, _currentTouchPos.X, _currentTouchPos.Y);

            // Re-anchor ONLY the MouseLock slot when dragged far (leaves WASD/Jump/Shoot fingers intact!)
            int distSq = (_currentTouchPos.X - _mouseLockAnchorDevice.X) * (_currentTouchPos.X - _mouseLockAnchorDevice.X) +
                         (_currentTouchPos.Y - _mouseLockAnchorDevice.Y) * (_currentTouchPos.Y - _mouseLockAnchorDevice.Y);

            if (distSq > 350 * 350)
            {
                AdbService.Instance.SendPointerUp(TargetSerial, _mouseLockSlot);
                _currentTouchPos = _mouseLockAnchorDevice;
                AdbService.Instance.SendPointerDown(TargetSerial, _mouseLockSlot, _mouseLockAnchorDevice.X, _mouseLockAnchorDevice.Y);
            }
        }
    }
}
