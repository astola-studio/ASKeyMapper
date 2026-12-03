using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ASKeyMapper
{
    public class MainForm : Form
    {
        // Set to true during development to expose the raw Screen Preview & Direct Test page
        private static readonly bool ENABLE_DEV_PREVIEW_PAGE = false;

        // UI Navigation Panels
        private Panel _pageContainer;
        private Panel _pageConnect;
        private Panel _pageViewer;
        private Panel _pageKeyMapper;

        // ==========================================
        // PAGE 1: Connection UI Controls
        // ==========================================
        private ComboBox _cbDevices;
        private Button _btnQuickWsaConnect;
        private TextBox _txtHost;
        private TextBox _txtPort;
        private Button _btnConnect;
        private Button _btnDisconnect;
        private Button _btnRefreshDevices;
        private Button _btnExitApp;
        private Button _btnNextToMapper;
        private Button _btnLaunchViewer;
        private Label _lblConnectStatus;
        private Panel _pnlAdvanced;
        private Button _btnToggleAdvanced;
        private TextBox _txtPairHost;
        private TextBox _txtPairPort;
        private TextBox _txtPairCode;
        private Button _btnPair;
        private TextBox _txtLog;

        // ==========================================
        // PAGE 2: Preview & Direct Test Controls
        // ==========================================
        private ScreenCanvas _canvas;
        private Label _lblViewerDevice;
        private Label _lblScreenSize;
        private Label _lblStatusHover;
        private Label _lblStatusEvent;
        private Button _btnTakeScreenshot;
        private Button _btnBackToConnect;
        private Button _btnViewerToKeyMapper;
        private CheckBox _chkAutoRefresh;
        private ComboBox _cbRefreshInterval;
        private ComboBox _cbTouchMode;
        private ComboBox _cbCropMode;
        private Timer _autoRefreshTimer;
        private TextBox _txtSendText;
        private Button _btnSendText;

        // ==========================================
        // PAGE 3: Key Mapping Studio Controls
        // ==========================================
        private KeyMapCanvas _kmCanvas;
        private KeyMapEngine _kmEngine;
        private KeyProfile _activeProfile;
        private Button _btnKmBack;
        private Button _btnKmRefreshScreen;
        private Button _btnKmTogglePlay;
        private Button _btnKmSaveProfile;
        private Button _btnKmLoadProfile;
        private Button _btnKmDeleteProfile;
        private ComboBox _cbKmProfiles;
        private bool _isUpdatingProfileCombo = false;

        // Key Mapping Toolbox & Properties
        private Button _btnAddClick;
        private Button _btnAddLongClick;
        private Button _btnAddSwipe;
        private Button _btnAddMouseLock;
        private Button _btnAddDPad;
        private GroupBox _grpProperties;
        private Label _lblPropType;
        private Button _btnRebindKey;
        private Panel _pnlMouseBindBtns;
        private Button _btnBindLClick;
        private Button _btnBindRClick;
        private NumericUpDown _numDuration;
        private Label _lblDuration;
        private TrackBar _tbSensitivity;
        private Label _lblSensitivity;
        private Button _btnDeleteKeyBind;
        private ListBox _lbKeyBindList;
        private Label _lblKmStatus;
        private bool _isRebindingKey = false;
        private bool _isSyncingList = false;
        private Timer _mouseLockPollTimer;

        // Active State
        private AdbDevice _selectedDevice;
        private bool _isCapturing = false;
        private Point _activeCropOffset = Point.Empty;
        private Rectangle _activeCropRect = Rectangle.Empty;

        public MainForm()
        {
            InitializeComponent();
            ApplyTheme();
            this.KeyPreview = true;
            this.KeyDown += MainForm_KeyDown;
            this.KeyUp += MainForm_KeyUp;

            _kmEngine = new KeyMapEngine();
            _kmEngine.OnLogEvent += (msg) =>
            {
                if (_lblKmStatus != null && !_lblKmStatus.IsDisposed)
                {
                    if (_lblKmStatus.InvokeRequired)
                        _lblKmStatus.BeginInvoke((MethodInvoker)delegate { if (!_lblKmStatus.IsDisposed) _lblKmStatus.Text = msg; });
                    else
                        _lblKmStatus.Text = msg;
                }
            };
            _kmEngine.OnMouseLockChanged += (locked) =>
            {
                if (_lblKmStatus != null && !_lblKmStatus.IsDisposed)
                {
                    string text = locked
                        ? "MOUSE LOCK ACTIVE (Press key to release cursor)"
                        : "Mouse Lock released.";
                    if (_lblKmStatus.InvokeRequired)
                        _lblKmStatus.BeginInvoke((MethodInvoker)delegate { if (!_lblKmStatus.IsDisposed) _lblKmStatus.Text = text; });
                    else
                        _lblKmStatus.Text = text;
                }
            };

            _mouseLockPollTimer = new Timer { Interval = 16 }; // ~60 Hz mouse tracking in lock mode
            _mouseLockPollTimer.Tick += (s, e) =>
            {
                if (_kmEngine != null && _kmEngine.IsMouseLocked)
                {
                    _kmEngine.ProcessMouseMoveInLock(Cursor.Position);
                }
            };
            _mouseLockPollTimer.Start();

            this.FormClosing += (s, e) =>
            {
                if (_kmEngine != null)
                {
                    _kmEngine.Stop();
                    _kmEngine.DisposeOverlay();
                }
                GlobalHook.StopAll();
                AdbService.Instance.Shutdown();
            };

            LoadDevices();
        }

        private void InitializeComponent()
        {
            this.Text = "ASKeyMapper - Key & Mouse Mapper for Android & WSA";
            this.Size = new Size(1180, 820);
            this.MinimumSize = new Size(980, 700);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

            _pageContainer = new Panel { Dock = DockStyle.Fill };
            this.Controls.Add(_pageContainer);

            BuildPageConnect();
            BuildPageViewer();
            BuildPageKeyMapper();

            _pageContainer.Controls.Add(_pageKeyMapper);
            if (ENABLE_DEV_PREVIEW_PAGE)
            {
                _pageContainer.Controls.Add(_pageViewer);
            }
            _pageContainer.Controls.Add(_pageConnect);
        }

        // ==========================================
        // BUILD PAGE 1: Connection UI + Exit/Next Footer
        // ==========================================
        private void BuildPageConnect()
        {
            _pageConnect = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(20, 20, 28) };

            Panel pnlConnectCenter = new Panel { Dock = DockStyle.Fill, AutoScroll = true };

            Panel centerCard = new Panel
            {
                Width = 660,
                Height = 365,
                BackColor = Color.FromArgb(28, 28, 40),
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(30, 24, 30, 20)
            };
            pnlConnectCenter.Resize += (s, e) =>
            {
                centerCard.Location = new Point(Math.Max(20, (pnlConnectCenter.Width - centerCard.Width) / 2),
                                                Math.Max(20, (pnlConnectCenter.Height - centerCard.Height) / 2));
            };

            // App Title
            Label lblTitle = new Label
            {
                Text = "🎮 ASKeyMapper",
                Font = new Font("Segoe UI", 20f, FontStyle.Bold),
                ForeColor = Color.White,
                Dock = DockStyle.Top,
                Height = 46,
                TextAlign = ContentAlignment.MiddleCenter
            };

            Label lblSubtitle = new Label
            {
                Text = "Play Android & WSA games using your keyboard and mouse",
                Font = new Font("Segoe UI", 10f),
                ForeColor = Color.FromArgb(170, 180, 205),
                Dock = DockStyle.Top,
                Height = 28,
                TextAlign = ContentAlignment.MiddleCenter
            };

            _lblConnectStatus = new Label
            {
                Text = "⚪ Ready to connect",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(120, 210, 255),
                Dock = DockStyle.Top,
                Height = 32,
                TextAlign = ContentAlignment.MiddleCenter
            };

            // Quick 1-Click WSA Connect Button
            _btnQuickWsaConnect = new Button
            {
                Text = "⚡ Quick Connect to WSA (localhost:58526)",
                Dock = DockStyle.Top,
                Height = 46,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(14, 116, 212),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnQuickWsaConnect.FlatAppearance.BorderColor = Color.FromArgb(50, 160, 255);
            _btnQuickWsaConnect.Click += (s, e) => QuickConnectWsa();

            // Device Selector Row
            Panel pnlDevRow = new Panel { Dock = DockStyle.Top, Height = 60, Padding = new Padding(0, 14, 0, 0) };
            Label lblDev = new Label { Text = "Connected Device:", ForeColor = Color.LightGray, Dock = DockStyle.Top, Height = 20 };

            _cbDevices = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(36, 36, 50),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f)
            };
            _cbDevices.SelectedIndexChanged += CbDevices_SelectedIndexChanged;

            _btnRefreshDevices = CreateButton("🔄 Refresh", 95, 29);
            _btnRefreshDevices.Dock = DockStyle.Right;
            _btnRefreshDevices.Click += (s, e) => LoadDevices();

            Panel pnlDevComboBar = new Panel { Dock = DockStyle.Fill };
            pnlDevComboBar.Controls.Add(_cbDevices);
            pnlDevComboBar.Controls.Add(_btnRefreshDevices);

            pnlDevRow.Controls.Add(pnlDevComboBar);
            pnlDevRow.Controls.Add(lblDev);

            // Custom Host & Port Row
            Panel pnlCustomRow = new Panel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(0, 10, 0, 0) };
            TableLayoutPanel tblCustom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1 };
            tblCustom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
            tblCustom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            tblCustom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15f));
            tblCustom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15f));

            _txtHost = new TextBox { Text = "localhost", Dock = DockStyle.Fill, BackColor = Color.FromArgb(36, 36, 50), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            _txtPort = new TextBox { Text = "58526", Dock = DockStyle.Fill, BackColor = Color.FromArgb(36, 36, 50), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            _btnConnect = CreateButton("Connect", 75, 28);
            _btnConnect.Click += BtnConnect_Click;
            _btnDisconnect = CreateButton("Disconnect", 85, 28);
            _btnDisconnect.Click += BtnDisconnect_Click;

            tblCustom.Controls.Add(_txtHost, 0, 0);
            tblCustom.Controls.Add(_txtPort, 1, 0);
            tblCustom.Controls.Add(_btnConnect, 2, 0);
            tblCustom.Controls.Add(_btnDisconnect, 3, 0);
            pnlCustomRow.Controls.Add(tblCustom);

            // Dev-only Screen Preview Launch Button (hidden in release builds)
            _btnLaunchViewer = new Button
            {
                Text = "📸 Dev: Screen Preview & Direct Test ->",
                Dock = DockStyle.Top,
                Height = 36,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(45, 45, 62),
                ForeColor = Color.FromArgb(200, 220, 255),
                Font = new Font("Segoe UI", 10f),
                Cursor = Cursors.Hand,
                Visible = ENABLE_DEV_PREVIEW_PAGE
            };
            _btnLaunchViewer.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 100);
            _btnLaunchViewer.Click += (s, e) => SwitchToViewer();

            // Collapsible Advanced Section (Pairing & Logs)
            _btnToggleAdvanced = new Button
            {
                Text = "▶ Advanced: Wireless Pairing & Logs",
                Dock = DockStyle.Top,
                Height = 32,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(140, 150, 180),
                Cursor = Cursors.Hand
            };
            _btnToggleAdvanced.FlatAppearance.BorderSize = 0;
            int baseCardHeight = ENABLE_DEV_PREVIEW_PAGE ? 400 : 365;
            _btnToggleAdvanced.Click += (s, e) =>
            {
                _pnlAdvanced.Visible = !_pnlAdvanced.Visible;
                _btnToggleAdvanced.Text = _pnlAdvanced.Visible
                    ? "▼ Hide Advanced Options"
                    : "▶ Advanced: Wireless Pairing & Logs";
                centerCard.Height = _pnlAdvanced.Visible ? 580 : baseCardHeight;
                centerCard.Location = new Point(Math.Max(20, (pnlConnectCenter.Width - centerCard.Width) / 2),
                                                Math.Max(20, (pnlConnectCenter.Height - centerCard.Height) / 2));
            };

            _pnlAdvanced = new Panel { Dock = DockStyle.Fill, Visible = false, Padding = new Padding(0, 10, 0, 0) };

            TableLayoutPanel tblPair = new TableLayoutPanel { Dock = DockStyle.Top, Height = 34, ColumnCount = 4, RowCount = 1 };
            tblPair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
            tblPair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            tblPair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
            tblPair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15f));

            _txtPairHost = new TextBox { Text = "localhost", Dock = DockStyle.Fill, BackColor = Color.FromArgb(36, 36, 50), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            _txtPairPort = new TextBox { Text = "40000", Dock = DockStyle.Fill, BackColor = Color.FromArgb(36, 36, 50), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            _txtPairCode = new TextBox { Text = "", Dock = DockStyle.Fill, BackColor = Color.FromArgb(36, 36, 50), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            _btnPair = CreateButton("Pair", 65, 26);
            _btnPair.Click += BtnPair_Click;

            tblPair.Controls.Add(_txtPairHost, 0, 0);
            tblPair.Controls.Add(_txtPairPort, 1, 0);
            tblPair.Controls.Add(_txtPairCode, 2, 0);
            tblPair.Controls.Add(_btnPair, 3, 0);

            _txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(20, 20, 28),
                ForeColor = Color.FromArgb(170, 210, 255),
                Font = new Font("Consolas", 8.5f),
                BorderStyle = BorderStyle.FixedSingle
            };

            _pnlAdvanced.Controls.Add(_txtLog);
            _pnlAdvanced.Controls.Add(tblPair);

            centerCard.Height = baseCardHeight;
            centerCard.Controls.Add(_pnlAdvanced);
            centerCard.Controls.Add(_btnToggleAdvanced);
            if (ENABLE_DEV_PREVIEW_PAGE)
            {
                centerCard.Controls.Add(_btnLaunchViewer);
            }
            centerCard.Controls.Add(pnlCustomRow);
            centerCard.Controls.Add(pnlDevRow);
            centerCard.Controls.Add(_btnQuickWsaConnect);
            centerCard.Controls.Add(_lblConnectStatus);
            centerCard.Controls.Add(lblSubtitle);
            centerCard.Controls.Add(lblTitle);

            pnlConnectCenter.Controls.Add(centerCard);

            // Bottom Footer Bar with Exit and Next buttons
            Panel pnlConnectBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 64,
                BackColor = Color.FromArgb(24, 24, 34),
                Padding = new Padding(24, 12, 24, 12)
            };

            _btnExitApp = new Button
            {
                Text = "✖ Exit",
                Dock = DockStyle.Left,
                Width = 115,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(65, 32, 42),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnExitApp.FlatAppearance.BorderColor = Color.FromArgb(110, 50, 65);
            _btnExitApp.Click += (s, e) => this.Close();

            _btnNextToMapper = new Button
            {
                Text = "Next ➡",
                Dock = DockStyle.Right,
                Width = 155,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnNextToMapper.FlatAppearance.BorderColor = Color.FromArgb(52, 211, 153);
            _btnNextToMapper.Click += (s, e) => OpenKeyMapperStudio();

            pnlConnectBottom.Controls.Add(_btnNextToMapper);
            pnlConnectBottom.Controls.Add(_btnExitApp);

            _pageConnect.Controls.Add(pnlConnectCenter);
            _pageConnect.Controls.Add(pnlConnectBottom);
        }

        // ==========================================
        // BUILD PAGE 2: Preview & Direct Test
        // ==========================================
        private void BuildPageViewer()
        {
            _pageViewer = new Panel { Dock = DockStyle.Fill, Visible = false };

            Panel pnlViewerTop = new Panel
            {
                Dock = DockStyle.Top,
                Height = 62,
                BackColor = Color.FromArgb(28, 28, 38),
                Padding = new Padding(12, 10, 12, 10)
            };

            _btnBackToConnect = CreateButton("⬅ Back", 75, 36);
            _btnBackToConnect.Click += (s, e) => SwitchToConnect();

            _btnTakeScreenshot = CreateAccentButton("📸 Screenshot", 130, 36);
            _btnTakeScreenshot.Click += (s, e) => TakeScreenshotAsync(false);

            _chkAutoRefresh = new CheckBox
            {
                Text = "Auto Refresh",
                ForeColor = Color.White,
                AutoSize = true,
                Margin = new Padding(10, 9, 3, 0)
            };
            _chkAutoRefresh.CheckedChanged += ChkAutoRefresh_CheckedChanged;

            _cbRefreshInterval = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 85,
                Margin = new Padding(0, 6, 8, 0),
                BackColor = Color.FromArgb(35, 35, 48),
                ForeColor = Color.White
            };
            _cbRefreshInterval.Items.AddRange(new object[] { "500 ms", "1 sec", "2 sec", "3 sec" });
            _cbRefreshInterval.SelectedIndex = 1;
            _cbRefreshInterval.SelectedIndexChanged += CbRefreshInterval_SelectedIndexChanged;

            _autoRefreshTimer = new Timer();
            _autoRefreshTimer.Tick += (s, e) => TakeScreenshotAsync(false);

            Label lblCrop = new Label { Text = "View:", ForeColor = Color.LightSkyBlue, AutoSize = true, Margin = new Padding(4, 9, 2, 0), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            _cbCropMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 150,
                Margin = new Padding(0, 6, 8, 0),
                BackColor = Color.FromArgb(35, 35, 48),
                ForeColor = Color.White
            };
            _cbCropMode.Items.AddRange(new object[] { "Auto-Crop WSA Window", "Trim Black Borders", "Full Screen (No Crop)" });
            _cbCropMode.SelectedIndex = 0;
            _cbCropMode.SelectedIndexChanged += (s, e) => TakeScreenshotAsync(false);

            Label lblMode = new Label { Text = "Touch:", ForeColor = Color.LightGray, AutoSize = true, Margin = new Padding(4, 9, 2, 0) };
            _cbTouchMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 115,
                Margin = new Padding(0, 6, 8, 0),
                BackColor = Color.FromArgb(35, 35, 48),
                ForeColor = Color.White
            };
            _cbTouchMode.Items.AddRange(new object[] { "Motion Events", "Tap / Swipe" });
            _cbTouchMode.SelectedIndex = 0;
            _cbTouchMode.SelectedIndexChanged += (s, e) =>
            {
                if (_canvas != null) _canvas.UseMotionEvents = (_cbTouchMode.SelectedIndex == 0);
            };

            Button btnBackKey = CreateButton("◀ Back", 60, 34);
            btnBackKey.Click += (s, e) => SendKey(4);

            Button btnHomeKey = CreateButton("● Home", 60, 34);
            btnHomeKey.Click += (s, e) => SendKey(3);

            Button btnRecentsKey = CreateButton("■ Apps", 60, 34);
            btnRecentsKey.Click += (s, e) => SendKey(187);

            _txtSendText = new TextBox
            {
                Width = 80,
                Height = 28,
                Margin = new Padding(6, 7, 2, 0),
                BackColor = Color.FromArgb(35, 35, 48),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            _btnSendText = CreateButton("Type", 48, 34);
            _btnSendText.Click += (s, e) =>
            {
                if (!string.IsNullOrEmpty(_txtSendText.Text) && _selectedDevice != null)
                {
                    AdbService.Instance.SendText(_selectedDevice.Serial, _txtSendText.Text);
                    _txtSendText.Clear();
                }
            };

            _btnViewerToKeyMapper = CreateAccentButton("🎮 Key Mapper Studio ->", 175, 36);
            _btnViewerToKeyMapper.BackColor = Color.FromArgb(16, 185, 129);
            _btnViewerToKeyMapper.Click += (s, e) => OpenKeyMapperStudio();

            FlowLayoutPanel flpViewerControls = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            flpViewerControls.Controls.Add(_btnBackToConnect);
            flpViewerControls.Controls.Add(_btnTakeScreenshot);
            flpViewerControls.Controls.Add(_chkAutoRefresh);
            flpViewerControls.Controls.Add(_cbRefreshInterval);
            flpViewerControls.Controls.Add(lblCrop);
            flpViewerControls.Controls.Add(_cbCropMode);
            flpViewerControls.Controls.Add(lblMode);
            flpViewerControls.Controls.Add(_cbTouchMode);
            flpViewerControls.Controls.Add(btnBackKey);
            flpViewerControls.Controls.Add(btnHomeKey);
            flpViewerControls.Controls.Add(btnRecentsKey);
            flpViewerControls.Controls.Add(_txtSendText);
            flpViewerControls.Controls.Add(_btnSendText);
            flpViewerControls.Controls.Add(_btnViewerToKeyMapper);

            pnlViewerTop.Controls.Add(flpViewerControls);

            _canvas = new ScreenCanvas { Dock = DockStyle.Fill };
            _canvas.OnDeviceHover += (devX, devY, localX, localY) =>
            {
                if (_canvas.CropOffset.X > 0 || _canvas.CropOffset.Y > 0)
                    _lblStatusHover.Text = string.Format("Coord: WSA({0}, {1}) [App: {2}, {3}]", devX, devY, localX, localY);
                else
                    _lblStatusHover.Text = string.Format("Coord: WSA({0}, {1})", devX, devY);
            };
            _canvas.OnTouchEventLog += (msg) => _lblStatusEvent.Text = msg;

            Panel pnlStatus = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                BackColor = Color.FromArgb(24, 24, 32),
                Padding = new Padding(10, 4, 10, 4)
            };

            _lblViewerDevice = new Label { Text = "Device: None", ForeColor = Color.FromArgb(120, 200, 255), Dock = DockStyle.Left, AutoSize = true };
            _lblScreenSize = new Label { Text = "Resolution: -", ForeColor = Color.FromArgb(180, 180, 200), Dock = DockStyle.Left, AutoSize = true, Padding = new Padding(20, 0, 0, 0) };
            _lblStatusHover = new Label { Text = "Coord: (-,-)", ForeColor = Color.FromArgb(180, 220, 180), Dock = DockStyle.Left, AutoSize = true, Padding = new Padding(20, 0, 0, 0) };
            _lblStatusEvent = new Label { Text = "Ready", ForeColor = Color.Yellow, Dock = DockStyle.Right, AutoSize = true };

            pnlStatus.Controls.Add(_lblStatusEvent);
            pnlStatus.Controls.Add(_lblStatusHover);
            pnlStatus.Controls.Add(_lblScreenSize);
            pnlStatus.Controls.Add(_lblViewerDevice);

            _pageViewer.Controls.Add(_canvas);
            _pageViewer.Controls.Add(pnlStatus);
            _pageViewer.Controls.Add(pnlViewerTop);
        }

        // ==========================================
        // BUILD PAGE 3: Key Mapping Studio
        // ==========================================
        private void BuildPageKeyMapper()
        {
            _pageKeyMapper = new Panel { Dock = DockStyle.Fill, Visible = false };

            // Top Bar
            Panel pnlKmTop = new Panel
            {
                Dock = DockStyle.Top,
                Height = 60,
                BackColor = Color.FromArgb(26, 26, 36),
                Padding = new Padding(12, 10, 12, 10)
            };

            _btnKmBack = CreateButton("⬅ Back", 75, 36);
            _btnKmBack.Click += (s, e) => SwitchToConnect();

            _btnKmRefreshScreen = CreateButton("📸 Refresh Screen", 140, 36);
            _btnKmRefreshScreen.Click += (s, e) => TakeScreenshotAsync(true);

            Label lblProfile = new Label { Text = "Profiles:", ForeColor = Color.LightGray, AutoSize = true, Margin = new Padding(10, 10, 4, 0) };
            _cbKmProfiles = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 165,
                Margin = new Padding(0, 6, 6, 0),
                BackColor = Color.FromArgb(35, 35, 48),
                ForeColor = Color.White
            };
            _cbKmProfiles.SelectedIndexChanged += (s, e) => OnProfileDropdownChanged();

            _btnKmSaveProfile = CreateButton("💾 Save", 68, 36);
            _btnKmSaveProfile.Click += (s, e) => SaveCurrentProfile();

            _btnKmLoadProfile = CreateButton("📂 Load", 68, 36);
            _btnKmLoadProfile.Click += (s, e) => LoadProfileFromFile();

            _btnKmDeleteProfile = CreateButton("🗑", 36, 36);
            _btnKmDeleteProfile.BackColor = Color.FromArgb(80, 28, 38);
            _btnKmDeleteProfile.Click += (s, e) => DeleteCurrentProfile();

            // Big Toggle Play Button
            _btnKmTogglePlay = new Button
            {
                Text = "▶ Start Playing",
                Width = 200,
                Height = 38,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(16, 185, 129), // Emerald
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(12, 2, 0, 0)
            };
            _btnKmTogglePlay.FlatAppearance.BorderColor = Color.FromArgb(52, 211, 153);
            _btnKmTogglePlay.Click += (s, e) => TogglePlayMode();

            FlowLayoutPanel flpKmTop = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            flpKmTop.Controls.Add(_btnKmBack);
            flpKmTop.Controls.Add(_btnKmRefreshScreen);
            flpKmTop.Controls.Add(lblProfile);
            flpKmTop.Controls.Add(_cbKmProfiles);
            flpKmTop.Controls.Add(_btnKmSaveProfile);
            flpKmTop.Controls.Add(_btnKmLoadProfile);
            flpKmTop.Controls.Add(_btnKmDeleteProfile);
            flpKmTop.Controls.Add(_btnKmTogglePlay);

            pnlKmTop.Controls.Add(flpKmTop);

            // Right Sidebar: Toolbox & Keybind Properties
            Panel pnlKmSidebar = new Panel
            {
                Dock = DockStyle.Right,
                Width = 310,
                BackColor = Color.FromArgb(24, 24, 34),
                Padding = new Padding(12)
            };

            // Tool Add Buttons Box
            GroupBox grpAdd = new GroupBox
            {
                Text = "Add Controls (Click tool, then click screen)",
                ForeColor = Color.FromArgb(200, 210, 240),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 175,
                Padding = new Padding(8)
            };

            TableLayoutPanel tblAdd = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular)
            };
            tblAdd.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            tblAdd.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

            _btnAddClick = CreateAccentButton("👆 + Tap / Click", 125, 32);
            _btnAddClick.Click += (s, e) => SetPlacementTool(KeyBindType.Click);

            _btnAddLongClick = CreateButton("⏳ + Hold Key", 125, 32);
            _btnAddLongClick.Click += (s, e) => SetPlacementTool(KeyBindType.LongClick);

            _btnAddSwipe = CreateButton("➡️ + Swipe", 125, 32);
            _btnAddSwipe.Click += (s, e) => SetPlacementTool(KeyBindType.Swipe);

            _btnAddMouseLock = CreateButton("🎯 + Mouse Look", 125, 32);
            _btnAddMouseLock.Click += (s, e) => SetPlacementTool(KeyBindType.MouseLock);

            _btnAddDPad = CreateButton("🕹️ + Move (WASD)", 125, 32);
            _btnAddDPad.BackColor = Color.FromArgb(20, 120, 110);
            _btnAddDPad.Click += (s, e) => SetPlacementTool(KeyBindType.DPad);

            tblAdd.Controls.Add(_btnAddClick, 0, 0);
            tblAdd.Controls.Add(_btnAddLongClick, 1, 0);
            tblAdd.Controls.Add(_btnAddSwipe, 0, 1);
            tblAdd.Controls.Add(_btnAddMouseLock, 1, 1);
            tblAdd.Controls.Add(_btnAddDPad, 0, 2);
            grpAdd.Controls.Add(tblAdd);

            // Properties Box
            _grpProperties = new GroupBox
            {
                Text = "Selected Control",
                ForeColor = Color.FromArgb(200, 210, 240),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 250,
                Padding = new Padding(10)
            };

            _lblPropType = new Label { Text = "Control: None", Dock = DockStyle.Top, Height = 22, ForeColor = Color.White };

            _btnRebindKey = new Button
            {
                Text = "Key: [Press any key]",
                Dock = DockStyle.Top,
                Height = 34,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(40, 40, 56),
                ForeColor = Color.Yellow,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnRebindKey.Click += (s, e) => StartRebinding();

            _pnlMouseBindBtns = new Panel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(0, 4, 0, 0), Visible = false };
            _btnBindLClick = CreateButton("🖱️ Left Click", 128, 25);
            _btnBindLClick.Dock = DockStyle.Left;
            _btnBindLClick.Font = new Font("Segoe UI", 8f);
            _btnBindLClick.Click += (s, e) => BindKeyToSelected(Keys.LButton);

            _btnBindRClick = CreateButton("🖱️ Right Click", 128, 25);
            _btnBindRClick.Dock = DockStyle.Right;
            _btnBindRClick.Font = new Font("Segoe UI", 8f);
            _btnBindRClick.Click += (s, e) => BindKeyToSelected(Keys.RButton);

            _pnlMouseBindBtns.Controls.Add(_btnBindLClick);
            _pnlMouseBindBtns.Controls.Add(_btnBindRClick);

            _lblDuration = new Label { Text = "Hold Duration (ms):", Dock = DockStyle.Top, Height = 22, ForeColor = Color.LightGray, Padding = new Padding(0, 4, 0, 0) };
            _numDuration = new NumericUpDown
            {
                Dock = DockStyle.Top,
                Minimum = 50,
                Maximum = 5000,
                Increment = 50,
                Value = 800,
                BackColor = Color.FromArgb(35, 35, 48),
                ForeColor = Color.White
            };
            _numDuration.ValueChanged += (s, e) =>
            {
                if (_kmCanvas.SelectedItem != null)
                {
                    _kmCanvas.SelectedItem.DurationMs = (int)_numDuration.Value;
                    _kmCanvas.Invalidate();
                    UpdateKeyBindList();
                }
            };

            _lblSensitivity = new Label { Text = "Look Speed: 1.0x", Dock = DockStyle.Top, Height = 22, ForeColor = Color.LightGray, Padding = new Padding(0, 4, 0, 0) };
            _tbSensitivity = new TrackBar
            {
                Dock = DockStyle.Top,
                Minimum = 5,
                Maximum = 40,
                Value = 10,
                TickFrequency = 5,
                Height = 35
            };
            _tbSensitivity.Scroll += (s, e) =>
            {
                if (_kmCanvas.SelectedItem == null) return;
                if (_kmCanvas.SelectedItem.Type == KeyBindType.MouseLock)
                {
                    float sens = _tbSensitivity.Value / 10f;
                    _lblSensitivity.Text = string.Format("Look Speed: {0:0.0}x", sens);
                    _kmCanvas.SelectedItem.Sensitivity = sens;
                    _kmCanvas.Invalidate();
                }
                else if (_kmCanvas.SelectedItem.Type == KeyBindType.DPad)
                {
                    float rad = _tbSensitivity.Value / 100f;
                    _lblSensitivity.Text = string.Format("Move Pad Size: {0}%", _tbSensitivity.Value);
                    _kmCanvas.SelectedItem.DPadRadiusRel = rad;
                    _kmCanvas.Invalidate();
                }
            };

            _btnDeleteKeyBind = new Button
            {
                Text = "🗑 Remove Control",
                Dock = DockStyle.Bottom,
                Height = 30,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(80, 25, 35),
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            _btnDeleteKeyBind.Click += (s, e) => DeleteSelectedKeyBind();

            _grpProperties.Controls.Add(_btnDeleteKeyBind);
            _grpProperties.Controls.Add(_tbSensitivity);
            _grpProperties.Controls.Add(_lblSensitivity);
            _grpProperties.Controls.Add(_numDuration);
            _grpProperties.Controls.Add(_lblDuration);
            _grpProperties.Controls.Add(_pnlMouseBindBtns);
            _grpProperties.Controls.Add(_btnRebindKey);
            _grpProperties.Controls.Add(_lblPropType);

            // KeyBind List Box
            Label lblList = new Label { Text = "Your Controls:", Dock = DockStyle.Top, Height = 24, ForeColor = Color.LightGray, Padding = new Padding(0, 8, 0, 0) };
            _lbKeyBindList = new ListBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(20, 20, 28),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9f),
                BorderStyle = BorderStyle.FixedSingle
            };
            _lbKeyBindList.SelectedIndexChanged += (s, e) =>
            {
                if (_isSyncingList) return;
                if (_lbKeyBindList.SelectedIndex >= 0 && _lbKeyBindList.SelectedIndex < _activeProfile.Items.Count)
                {
                    _isSyncingList = true;
                    try
                    {
                        _kmCanvas.SelectedItem = _activeProfile.Items[_lbKeyBindList.SelectedIndex];
                    }
                    finally
                    {
                        _isSyncingList = false;
                    }
                }
            };

            pnlKmSidebar.Controls.Add(_lbKeyBindList);
            pnlKmSidebar.Controls.Add(lblList);
            pnlKmSidebar.Controls.Add(_grpProperties);
            pnlKmSidebar.Controls.Add(grpAdd);

            // Canvas Center
            _kmCanvas = new KeyMapCanvas { Dock = DockStyle.Fill };
            _kmCanvas.OnSelectionChanged += KmCanvas_OnSelectionChanged;
            _kmCanvas.OnKeyBindAdded += (item) => UpdateKeyBindList();
            _kmCanvas.OnKeyBindModified += (item) => UpdateKeyBindList();

            // Bottom Status Strip
            Panel pnlKmBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 32,
                BackColor = Color.FromArgb(20, 20, 28),
                Padding = new Padding(12, 5, 12, 5)
            };

            _lblKmStatus = new Label
            {
                Text = "Select any control to change its key, drag to move it, or click 'Start Playing'.",
                ForeColor = Color.FromArgb(120, 220, 255),
                Dock = DockStyle.Fill,
                AutoSize = false
            };
            pnlKmBottom.Controls.Add(_lblKmStatus);

            _pageKeyMapper.Controls.Add(_kmCanvas);
            _pageKeyMapper.Controls.Add(pnlKmSidebar);
            _pageKeyMapper.Controls.Add(pnlKmBottom);
            _pageKeyMapper.Controls.Add(pnlKmTop);

            // Initialize profile list from disk + built-in presets
            _activeProfile = new KeyProfile { Name = "Default" };
            _kmCanvas.Profile = _activeProfile;
            RefreshProfilesDropdown(null);
            OnProfileDropdownChanged();
        }

        private void ApplyTheme()
        {
            this.BackColor = Color.FromArgb(20, 20, 28);
            this.ForeColor = Color.White;
        }

        private Button CreateButton(string text, int width, int height)
        {
            var btn = new Button
            {
                Text = text,
                Width = width,
                Height = height,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(45, 45, 60),
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 95);
            return btn;
        }

        private Button CreateAccentButton(string text, int width, int height)
        {
            var btn = new Button
            {
                Text = text,
                Width = width,
                Height = height,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(14, 116, 212),
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Color.FromArgb(40, 150, 250);
            return btn;
        }

        private void AppendLog(string text)
        {
            string time = DateTime.Now.ToString("HH:mm:ss");
            if (_txtLog != null && !_txtLog.IsDisposed)
            {
                _txtLog.AppendText(string.Format("[{0}] {1}{2}", time, text, Environment.NewLine));
            }
        }

        // ==========================================
        // ADB Connection Logic
        // ==========================================
        private void LoadDevices()
        {
            _cbDevices.Items.Clear();
            List<AdbDevice> list = AdbService.Instance.GetDevices();
            AppendLog("Scanning for devices... found " + list.Count);

            foreach (var dev in list)
            {
                _cbDevices.Items.Add(dev);
            }

            if (_cbDevices.Items.Count > 0)
            {
                int selectIdx = 0;
                for (int i = 0; i < _cbDevices.Items.Count; i++)
                {
                    var dev = (AdbDevice)_cbDevices.Items[i];
                    if (dev.Serial.Contains("58526") || dev.Serial.Contains("127.0.0.1"))
                    {
                        selectIdx = i;
                        break;
                    }
                }
                _cbDevices.SelectedIndex = selectIdx;
                _selectedDevice = (AdbDevice)_cbDevices.SelectedItem;
                _lblConnectStatus.Text = "🟢 Connected: " + _selectedDevice.Serial + " (" + (_selectedDevice.Model ?? _selectedDevice.State) + ")";
                _lblConnectStatus.ForeColor = Color.LightGreen;
            }
            else
            {
                _selectedDevice = null;
                _lblConnectStatus.Text = "⚪ No device found. Start WSA or click Quick Connect.";
                _lblConnectStatus.ForeColor = Color.FromArgb(120, 210, 255);
            }
        }

        private void CbDevices_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_cbDevices.SelectedItem != null)
            {
                _selectedDevice = (AdbDevice)_cbDevices.SelectedItem;
                _lblConnectStatus.Text = "🟢 Connected: " + _selectedDevice.Serial;
                _lblConnectStatus.ForeColor = Color.LightGreen;
            }
        }

        private void QuickConnectWsa()
        {
            _lblConnectStatus.Text = "⏳ Connecting to WSA...";
            _lblConnectStatus.ForeColor = Color.Yellow;
            _btnQuickWsaConnect.Enabled = false;

            MethodInvoker action = delegate
            {
                string result = AdbService.Instance.Connect("localhost", 58526);
                this.BeginInvoke((MethodInvoker)delegate
                {
                    _btnQuickWsaConnect.Enabled = true;
                    AppendLog(result);
                    LoadDevices();
                });
            };
            action.BeginInvoke(null, null);
        }

        private void BtnConnect_Click(object sender, EventArgs e)
        {
            string host = _txtHost.Text.Trim();
            int port;
            if (!int.TryParse(_txtPort.Text.Trim(), out port)) return;

            AppendLog("Connecting to " + host + ":" + port + "...");
            _btnConnect.Enabled = false;
            MethodInvoker action = delegate
            {
                string result = AdbService.Instance.Connect(host, port);
                this.BeginInvoke((MethodInvoker)delegate
                {
                    AppendLog(result);
                    _btnConnect.Enabled = true;
                    LoadDevices();
                });
            };
            action.BeginInvoke(null, null);
        }

        private void BtnDisconnect_Click(object sender, EventArgs e)
        {
            string host = _txtHost.Text.Trim();
            int port;
            if (!int.TryParse(_txtPort.Text.Trim(), out port)) return;

            AppendLog("Disconnecting from " + host + ":" + port + "...");
            string result = AdbService.Instance.Disconnect(host, port);
            AppendLog(result);
            LoadDevices();
        }

        private void BtnPair_Click(object sender, EventArgs e)
        {
            string host = _txtPairHost.Text.Trim();
            int port;
            if (!int.TryParse(_txtPairPort.Text.Trim(), out port)) return;
            string code = _txtPairCode.Text.Trim();
            if (string.IsNullOrEmpty(code)) return;

            AppendLog("Pairing with " + host + ":" + port + "...");
            _btnPair.Enabled = false;
            MethodInvoker action = delegate
            {
                string result = AdbService.Instance.Pair(host, port, code);
                this.BeginInvoke((MethodInvoker)delegate
                {
                    AppendLog(result);
                    _btnPair.Enabled = true;
                    LoadDevices();
                });
            };
            action.BeginInvoke(null, null);
        }

        // ==========================================
        // Page Navigation
        // ==========================================
        private void SwitchToConnect()
        {
            _chkAutoRefresh.Checked = false;
            _autoRefreshTimer.Stop();
            if (_kmEngine.IsRunning)
            {
                TogglePlayMode();
            }

            _pageKeyMapper.Visible = false;
            _pageViewer.Visible = false;
            _pageConnect.Visible = true;
            LoadDevices();
        }

        private void SwitchToViewer()
        {
            if (!ENABLE_DEV_PREVIEW_PAGE) return;
            if (_selectedDevice == null)
            {
                MessageBox.Show("Please connect to your device or WSA first.", "Notice", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _pageConnect.Visible = false;
            _pageKeyMapper.Visible = false;
            _pageViewer.Visible = true;

            _canvas.TargetSerial = _selectedDevice.Serial;
            _canvas.UseMotionEvents = (_cbTouchMode.SelectedIndex == 0);
            _lblViewerDevice.Text = "Device: " + _selectedDevice.Serial;

            TakeScreenshotAsync(false);
        }

        private void OpenKeyMapperStudio()
        {
            if (_selectedDevice == null)
            {
                MessageBox.Show("Please connect to your device or WSA first.", "Notice", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _chkAutoRefresh.Checked = false;
            _autoRefreshTimer.Stop();

            _pageConnect.Visible = false;
            _pageViewer.Visible = false;
            _pageKeyMapper.Visible = true;

            if (_kmCanvas.CurrentImage == null)
            {
                TakeScreenshotAsync(true);
            }
        }

        // ==========================================
        // Screenshot Capture Logic
        // ==========================================
        private void TakeScreenshotAsync(bool updateKeyMapper)
        {
            if (_selectedDevice == null || _isCapturing) return;

            _isCapturing = true;
            string serial = _selectedDevice.Serial;
            CropMode cropMode = (CropMode)_cbCropMode.SelectedIndex;

            MethodInvoker captureTask = delegate
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Rectangle cropRect = Rectangle.Empty;
                Bitmap img = null;
                try
                {
                    img = AdbService.Instance.CaptureScreenWithCrop(serial, cropMode, out cropRect);
                }
                catch { }
                watch.Stop();

                this.BeginInvoke((MethodInvoker)delegate
                {
                    _isCapturing = false;
                    if (img != null)
                    {
                        _activeCropOffset = new Point(cropRect.X, cropRect.Y);
                        _activeCropRect = cropRect;

                        if (updateKeyMapper)
                        {
                            var oldKm = _kmCanvas.CurrentImage;
                            _kmCanvas.CurrentImage = img;
                            if (oldKm != null) oldKm.Dispose();
                            _lblKmStatus.Text = string.Format("Screen captured ({0}x{1}). Ready to place controls!", img.Width, img.Height);
                        }
                        else
                        {
                            var oldImg = _canvas.CurrentImage;
                            _canvas.CurrentImage = img;
                            _canvas.CropOffset = _activeCropOffset;
                            _canvas.CropRect = cropRect;
                            if (oldImg != null) oldImg.Dispose();

                            if (cropRect.X > 0 || cropRect.Y > 0)
                                _lblScreenSize.Text = string.Format("View: {0}x{1} [WSA Window at ({2}, {3})] ({4}ms)", img.Width, img.Height, cropRect.X, cropRect.Y, watch.ElapsedMilliseconds);
                            else
                                _lblScreenSize.Text = string.Format("View: {0}x{1} ({2}ms)", img.Width, img.Height, watch.ElapsedMilliseconds);
                        }
                    }
                });
            };

            captureTask.BeginInvoke(null, null);
        }

        private void ChkAutoRefresh_CheckedChanged(object sender, EventArgs e)
        {
            if (_chkAutoRefresh.Checked)
            {
                UpdateTimerInterval();
                _autoRefreshTimer.Start();
            }
            else
            {
                _autoRefreshTimer.Stop();
            }
        }

        private void CbRefreshInterval_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateTimerInterval();
        }

        private void UpdateTimerInterval()
        {
            int ms = 1000;
            switch (_cbRefreshInterval.SelectedIndex)
            {
                case 0: ms = 500; break;
                case 1: ms = 1000; break;
                case 2: ms = 2000; break;
                case 3: ms = 3000; break;
            }
            _autoRefreshTimer.Interval = ms;
        }

        private void SendKey(int keyCode)
        {
            if (_selectedDevice != null)
            {
                AdbService.Instance.SendKeyEvent(_selectedDevice.Serial, keyCode);
                _lblStatusEvent.Text = "Sent keycode " + keyCode;
            }
        }

        // ==========================================
        // Key Mapping Studio Logic
        // ==========================================
        private void SetPlacementTool(KeyBindType type)
        {
            if (_kmEngine.IsRunning) TogglePlayMode();
            _kmCanvas.PendingAddType = type;
            _lblKmStatus.Text = "Click anywhere on your game screen to place the control.";
        }

        private void KmCanvas_OnSelectionChanged(KeyBindItem item)
        {
            if (item == null)
            {
                _lblPropType.Text = "Control: None";
                _btnRebindKey.Text = "Key: -";
                _btnRebindKey.Enabled = false;
                _pnlMouseBindBtns.Visible = false;
                _numDuration.Enabled = false;
                _tbSensitivity.Enabled = false;
                _btnDeleteKeyBind.Enabled = false;

                if (!_isSyncingList)
                {
                    _isSyncingList = true;
                    try { _lbKeyBindList.ClearSelected(); } finally { _isSyncingList = false; }
                }
                return;
            }

            _btnDeleteKeyBind.Enabled = true;
            _btnRebindKey.Enabled = true;
            _lblPropType.Text = "Control: " + item.Name;

            if (item.Type == KeyBindType.MouseLock)
            {
                _btnRebindKey.Text = "Toggle Key: [" + item.MouseLockToggleKey + "]";
                _pnlMouseBindBtns.Visible = false;
                _lblDuration.Visible = false;
                _numDuration.Visible = false;
                _lblSensitivity.Visible = true;
                _tbSensitivity.Visible = true;
                _tbSensitivity.Enabled = true;
                _tbSensitivity.Minimum = 5;
                _tbSensitivity.Maximum = 40;
                _tbSensitivity.Value = Math.Max(5, Math.Min(40, (int)(item.Sensitivity * 10)));
                _lblSensitivity.Text = string.Format("Look Speed: {0:0.0}x", item.Sensitivity);
            }
            else if (item.Type == KeyBindType.DPad)
            {
                _btnRebindKey.Text = string.Format("Move Keys: [{0}/{1}/{2}/{3}] (Swap)", item.UpKey, item.LeftKey, item.DownKey, item.RightKey);
                _pnlMouseBindBtns.Visible = false;
                _lblDuration.Visible = false;
                _numDuration.Visible = false;
                _lblSensitivity.Visible = true;
                _tbSensitivity.Visible = true;
                _tbSensitivity.Enabled = true;
                _tbSensitivity.Minimum = 5;
                _tbSensitivity.Maximum = 30;
                int pct = Math.Max(5, Math.Min(30, (int)Math.Round(item.DPadRadiusRel * 100f)));
                _tbSensitivity.Value = pct;
                _lblSensitivity.Text = string.Format("Move Pad Size: {0}%", pct);
            }
            else
            {
                _btnRebindKey.Text = "Key: [" + item.TriggerKey + "]";
                _pnlMouseBindBtns.Visible = true;
                _lblSensitivity.Visible = false;
                _tbSensitivity.Visible = false;

                if (item.Type == KeyBindType.LongClick || item.Type == KeyBindType.Swipe)
                {
                    _lblDuration.Visible = true;
                    _numDuration.Visible = true;
                    _numDuration.Enabled = true;
                    _numDuration.Value = Math.Max(50, Math.Min(5000, item.DurationMs));
                }
                else
                {
                    _lblDuration.Visible = false;
                    _numDuration.Visible = false;
                }
            }

            // Sync listbox
            if (_isSyncingList) return;
            _isSyncingList = true;
            try
            {
                if (_lbKeyBindList.Items.Count != _activeProfile.Items.Count)
                {
                    UpdateKeyBindList();
                }

                for (int i = 0; i < _activeProfile.Items.Count && i < _lbKeyBindList.Items.Count; i++)
                {
                    if (_activeProfile.Items[i] == item)
                    {
                        _lbKeyBindList.SelectedIndex = i;
                        break;
                    }
                }
            }
            finally
            {
                _isSyncingList = false;
            }

            if (!_isRebindingKey)
            {
                _lblKmStatus.Text = item.Type == KeyBindType.DPad
                    ? "Selected [Move Pad]: Drag over your game joystick, adjust size, or press Delete to remove."
                    : string.Format("Selected [{0}]: Press any key to assign it, drag to move, or press Delete to remove.", item.Name);
            }
        }

        private void StartRebinding()
        {
            if (_kmCanvas.SelectedItem == null) return;
            if (_kmCanvas.SelectedItem.Type == KeyBindType.DPad)
            {
                var item = _kmCanvas.SelectedItem;
                if (item.UpKey == Keys.W)
                {
                    item.UpKey = Keys.Up; item.DownKey = Keys.Down; item.LeftKey = Keys.Left; item.RightKey = Keys.Right;
                }
                else
                {
                    item.UpKey = Keys.W; item.DownKey = Keys.S; item.LeftKey = Keys.A; item.RightKey = Keys.D;
                }
                KmCanvas_OnSelectionChanged(item);
                _kmCanvas.Invalidate();
                UpdateKeyBindList();
                return;
            }
            _isRebindingKey = true;
            _btnRebindKey.Text = "Press ANY KEY...";
            _btnRebindKey.BackColor = Color.FromArgb(180, 80, 20);
            _lblKmStatus.Text = "Press any key on your keyboard to assign it to this control.";
        }

        private void DeleteSelectedKeyBind()
        {
            if (_kmCanvas.SelectedItem != null && _activeProfile != null)
            {
                _activeProfile.Items.Remove(_kmCanvas.SelectedItem);
                _kmCanvas.SelectedItem = null;
                _kmCanvas.Invalidate();
                UpdateKeyBindList();
            }
        }

        private void UpdateKeyBindList()
        {
            _lbKeyBindList.Items.Clear();
            if (_activeProfile != null)
            {
                foreach (var item in _activeProfile.Items)
                {
                    _lbKeyBindList.Items.Add(item.GetDisplayString());
                }
            }
        }

        private void TogglePlayMode()
        {
            if (!_kmEngine.IsRunning)
            {
                if (_selectedDevice == null)
                {
                    MessageBox.Show("Please connect to your device or WSA first.", "Notice", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                _kmEngine.KeyBinds = _activeProfile.Items;

                Rectangle? wsaBounds = AdbService.Instance.GetActiveWindowBounds(_selectedDevice.Serial);
                Rectangle currentBounds = wsaBounds.HasValue && wsaBounds.Value.Width > 50 && wsaBounds.Value.Height > 50
                    ? wsaBounds.Value
                    : (!_activeCropRect.IsEmpty ? _activeCropRect : (!_canvas.CropRect.IsEmpty ? _canvas.CropRect : new Rectangle(0, 0, 1920, 1080)));

                _kmEngine.Start(_kmCanvas, _selectedDevice.Serial, currentBounds);
                _kmCanvas.IsPlayMode = true;

                _btnKmTogglePlay.Text = "⏸ Stop & Edit";
                _btnKmTogglePlay.BackColor = Color.FromArgb(239, 68, 68); // Red
                _lblKmStatus.Text = "Playing! Switch to your game window — your keys and mouse look are active.";
                _lblKmStatus.ForeColor = Color.Yellow;
            }
            else
            {
                _kmEngine.Stop();
                _kmCanvas.IsPlayMode = false;

                _btnKmTogglePlay.Text = "▶ Start Playing";
                _btnKmTogglePlay.BackColor = Color.FromArgb(16, 185, 129); // Green
                _lblKmStatus.Text = "Select any control to change its key, drag to move it, or click 'Start Playing'.";
                _lblKmStatus.ForeColor = Color.FromArgb(120, 220, 255);
            }
        }

        private bool BindKeyToSelected(Keys key)
        {
            if (_kmCanvas.SelectedItem == null) return false;
            if (_kmCanvas.SelectedItem.Type == KeyBindType.DPad) return false;

            _isRebindingKey = false;

            if (_kmCanvas.SelectedItem.Type == KeyBindType.MouseLock)
            {
                _kmCanvas.SelectedItem.MouseLockToggleKey = key;
            }
            else
            {
                _kmCanvas.SelectedItem.TriggerKey = key;
            }

            _btnRebindKey.BackColor = Color.FromArgb(40, 40, 56);
            KmCanvas_OnSelectionChanged(_kmCanvas.SelectedItem);
            _kmCanvas.Invalidate();
            UpdateKeyBindList();
            _lblKmStatus.Text = string.Format("✓ Assigned [{0}] to [{1}]!", _kmCanvas.SelectedItem.Name, key);
            return true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_pageKeyMapper.Visible)
            {
                Keys key = keyData & Keys.KeyCode;

                // Allow Alt+F4 to close window normally
                if (key == Keys.F4 && (keyData & Keys.Alt) == Keys.Alt)
                {
                    return base.ProcessCmdKey(ref msg, keyData);
                }

                // In Play Mode, prevent WinForms buttons/controls from eating Space/Enter/Arrows
                if (_kmEngine.IsRunning)
                {
                    return true;
                }

                // In Edit Mode with a focused mapping, bind keys directly (unless typing into duration box)
                if (_kmCanvas.SelectedItem != null)
                {
                    bool editingOtherInput = !_isRebindingKey && (_numDuration.ContainsFocus || _cbKmProfiles.DroppedDown);
                    if (!editingOtherInput && key != Keys.None)
                    {
                        if (!_isRebindingKey && (key == Keys.Delete || key == Keys.Back))
                        {
                            DeleteSelectedKeyBind();
                            return true;
                        }

                        if (!_isRebindingKey && key == Keys.Escape)
                        {
                            _kmCanvas.SelectedItem = null;
                            _lblKmStatus.Text = "Selection cleared. Click a node or add a new mapping.";
                            return true;
                        }

                        if (_kmCanvas.SelectedItem.Type != KeyBindType.DPad)
                        {
                            return BindKeyToSelected(key);
                        }
                    }
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            // Fallback for keys not routed through ProcessCmdKey when Edit Mode has focus
            if (_pageKeyMapper.Visible && !_kmEngine.IsRunning && _kmCanvas.SelectedItem != null)
            {
                bool editingOtherInput = !_isRebindingKey && (_numDuration.ContainsFocus || _cbKmProfiles.DroppedDown);
                if (!editingOtherInput)
                {
                    if (!_isRebindingKey && (e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back))
                    {
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        DeleteSelectedKeyBind();
                        return;
                    }
                    if (_kmCanvas.SelectedItem.Type != KeyBindType.DPad)
                    {
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        BindKeyToSelected(e.KeyCode);
                        return;
                    }
                }
            }

            // In Play Mode, only use Form KeyDown if GlobalHook failed to install (avoids double-triggering)
            if (_pageKeyMapper.Visible && _kmEngine.IsRunning && !GlobalHook.IsKeyboardHooked)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                _kmEngine.ProcessKeyDown(e.KeyCode);
            }
        }

        private void MainForm_KeyUp(object sender, KeyEventArgs e)
        {
            if (_pageKeyMapper.Visible && _kmEngine.IsRunning && !GlobalHook.IsKeyboardHooked)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                _kmEngine.ProcessKeyUp(e.KeyCode);
            }
        }

        private readonly Dictionary<string, string> _savedProfileFiles = new Dictionary<string, string>();

        private string GetProfilesDirectory()
        {
            string exeDir = Path.GetDirectoryName(typeof(MainForm).Assembly.Location);
            if (!string.IsNullOrEmpty(exeDir))
            {
                string localDir = Path.Combine(exeDir, "profiles");
                try
                {
                    if (!Directory.Exists(localDir)) Directory.CreateDirectory(localDir);
                    return localDir;
                }
                catch { }
            }

            string appDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ASKeyMapper",
                "profiles");
            if (!Directory.Exists(appDataDir)) Directory.CreateDirectory(appDataDir);
            return appDataDir;
        }

        private string SanitizeFileName(string name)
        {
            string clean = name.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                clean = clean.Replace(c, '_');
            }
            return string.IsNullOrEmpty(clean) ? "Profile" : clean;
        }

        private void RefreshProfilesDropdown(string selectEntryName)
        {
            _isUpdatingProfileCombo = true;
            try
            {
                _cbKmProfiles.Items.Clear();
                _savedProfileFiles.Clear();

                string dir = GetProfilesDirectory();
                string[] files = Directory.GetFiles(dir, "*.map");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                foreach (string mapFile in files)
                {
                    KeyProfile loaded = KeyProfile.LoadFromFile(mapFile);
                    string displayName = string.IsNullOrEmpty(loaded.Name)
                        ? Path.GetFileNameWithoutExtension(mapFile)
                        : loaded.Name;

                    if (displayName.StartsWith("[Preset] "))
                        displayName = displayName.Substring("[Preset] ".Length);

                    string uniqueKey = displayName;
                    int suffix = 2;
                    while (_savedProfileFiles.ContainsKey(uniqueKey))
                    {
                        uniqueKey = displayName + " (" + suffix + ")";
                        suffix++;
                    }

                    _savedProfileFiles[uniqueKey] = mapFile;
                    _cbKmProfiles.Items.Add(uniqueKey);
                }

                _cbKmProfiles.Items.Add("[Preset] Empty");
                _cbKmProfiles.Items.Add("[Preset] FPS Game");
                _cbKmProfiles.Items.Add("[Preset] MOBA");

                if (!string.IsNullOrEmpty(selectEntryName) && _cbKmProfiles.Items.Contains(selectEntryName))
                {
                    _cbKmProfiles.SelectedItem = selectEntryName;
                }
                else if (_cbKmProfiles.Items.Count > 0)
                {
                    _cbKmProfiles.SelectedIndex = 0;
                }
            }
            finally
            {
                _isUpdatingProfileCombo = false;
            }
        }

        private void OnProfileDropdownChanged()
        {
            if (_isUpdatingProfileCombo || _cbKmProfiles.SelectedItem == null) return;

            string selected = _cbKmProfiles.SelectedItem.ToString();
            string mapPath;
            if (_savedProfileFiles.TryGetValue(selected, out mapPath))
            {
                ApplyLoadedProfile(mapPath);
                if (_btnKmDeleteProfile != null) _btnKmDeleteProfile.Enabled = true;
            }
            else if (selected.StartsWith("[Preset] "))
            {
                LoadBuiltInPreset(selected.Substring("[Preset] ".Length));
                if (_btnKmDeleteProfile != null) _btnKmDeleteProfile.Enabled = false;
            }
        }

        private void ApplyLoadedProfile(string mapPath)
        {
            _activeProfile = KeyProfile.LoadFromFile(mapPath);
            _kmCanvas.Profile = _activeProfile;
            UpdateKeyBindList();

            string imgPath = _activeProfile.ResolveScreenshotPath(mapPath);
            bool loadedImg = false;
            if (!string.IsNullOrEmpty(imgPath))
            {
                Bitmap bmp = KeyProfile.LoadBitmapUnlocked(imgPath);
                if (bmp != null)
                {
                    var oldKm = _kmCanvas.CurrentImage;
                    _kmCanvas.CurrentImage = bmp;
                    if (oldKm != null) oldKm.Dispose();
                    loadedImg = true;
                }
            }

            _kmCanvas.Invalidate();
            if (_lblKmStatus != null)
            {
                _lblKmStatus.Text = string.Format("Loaded profile [{0}] ({1} mappings{2}).",
                    _activeProfile.Name,
                    _activeProfile.Items.Count,
                    loadedImg ? " + saved screenshot" : "");
            }
        }

        private string PromptProfileName(string defaultName)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "Save Game Profile";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.ClientSize = new Size(380, 145);
                dlg.BackColor = Color.FromArgb(26, 26, 36);
                dlg.ForeColor = Color.White;

                Label lbl = new Label
                {
                    Text = "Give your profile a name (saves controls + game screenshot):",
                    Location = new Point(16, 16),
                    Width = 348,
                    ForeColor = Color.LightGray
                };

                TextBox txt = new TextBox
                {
                    Text = defaultName ?? "MyGame",
                    Location = new Point(16, 45),
                    Width = 348,
                    BackColor = Color.FromArgb(38, 38, 52),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Segoe UI", 10.5f)
                };
                txt.SelectAll();

                Button btnOk = CreateAccentButton("💾 Save Profile", 125, 34);
                btnOk.Location = new Point(140, 92);
                btnOk.DialogResult = DialogResult.OK;

                Button btnCancel = CreateButton("Cancel", 90, 34);
                btnCancel.Location = new Point(274, 92);
                btnCancel.DialogResult = DialogResult.Cancel;

                dlg.Controls.Add(lbl);
                dlg.Controls.Add(txt);
                dlg.Controls.Add(btnOk);
                dlg.Controls.Add(btnCancel);
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    string entered = txt.Text.Trim();
                    return string.IsNullOrEmpty(entered) ? null : entered;
                }
            }
            return null;
        }

        private void SaveCurrentProfile()
        {
            string defaultName = (_activeProfile != null && !string.IsNullOrEmpty(_activeProfile.Name))
                ? _activeProfile.Name
                : "MyGame";
            if (defaultName == "Empty" || defaultName == "Default") defaultName = "MyGame";

            string enteredName = PromptProfileName(defaultName);
            if (string.IsNullOrEmpty(enteredName)) return;

            string dir = GetProfilesDirectory();
            string safeBase = SanitizeFileName(enteredName);
            string mapPath = Path.Combine(dir, safeBase + ".map");
            string pngName = safeBase + ".png";
            string pngPath = Path.Combine(dir, pngName);

            _activeProfile.Name = enteredName;

            bool savedImage = false;
            if (_kmCanvas.CurrentImage != null)
            {
                using (Bitmap clone = new Bitmap(_kmCanvas.CurrentImage))
                {
                    clone.Save(pngPath, System.Drawing.Imaging.ImageFormat.Png);
                }
                _activeProfile.ScreenshotFile = pngName;
                savedImage = true;
            }
            else
            {
                _activeProfile.ScreenshotFile = "";
            }

            _activeProfile.SaveToFile(mapPath);
            RefreshProfilesDropdown(enteredName);
            if (_btnKmDeleteProfile != null) _btnKmDeleteProfile.Enabled = true;

            _lblKmStatus.Text = string.Format("✓ Saved profile [{0}] ({1} mappings{2})!",
                enteredName,
                _activeProfile.Items.Count,
                savedImage ? " + screenshot" : "");
        }

        private void LoadProfileFromFile()
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Filter = "Key Mapping Profiles (*.map)|*.map|All Files (*.*)|*.*";
                ofd.InitialDirectory = GetProfilesDirectory();

                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    ApplyLoadedProfile(ofd.FileName);
                    string loadedName = _activeProfile.Name;
                    RefreshProfilesDropdown(loadedName);
                }
            }
        }

        private void DeleteCurrentProfile()
        {
            if (_cbKmProfiles.SelectedItem == null) return;
            string selected = _cbKmProfiles.SelectedItem.ToString();
            string mapPath;
            if (!_savedProfileFiles.TryGetValue(selected, out mapPath)) return;

            if (MessageBox.Show("Delete saved profile '" + selected + "'?", "Confirm Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            try
            {
                string imgPath = _activeProfile != null ? _activeProfile.ResolveScreenshotPath(mapPath) : Path.ChangeExtension(mapPath, ".png");
                if (File.Exists(mapPath)) File.Delete(mapPath);
                if (!string.IsNullOrEmpty(imgPath) && File.Exists(imgPath)) File.Delete(imgPath);
            }
            catch { }

            RefreshProfilesDropdown(null);
            OnProfileDropdownChanged();
            _lblKmStatus.Text = "Deleted profile '" + selected + "'.";
        }

        private void LoadBuiltInPreset(string name)
        {
            _activeProfile = new KeyProfile { Name = name };

            // Smart game presets with normalized relative coordinates (0.0 to 1.0)
            if (name == "FPS Game")
            {
                // WASD Movement Joystick (Bottom Left)
                _activeProfile.Items.Add(new KeyBindItem { Name = "Move", Type = KeyBindType.DPad, RelX = 0.16f, RelY = 0.72f, DPadRadiusRel = 0.11f });
                // Left Mouse Click: Shoot (works when Mouse Lock is active)
                _activeProfile.Items.Add(new KeyBindItem { Name = "Shoot", Type = KeyBindType.Click, TriggerKey = Keys.LButton, RelX = 0.88f, RelY = 0.68f });
                // Space: Jump Click (Bottom Right)
                _activeProfile.Items.Add(new KeyBindItem { Name = "Jump", Type = KeyBindType.Click, TriggerKey = Keys.Space, RelX = 0.85f, RelY = 0.82f });
                // R: Reload
                _activeProfile.Items.Add(new KeyBindItem { Name = "Reload", Type = KeyBindType.Click, TriggerKey = Keys.R, RelX = 0.76f, RelY = 0.82f });
                // F1: Mouse Lock Aim Camera (Center Right screen)
                _activeProfile.Items.Add(new KeyBindItem { Name = "Aim Lock", Type = KeyBindType.MouseLock, MouseLockToggleKey = Keys.F1, RelX = 0.65f, RelY = 0.45f, Sensitivity = 1.0f });
            }
            else if (name == "MOBA")
            {
                _activeProfile.Items.Add(new KeyBindItem { Name = "Skill 1", Type = KeyBindType.Click, TriggerKey = Keys.Q, RelX = 0.72f, RelY = 0.80f });
                _activeProfile.Items.Add(new KeyBindItem { Name = "Skill 2", Type = KeyBindType.Click, TriggerKey = Keys.W, RelX = 0.78f, RelY = 0.70f });
                _activeProfile.Items.Add(new KeyBindItem { Name = "Skill 3", Type = KeyBindType.Click, TriggerKey = Keys.E, RelX = 0.85f, RelY = 0.64f });
                _activeProfile.Items.Add(new KeyBindItem { Name = "Ult (Hold)", Type = KeyBindType.LongClick, TriggerKey = Keys.R, RelX = 0.92f, RelY = 0.60f, DurationMs = 1000 });
                _activeProfile.Items.Add(new KeyBindItem { Name = "Flash Dash", Type = KeyBindType.Swipe, TriggerKey = Keys.D, RelX = 0.80f, RelY = 0.85f, EndRelX = 0.92f, EndRelY = 0.85f, DurationMs = 120 });
            }

            _kmCanvas.Profile = _activeProfile;
            _kmCanvas.Invalidate();
            UpdateKeyBindList();
            if (_lblKmStatus != null) _lblKmStatus.Text = "Preset loaded: " + name;
        }
    }
}
