using CcnMicApp.Audio;
using CcnMicApp.Services;
using CcnMicApp.Video;
using Microsoft.Win32;
using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CcnMicApp
{
    public partial class Form1 : Form
    {
        // Renk Paleti (#030508 & #f97316)
        private static readonly Color BgDark = ColorTranslator.FromHtml("#030508");
        private static readonly Color SurfaceDark = ColorTranslator.FromHtml("#0c1017");
        private static readonly Color BorderDark = ColorTranslator.FromHtml("#1e2633");
        private static readonly Color AccentOrange = ColorTranslator.FromHtml("#f97316");
        private static readonly Color AccentOrangeHover = ColorTranslator.FromHtml("#ea580c");
        private static readonly Color TextPrimary = Color.FromArgb(245, 247, 250);
        private static readonly Color TextMuted = Color.FromArgb(148, 163, 184);

        private readonly MicStreamCoordinator _coordinator = new();
        private readonly SoftcamOutput _virtualCamera = new();

        // Sol Panel Kontrolleri
        private Button _btnModeWifi = null!;
        private Button _btnModeUsb = null!;
        private Label _lblEndpoint = null!;
        private Button _btnCopyEndpoint = null!;
        private TextBox _txtPort = null!;

        private CheckBox _chkEnableCamera = null!;
        private Button _btnRotateCam = null!;
        private Panel _camFrame = null!;
        private Panel _camResizeBar = null!;
        private PictureBox _picCameraPreview = null!;
        private Label _lblCameraPlaceholder = null!;

        private ComboBox _cmbDevices = null!;
        private Panel _pnlVuMeter = null!;

        // Gelişmiş Ayarlar (Video & Ses Ayrı)
        private Button _btnAdvancedToggle = null!;
        private Panel _pnlAdvancedContainer = null!;
        private ComboBox _cmbResolution = null!;
        private ComboBox _cmbFps = null!;
        private CheckBox _chkNoiseGate = null!;
        private TrackBar _trkThreshold = null!;
        private Label _lblThresholdValue = null!;

        private Button _btnToggle = null!;

        // Sağ Panel Kontrolleri
        private Label _lblStatusBadge = null!;
        private Label _lblStatusDetail = null!;

        // Durum ve VU Meter
        private float _audioLevel;
        private readonly System.Windows.Forms.Timer _vuTimer = new() { Interval = 30 };
        private bool _isRunning;
        private bool _isUsbMode;
        private bool _suppressCamSync;
        private int _activePort = 8765;
        private int _cameraRotation; // 0, 90, 180, 270
        private int _isPaintingFrame;

        public bool CameraEnabled => _chkEnableCamera.Checked;


        private NotifyIcon _trayIcon = null!;
        private bool _forceExit;

        public Form1()
        {
            InitializeComponent();
            SetWindowIcon();
            BuildUi();
            SetupSystemTray();
            EnsureAutoStartEnabled();

            _coordinator.StatusChanged += OnStatusChanged;
            _coordinator.AudioLevelChanged += OnAudioLevelChanged;

            _coordinator.ControlMessageReceived += msg =>
            {
                if (msg is "cam:1" or "cam:0")
                {
                    bool enabled = msg == "cam:1";
                    BeginInvoke(() =>
                    {
                        _suppressCamSync = true;
                        _chkEnableCamera.Checked = enabled;
                        _suppressCamSync = false;
                    });
                }
            };

            _coordinator.VideoFrameReceived += frameBytes =>
            {
                if (!_isRunning || !CameraEnabled) return;

                if (Interlocked.Exchange(ref _isPaintingFrame, 1) == 1)
                    return;

                try
                {
                    using var ms = new MemoryStream(frameBytes);
                    using var temp = Image.FromStream(ms);
                    var bmp = new Bitmap(temp);
                    UpdateCameraFrame(bmp);
                }
                catch
                {
                    Interlocked.Exchange(ref _isPaintingFrame, 0);
                }
            };

            _vuTimer.Tick += (_, _) =>
            {
                if (_audioLevel > 0.005f)
                {
                    _audioLevel *= 0.80f;
                    _pnlVuMeter.Invalidate();
                }
                else if (_audioLevel > 0f)
                {
                    _audioLevel = 0f;
                    _pnlVuMeter.Invalidate();
                }
            };
            _vuTimer.Start();

            Load += Form1_Load;
            FormClosing += Form1_FormClosing;
        }


        private void SetupSystemTray()
        {
            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Göster", null, (_, _) => RestoreFromTray());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Çıkış", null, (_, _) =>
            {
                _forceExit = true;
                Application.Exit();
            });

            _trayIcon = new NotifyIcon
            {
                Text = "CcnTecMic&Cam",
                Icon = Icon ?? SystemIcons.Application,
                ContextMenuStrip = trayMenu,
                Visible = true
            };
            _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
        }

        private void RestoreFromTray()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private static void EnsureAutoStartEnabled()
        {
            try
            {
                const string runKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
                using var key = Registry.CurrentUser.OpenSubKey(runKeyPath, writable: true);
                string? exePath = Environment.ProcessPath;
                if (key != null && !string.IsNullOrWhiteSpace(exePath))
                {
                    key.SetValue("CcnTecMicAndCam", $"\"{exePath}\" --minimized");
                }
            }
            catch { }
        }

        private void SetWindowIcon()
        {
            try
            {
                string logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "ccnteclogo.png");
                if (File.Exists(logoPath))
                {
                    using var bmp = new Bitmap(logoPath);
                    Icon = Icon.FromHandle(bmp.GetHicon());
                }
            }
            catch { }
        }

        private void BuildUi()
        {
            Text = "CCNTEC — Mic & Cam Studio";
            Size = new Size(980, 680);
            MinimumSize = new Size(920, 620);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgDark;
            ForeColor = TextPrimary;
            Font = new Font("Segoe UI", 9.5F);
            DoubleBuffered = true;

            var rootLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = BgDark,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55F));
            rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45F));

            rootLayout.Controls.Add(BuildLeftPanel(), 0, 0);
            rootLayout.Controls.Add(BuildRightPanel(), 1, 0);

            Controls.Add(rootLayout);
        }

        private Panel BuildLeftPanel()
        {
            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = BgDark,
                Padding = new Padding(22, 18, 18, 22)
            };

            const int contentWidth = 440;

            // 1. Bağlantı Modu
            var lblMode = CreateSectionLabel("BAĞLANTI MODU");

            var modeRow = new Panel
            {
                Size = new Size(contentWidth, 36),
                Margin = new Padding(0, 0, 0, 10)
            };

            _btnModeWifi = CreateModeButton("Wi-Fi (LAN)", new Point(0, 0), new Size(215, 34), active: true);
            _btnModeUsb = CreateModeButton("USB (ADB Kablo)", new Point(225, 0), new Size(215, 34), active: false);
            _btnModeWifi.Click += (_, _) => SetConnectionMode(usbMode: false);
            _btnModeUsb.Click += (_, _) => SetConnectionMode(usbMode: true);
            modeRow.Controls.AddRange(new Control[] { _btnModeWifi, _btnModeUsb });

            // 2. Endpoint & Port
            var endpointCard = new Panel
            {
                Size = new Size(contentWidth, 44),
                BackColor = SurfaceDark,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 14)
            };

            _lblEndpoint = new Label
            {
                Text = $"ws://{_coordinator.LocalIp}:8765",
                ForeColor = AccentOrange,
                Font = new Font("Consolas", 10F, FontStyle.Bold),
                Location = new Point(10, 12),
                AutoSize = true
            };

            _txtPort = new TextBox
            {
                Text = "8765",
                Location = new Point(288, 10),
                Size = new Size(64, 24),
                BackColor = BgDark,
                ForeColor = TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = HorizontalAlignment.Center
            };
            _txtPort.TextChanged += (_, _) => UpdateEndpointPreview();

            _btnCopyEndpoint = new Button
            {
                Text = "Kopyala",
                Location = new Point(360, 8),
                Size = new Size(70, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = BorderDark,
                ForeColor = TextPrimary,
                Cursor = Cursors.Hand
            };
            _btnCopyEndpoint.FlatAppearance.BorderSize = 0;
            _btnCopyEndpoint.Click += (_, _) =>
            {
                Clipboard.SetText(_lblEndpoint.Text);
                OnStatusChanged("Bağlantı adresi kopyalandı.");
            };
            endpointCard.Controls.AddRange(new Control[] { _lblEndpoint, _txtPort, _btnCopyEndpoint });

            // 3. Kamera Başlığı & Boyutlandırılabilir Önizleme
            var camHeaderRow = new Panel
            {
                Size = new Size(contentWidth, 28),
                Margin = new Padding(0, 0, 0, 6)
            };

            var lblCamTitle = new Label
            {
                Text = "KAMERA ÖNİZLEME",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Location = new Point(0, 6),
                AutoSize = true
            };

            _btnRotateCam = new Button
            {
                Text = "↻ Çevir",
                Location = new Point(130, 1),
                Size = new Size(74, 24),
                FlatStyle = FlatStyle.Flat,
                BackColor = SurfaceDark,
                ForeColor = AccentOrange,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnRotateCam.FlatAppearance.BorderColor = BorderDark;
            _btnRotateCam.Click += (_, _) => _cameraRotation = (_cameraRotation + 90) % 360;

            _chkEnableCamera = new CheckBox
            {
                Text = "Kamera Kullan",
                Checked = true,
                ForeColor = AccentOrange,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(contentWidth - 115, 4),
                Cursor = Cursors.Hand
            };
            _chkEnableCamera.CheckedChanged += (_, _) =>
            {
                bool on = _chkEnableCamera.Checked;
                _camFrame.Visible = on;
                _camResizeBar.Visible = on;
                _btnRotateCam.Enabled = on;
                _cmbFps.Enabled = on;
                _cmbResolution.Enabled = on;

                if (!on) ClearCameraPreview();

                if (!_suppressCamSync && _isRunning)
                {
                    _coordinator.SendCameraCommand(on);
                }
            };
            camHeaderRow.Controls.AddRange(new Control[] { lblCamTitle, _btnRotateCam, _chkEnableCamera });

            _camFrame = new Panel
            {
                Size = new Size(contentWidth, 180),
                BackColor = SurfaceDark,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0)
            };

            _picCameraPreview = new PictureBox
            {
                Dock = DockStyle.Fill,
                BackColor = SurfaceDark,
                SizeMode = PictureBoxSizeMode.Zoom
            };

            _lblCameraPlaceholder = new Label
            {
                Text = "Kamera akışı bekleniyor...",
                ForeColor = TextMuted,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter
            };
            _picCameraPreview.Controls.Add(_lblCameraPlaceholder);
            _camFrame.Controls.Add(_picCameraPreview);

            // Sürükleyerek Kamera Boyutlandırma Çubuğu
            _camResizeBar = new Panel
            {
                Size = new Size(contentWidth, 7),
                BackColor = BorderDark,
                Cursor = Cursors.SizeNS,
                Margin = new Padding(0, 0, 0, 14)
            };
            bool resizingCam = false;
            int resizeStartY = 0;
            int startHeight = 0;

            _camResizeBar.MouseEnter += (_, _) => _camResizeBar.BackColor = AccentOrange;
            _camResizeBar.MouseLeave += (_, _) => { if (!resizingCam) _camResizeBar.BackColor = BorderDark; };
            _camResizeBar.MouseDown += (_, _) =>
            {
                resizingCam = true;
                resizeStartY = Cursor.Position.Y;
                startHeight = _camFrame.Height;
                _camResizeBar.BackColor = AccentOrange;
            };
            _camResizeBar.MouseMove += (_, _) =>
            {
                if (!resizingCam) return;
                int delta = Cursor.Position.Y - resizeStartY;
                _camFrame.Height = Math.Clamp(startHeight + delta, 100, 420);
            };
            _camResizeBar.MouseUp += (_, _) =>
            {
                resizingCam = false;
                _camResizeBar.BackColor = BorderDark;
            };

            // 4. Mikrofon & Turuncu Ses Seviyesi (VU Meter)
            var lblMicTitle = CreateSectionLabel("MİKROFON ÇIKIŞI VE SES SEVİYESİ");

            _cmbDevices = new ComboBox
            {
                Size = new Size(contentWidth, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = SurfaceDark,
                ForeColor = TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 0, 0, 8)
            };

            _pnlVuMeter = new Panel
            {
                Size = new Size(contentWidth, 12),
                BackColor = SurfaceDark,
                Margin = new Padding(0, 0, 0, 14)
            };
            typeof(Panel).InvokeMember(
                "DoubleBuffered",
                System.Reflection.BindingFlags.SetProperty | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, _pnlVuMeter, new object[] { true });

            _pnlVuMeter.Paint += (_, e) =>
            {
                using var borderPen = new Pen(BorderDark);
                e.Graphics.DrawRectangle(borderPen, 0, 0, _pnlVuMeter.Width - 1, _pnlVuMeter.Height - 1);

                float visualLevel = Math.Min(1f, _audioLevel * 1.8f);
                int fillWidth = (int)((_pnlVuMeter.Width - 2) * visualLevel);
                if (fillWidth > 0)
                {
                    using var brush = new SolidBrush(AccentOrange);
                    e.Graphics.FillRectangle(brush, 1, 1, fillWidth, _pnlVuMeter.Height - 2);
                }
            };

            // 5. Gelişmiş Ayarlar (Video ve Ses Ayrı Ayrı)
            _btnAdvancedToggle = new Button
            {
                Text = "▼  GELİŞMİŞ AYARLAR (VİDEO & SES)",
                Size = new Size(contentWidth, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = SurfaceDark,
                ForeColor = AccentOrange,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 0, 6)
            };
            _btnAdvancedToggle.FlatAppearance.BorderColor = BorderDark;

            var btnInstallCam = new Button
            {
                Text = "Sanal Kamera Kur",
                Location = new Point(contentWidth - 135, 6),
                Size = new Size(122, 24),
                FlatStyle = FlatStyle.Flat,
                BackColor = BgDark,
                ForeColor = AccentOrange,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnInstallCam.FlatAppearance.BorderColor = BorderDark;
            btnInstallCam.Click += async (_, _) =>
            {
                var res = await SoftcamOutput.RegisterDriverAsync();
                MessageBox.Show(res.Message, "CCNTEC Virtual Camera", MessageBoxButtons.OK,
                    res.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            };

            _pnlAdvancedContainer = new Panel
            {
                Size = new Size(contentWidth, 200),
                BackColor = BgDark,
                Visible = false,
                Margin = new Padding(0, 0, 0, 12)
            };

            _btnAdvancedToggle.Click += (_, _) =>
            {
                _pnlAdvancedContainer.Visible = !_pnlAdvancedContainer.Visible;
                _btnAdvancedToggle.Text = _pnlAdvancedContainer.Visible
                    ? "▲  GELİŞMİŞ AYARLAR (VİDEO & SES)"
                    : "▼  GELİŞMİŞ AYARLAR (VİDEO & SES)";
            };

            // 5A. Video Ayarları Kartı
            var videoCard = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(contentWidth, 82),
                BackColor = SurfaceDark,
                BorderStyle = BorderStyle.FixedSingle
            };

            var lblAdvVideo = new Label
            {
                Text = "VİDEO AYARLARI",
                ForeColor = AccentOrange,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Location = new Point(12, 10),
                AutoSize = true
            };

            var lblRes = new Label
            {
                Text = "Çözünürlük:",
                ForeColor = TextMuted,
                Location = new Point(12, 42),
                AutoSize = true
            };

            _cmbResolution = new ComboBox
            {
                Location = new Point(92, 38),
                Size = new Size(105, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = BgDark,
                ForeColor = TextPrimary,
                FlatStyle = FlatStyle.Flat
            };
            _cmbResolution.Items.AddRange(new object[] { "360p", "480p", "720p", "1080p" });
            _cmbResolution.SelectedIndex = 1; // 480p
            _cmbResolution.SelectedIndexChanged += (_, _) =>
            {
                if (_isRunning && _cmbResolution.SelectedItem is string res)
                    _coordinator.SendResolutionCommand(res);
            };

            var lblFps = new Label
            {
                Text = "Kare Hızı:",
                ForeColor = TextMuted,
                Location = new Point(225, 42),
                AutoSize = true
            };

            _cmbFps = new ComboBox
            {
                Location = new Point(295, 38),
                Size = new Size(105, 24),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = BgDark,
                ForeColor = TextPrimary,
                FlatStyle = FlatStyle.Flat
            };
            _cmbFps.Items.AddRange(new object[] { "24 FPS", "30 FPS", "60 FPS" });
            _cmbFps.SelectedIndex = 1; // 30 FPS
            _cmbFps.SelectedIndexChanged += (_, _) =>
            {
                if (!_isRunning) return;
                int fps = _cmbFps.SelectedIndex switch { 0 => 24, 2 => 60, _ => 30 };
                _coordinator.SendFpsCommand(fps);
            };

            videoCard.Controls.AddRange(new Control[] { lblAdvVideo, btnInstallCam, lblRes, _cmbResolution, lblFps, _cmbFps });

            // 5B. Ses Ayarları Kartı
            var audioCard = new Panel
            {
                Location = new Point(0, 92),
                Size = new Size(contentWidth, 102),
                BackColor = SurfaceDark,
                BorderStyle = BorderStyle.FixedSingle
            };

            var lblAdvAudio = new Label
            {
                Text = "SES AYARLARI",
                ForeColor = AccentOrange,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Location = new Point(12, 10),
                AutoSize = true
            };

            _chkNoiseGate = new CheckBox
            {
                Text = "Noise Gate (Klavye / Dış Ses Kesici)",
                Location = new Point(12, 32),
                AutoSize = true,
                ForeColor = TextPrimary
            };
            _chkNoiseGate.CheckedChanged += (_, _) =>
            {
                _coordinator.NoiseGateEnabled = _chkNoiseGate.Checked;
                _trkThreshold.Enabled = _chkNoiseGate.Checked;
            };

            _trkThreshold = new TrackBar
            {
                Location = new Point(10, 60),
                Size = new Size(365, 32),
                Minimum = 5,
                Maximum = 100,
                Value = 25,
                TickFrequency = 10,
                Enabled = false,
                BackColor = SurfaceDark
            };

            _lblThresholdValue = new Label
            {
                Text = "25%",
                Location = new Point(382, 66),
                AutoSize = true,
                ForeColor = AccentOrange,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            _trkThreshold.Scroll += (_, _) =>
            {
                _coordinator.NoiseGateThreshold = _trkThreshold.Value / 1000f;
                _lblThresholdValue.Text = $"{_trkThreshold.Value}%";
            };

            audioCard.Controls.AddRange(new Control[] { lblAdvAudio, _chkNoiseGate, _trkThreshold, _lblThresholdValue });
            _pnlAdvancedContainer.Controls.AddRange(new Control[] { videoCard, audioCard });

            // 6. Ana Başlat / Durdur Butonu
            _btnToggle = new Button
            {
                Text = "SUNUCUYU BAŞLAT",
                Size = new Size(contentWidth, 44),
                FlatStyle = FlatStyle.Flat,
                BackColor = AccentOrange,
                ForeColor = BgDark,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 6, 0, 10)
            };
            _btnToggle.FlatAppearance.BorderSize = 0;
            _btnToggle.FlatAppearance.MouseOverBackColor = AccentOrangeHover;
            _btnToggle.Click += OnToggleClick;

            flow.Controls.AddRange(new Control[]
            {
                lblMode, modeRow,
                endpointCard,
                camHeaderRow, _camFrame, _camResizeBar,
                lblMicTitle, _cmbDevices, _pnlVuMeter,
                _btnAdvancedToggle, _pnlAdvancedContainer,
                _btnToggle
            });

            return flow;
        }

        private Panel BuildRightPanel()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = SurfaceDark,
                Padding = new Padding(24)
            };

            var divider = new Panel
            {
                Dock = DockStyle.Left,
                Width = 1,
                BackColor = BorderDark
            };
            panel.Controls.Add(divider);

            var centerContainer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Color.Transparent
            };
            centerContainer.RowStyles.Add(new RowStyle(SizeType.Percent, 36F));
            centerContainer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            centerContainer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            centerContainer.RowStyles.Add(new RowStyle(SizeType.Percent, 64F));

            var brandFlow = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Anchor = AnchorStyles.None,
                BackColor = Color.Transparent
            };

            var picLogo = new PictureBox
            {
                Size = new Size(64, 64),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 14, 0)
            };

            string logoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "ccnteclogo.png");
            if (File.Exists(logoPath))
            {
                picLogo.Image = Image.FromFile(logoPath);
            }

            var titleStack = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Margin = new Padding(0, 8, 0, 0),
                BackColor = Color.Transparent
            };

            var lblBrandMain = new Label
            {
                Text = "CCNTEC",
                ForeColor = TextPrimary,
                Font = new Font("Segoe UI", 20F, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(0)
            };

            var lblBrandSub = new Label
            {
                Text = "SOFTWARE",
                ForeColor = AccentOrange,
                Font = new Font("Segoe UI", 10.5F, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(2, -4, 0, 0)
            };

            titleStack.Controls.Add(lblBrandMain);
            titleStack.Controls.Add(lblBrandSub);

            brandFlow.Controls.Add(picLogo);
            brandFlow.Controls.Add(titleStack);

            var statusBox = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.TopDown,
                Anchor = AnchorStyles.None,
                Margin = new Padding(0, 28, 0, 0),
                BackColor = Color.Transparent
            };

            _lblStatusBadge = new Label
            {
                Text = "● HAZIR",
                ForeColor = AccentOrange,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                AutoSize = true,
                Anchor = AnchorStyles.None
            };

            _lblStatusDetail = new Label
            {
                Text = "Bağlantı modu seçip sunucuyu başlatın.",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 9F),
                AutoSize = true,
                MaximumSize = new Size(340, 0),
                TextAlign = ContentAlignment.MiddleCenter,
                Margin = new Padding(0, 8, 0, 0),
                Anchor = AnchorStyles.None
            };

            statusBox.Controls.Add(_lblStatusBadge);
            statusBox.Controls.Add(_lblStatusDetail);

            centerContainer.Controls.Add(brandFlow, 0, 1);
            centerContainer.Controls.Add(statusBox, 0, 2);

            var lblVersion = new Label
            {
                Text = "version 1.0",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8F),
                AutoSize = true,
                BackColor = Color.Transparent
            };

            panel.Resize += (_, _) =>
            {
                lblVersion.Location = new Point(
                    panel.ClientSize.Width - lblVersion.Width - 14,
                    panel.ClientSize.Height - lblVersion.Height - 10
                );
            };
            panel.Controls.Add(lblVersion);
            lblVersion.BringToFront();

            panel.Controls.Add(centerContainer);
            return panel;
        }

        private static Label CreateSectionLabel(string text) => new()
        {
            Text = text,
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8F, FontStyle.Bold),
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6)
        };

        private Button CreateModeButton(string text, Point location, Size size, bool active)
        {
            var btn = new Button
            {
                Text = text,
                Location = location,
                Size = size,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            ApplyModeButtonStyle(btn, active);
            return btn;
        }

        private void ApplyModeButtonStyle(Button btn, bool active)
        {
            btn.BackColor = active ? AccentOrange : SurfaceDark;
            btn.ForeColor = active ? BgDark : TextMuted;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = active ? AccentOrange : BorderDark;
        }

        private void SetConnectionMode(bool usbMode)
        {
            if (_isRunning) return;

            _isUsbMode = usbMode;
            ApplyModeButtonStyle(_btnModeWifi, !usbMode);
            ApplyModeButtonStyle(_btnModeUsb, usbMode);
            UpdateEndpointPreview();

            OnStatusChanged(usbMode
                ? "USB modu seçildi (Başlatınca ADB tüneli açılır)."
                : "Wi-Fi modu seçildi.");
        }

        private void OnAudioLevelChanged(float level)
        {
            if (level > _audioLevel)
                _audioLevel = level;
        }

        private async void Form1_Load(object? sender, EventArgs e)
        {
            LoadAudioDevices();
            UpdateEndpointPreview();
            await EnsureVbCableInstalledAsync();

            if (Environment.GetCommandLineArgs().Contains("--minimized"))
            {
                BeginInvoke(() =>
                {
                    Hide();
                    ShowInTaskbar = false;
                });
            }
        }

        private void LoadAudioDevices()
        {
            _cmbDevices.Items.Clear();
            var devices = _coordinator.GetAudioDevices();
            foreach (var device in devices)
            {
                _cmbDevices.Items.Add(device);
            }

            if (_cmbDevices.Items.Count == 0) return;

            var cableIndex = _coordinator.AutoDetectCableDevice();
            if (cableIndex.HasValue)
            {
                for (int i = 0; i < _cmbDevices.Items.Count; i++)
                {
                    if (_cmbDevices.Items[i] is AudioDeviceItem item && item.DeviceNumber == cableIndex.Value)
                    {
                        _cmbDevices.SelectedIndex = i;
                        return;
                    }
                }
            }

            _cmbDevices.SelectedIndex = 0;
        }

        private void UpdateEndpointPreview()
        {
            var portText = string.IsNullOrWhiteSpace(_txtPort.Text) ? "8765" : _txtPort.Text.Trim();
            var host = _isUsbMode ? "127.0.0.1" : _coordinator.LocalIp;
            _lblEndpoint.Text = $"ws://{host}:{portText}";
        }

        private async void OnToggleClick(object? sender, EventArgs e)
        {
            try
            {
                if (!_isRunning)
                {
                    if (!int.TryParse(_txtPort.Text.Trim(), out int port) || port is < 1024 or > 65535)
                    {
                        MessageBox.Show("Geçerli bir port girin (1024-65535).", "Geçersiz Port", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    if (_cmbDevices.SelectedItem is not AudioDeviceItem selectedDevice)
                    {
                        MessageBox.Show("Lütfen bir ses çıkış cihazı seçin.", "Cihaz Seçilmedi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    _btnToggle.Enabled = false;

                    if (_isUsbMode)
                    {
                        OnStatusChanged("USB (ADB) tüneli kuruluyor...");
                        var adbResult = await AdbUsbHelper.EnableReverseAsync(port);
                        if (!adbResult.Success)
                        {
                            MessageBox.Show(adbResult.Message, "USB Bağlantı Hatası", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            OnStatusChanged("USB bağlantısı kurulamadı.");
                            _btnToggle.Enabled = true;
                            return;
                        }
                    }

                    _activePort = port;
                    _coordinator.Start(port, selectedDevice.DeviceNumber, _isUsbMode);
                    _virtualCamera.Start(1280, 720, 30f);
                    _isRunning = true;

                    _btnToggle.Text = "SUNUCUYU DURDUR";
                    _btnToggle.BackColor = Color.FromArgb(220, 38, 38);
                    _btnToggle.ForeColor = TextPrimary;
                    _txtPort.Enabled = false;
                    _cmbDevices.Enabled = false;
                    _btnModeWifi.Enabled = false;
                    _btnModeUsb.Enabled = false;
                    _lblStatusBadge.Text = _isUsbMode ? "● AKTİF (USB)" : "● AKTİF (WI-FI)";
                    _btnToggle.Enabled = true;
                }
                else
                {
                    _coordinator.Stop();
                    _virtualCamera.Stop();
                    if (_isUsbMode)
                    {
                        await AdbUsbHelper.RemoveReverseAsync(_activePort);
                    }

                    _isRunning = false;
                    _audioLevel = 0f;
                    _pnlVuMeter.Invalidate();

                    _btnToggle.Text = "SUNUCUYU BAŞLAT";
                    _btnToggle.BackColor = AccentOrange;
                    _btnToggle.ForeColor = BgDark;
                    _txtPort.Enabled = true;
                    _cmbDevices.Enabled = true;
                    _btnModeWifi.Enabled = true;
                    _btnModeUsb.Enabled = true;
                    _lblStatusBadge.Text = "● HAZIR";
                    ClearCameraPreview();
                }
            }
            catch (Exception ex)
            {
                _btnToggle.Enabled = true;
                MessageBox.Show($"İşlem başarısız:\n{ex.Message}", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ClearCameraPreview()
        {
            var old = _picCameraPreview.Image;
            _picCameraPreview.Image = null;
            old?.Dispose();
            _lblCameraPlaceholder.Visible = true;
        }

        public void UpdateCameraFrame(Image frame)
        {
            if (!_isRunning || !_chkEnableCamera.Checked)
            {
                frame.Dispose();
                Interlocked.Exchange(ref _isPaintingFrame, 0);
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(() => UpdateCameraFrame(frame));
                return;
            }

            if (_cameraRotation == 90) frame.RotateFlip(RotateFlipType.Rotate90FlipNone);
            else if (_cameraRotation == 180) frame.RotateFlip(RotateFlipType.Rotate180FlipNone);
            else if (_cameraRotation == 270) frame.RotateFlip(RotateFlipType.Rotate270FlipNone);

            if (frame is Bitmap bmpFrame)
            {
                _virtualCamera.SendFrame(bmpFrame);
            }

            _lblCameraPlaceholder.Visible = false;
            var old = _picCameraPreview.Image;
            _picCameraPreview.Image = frame;
            old?.Dispose();

            Interlocked.Exchange(ref _isPaintingFrame, 0);
        }

        private void OnStatusChanged(string status)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => OnStatusChanged(status));
                return;
            }

            _lblStatusDetail.Text = status;
        }

        private void Form1_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (!_forceExit && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                _trayIcon.ShowBalloonTip(1500, "CcnTecMic&Cam", "Uygulama arka planda çalışmaya devam ediyor.", ToolTipIcon.Info);
                return;
            }

            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _vuTimer.Stop();
            _vuTimer.Dispose();
            _coordinator.Dispose();
            _virtualCamera.Dispose();
        }

        private async Task EnsureVbCableInstalledAsync()
        {
            if (_coordinator.AutoDetectCableDevice() != null)
                return;

            var result = MessageBox.Show(
                "Sanal mikrofon (VB-Cable) sistemde bulunamadı.\nDiscord ve Zoom'da kullanabilmek için otomatik kurulsun mu?",
                "CCNTEC - Sürücü Kurulumu",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (result != DialogResult.Yes)
                return;

            _btnToggle.Enabled = false;
            try
            {
                bool installed = await VbCableInstaller.DownloadAndInstallAsync(OnStatusChanged);
                if (installed)
                {
                    OnStatusChanged("Sürücü kuruldu, cihazlar yenileniyor...");
                    await Task.Delay(2500);
                    LoadAudioDevices();
                    OnStatusChanged("Hazır (VB-Cable aktif)");
                }
                else
                {
                    OnStatusChanged("Kurulum başarısız.");
                    MessageBox.Show(
                        "VB-Cable kurulumu tamamlanamadı. Yönetici iznini onayladığınızdan emin olun.",
                        "Kurulum Hatası",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            }
            finally
            {
                _btnToggle.Enabled = true;
            }
        }
    }
}