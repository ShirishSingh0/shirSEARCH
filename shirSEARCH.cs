using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Media;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace shirSEARCH
{
    public class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainWindow());
            }
            catch (Exception ex)
            {
                try
                {
                    File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shirSEARCH.log"), "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] Crash: " + ex.ToString() + Environment.NewLine);
                }
                catch { }
            }
        }
    }

    public class MainWindow : Form
    {
        // --- Windows API P/Invokes ---
        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        public static extern bool BitBlt(IntPtr hObject, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hObjectSource, int nXSrc, int nYSrc, int dwRop);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        // --- Constants ---
        private const int SRCCOPY = 0x00CC0020;
        private const int CAPTUREBLT = 0x40000000;
        private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011; // Stealth recording exclusion

        private static readonly string[] PROVIDERS = new string[]
        {
            "Auto-Detect",
            "Google Gemini",
            "OpenAI",
            "Anthropic Claude",
            "OpenRouter",
            "Groq",
            "Custom (OpenAI-Compatible)"
        };

        // Configuration (loaded from config.json or apikey.txt)
        private string currentApiKey = "";
        private string selectedProvider = "Auto-Detect";
        private string customModel = "";
        private string customBaseUrl = "";

        // Global Key Polling Thread
        private Thread pollerThread;
        private volatile bool isPollerRunning = true;
        private long lastTriggerTicks = 0;
        private bool isProcessing = false;

        // UI / Tray
        private NotifyIcon trayIcon;

        public MainWindow()
        {
            SetProcessDPIAware();
            LoadConfig();
            InitializeStealthTaskbarForm();
            SetupTray();
            StartGlobalKeyPoller();
            LogToFile("shirSEARCH started in Stealth Taskbar Mode. Provider=" + ResolveProvider());
        }

        // --- Provider Helpers ---
        private string ResolveProvider()
        {
            if (!string.IsNullOrEmpty(selectedProvider) && selectedProvider != "Auto-Detect")
            {
                return selectedProvider;
            }
            return DetectProviderFromKey(currentApiKey);
        }

        private static string DetectProviderFromKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "Google Gemini";
            string trimmed = key.Trim();
            if (trimmed.StartsWith("AIza")) return "Google Gemini";
            if (trimmed.StartsWith("sk-ant-")) return "Anthropic Claude";
            if (trimmed.StartsWith("sk-or-")) return "OpenRouter";
            if (trimmed.StartsWith("gsk_")) return "Groq";
            if (trimmed.StartsWith("sk-")) return "OpenAI";
            return "OpenAI";
        }

        private static string GetDefaultModel(string provider)
        {
            switch (provider)
            {
                case "Google Gemini": return "gemini-2.5-flash-lite";
                case "OpenAI": return "gpt-4o-mini";
                case "Anthropic Claude": return "claude-sonnet-4-20250514";
                case "OpenRouter": return "google/gemini-2.5-flash";
                case "Groq": return "meta-llama/llama-4-scout-17b-16e-instruct";
                case "Custom (OpenAI-Compatible)": return "gpt-4o-mini";
                default: return "gemini-2.5-flash-lite";
            }
        }

        private static string GetDefaultBaseUrl(string provider)
        {
            switch (provider)
            {
                case "Google Gemini": return "https://generativelanguage.googleapis.com/v1beta";
                case "OpenAI": return "https://api.openai.com/v1/chat/completions";
                case "Anthropic Claude": return "https://api.anthropic.com/v1/messages";
                case "OpenRouter": return "https://openrouter.ai/api/v1/chat/completions";
                case "Groq": return "https://api.groq.com/openai/v1/chat/completions";
                case "Custom (OpenAI-Compatible)": return "http://localhost:11434/v1/chat/completions";
                default: return "https://api.openai.com/v1/chat/completions";
            }
        }

        private string GetResolvedModel(string provider)
        {
            return string.IsNullOrEmpty(customModel) ? GetDefaultModel(provider) : customModel.Trim();
        }

        private string GetResolvedBaseUrl(string provider)
        {
            return string.IsNullOrEmpty(customBaseUrl) ? GetDefaultBaseUrl(provider) : customBaseUrl.Trim();
        }

        // --- Config Persistence (config.json + legacy apikey.txt) ---
        private string GetApiKeyFilePath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "apikey.txt");
        }

        private string GetConfigJsonPath()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
        }

        private static string ReadJsonStringField(string json, string fieldName)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(fieldName) + "\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
            if (m.Success)
            {
                return UnescapeJson(m.Groups[1].Value);
            }
            return "";
        }

        private void LoadConfig()
        {
            try
            {
                string jsonPath = GetConfigJsonPath();
                if (File.Exists(jsonPath))
                {
                    string json = File.ReadAllText(jsonPath, Encoding.UTF8);
                    currentApiKey = ReadJsonStringField(json, "apiKey").Trim();
                    string prov = ReadJsonStringField(json, "provider").Trim();
                    if (!string.IsNullOrEmpty(prov)) selectedProvider = prov;
                    customModel = ReadJsonStringField(json, "model").Trim();
                    customBaseUrl = ReadJsonStringField(json, "baseUrl").Trim();
                    if (!string.IsNullOrEmpty(currentApiKey))
                    {
                        LogToFile("Loaded config from config.json (provider=" + ResolveProvider() + ")");
                        return;
                    }
                }
            }
            catch { }

            try
            {
                string keyPath = GetApiKeyFilePath();
                if (File.Exists(keyPath))
                {
                    string saved = File.ReadAllText(keyPath, Encoding.UTF8).Trim();
                    if (!string.IsNullOrEmpty(saved))
                    {
                        currentApiKey = saved;
                        selectedProvider = "Auto-Detect";
                        LogToFile("Loaded API key from apikey.txt (detected=" + ResolveProvider() + ")");
                        return;
                    }
                }
            }
            catch { }

            currentApiKey = "";
        }

        private void SaveConfig()
        {
            try
            {
                string json = "{\n" +
                              "  \"apiKey\": \"" + EscapeJson(currentApiKey) + "\",\n" +
                              "  \"provider\": \"" + EscapeJson(selectedProvider) + "\",\n" +
                              "  \"model\": \"" + EscapeJson(customModel) + "\",\n" +
                              "  \"baseUrl\": \"" + EscapeJson(customBaseUrl) + "\"\n" +
                              "}";
                File.WriteAllText(GetConfigJsonPath(), json, Encoding.UTF8);

                if (!string.IsNullOrEmpty(currentApiKey))
                {
                    File.WriteAllText(GetApiKeyFilePath(), currentApiKey, Encoding.UTF8);
                }
                LogToFile("Saved config (provider=" + ResolveProvider() + ", model=" + GetResolvedModel(ResolveProvider()) + ")");
            }
            catch (Exception ex)
            {
                LogToFile("Failed to save config: " + ex.Message);
            }
        }

        private void ShowSettingsDialog()
        {
            using (Form prompt = new Form())
            {
                prompt.Width = 500;
                prompt.Height = 350;
                prompt.FormBorderStyle = FormBorderStyle.FixedDialog;
                prompt.Text = "shirSEARCH - Settings & API Key";
                prompt.StartPosition = FormStartPosition.CenterScreen;
                prompt.BackColor = Color.FromArgb(11, 19, 43);
                prompt.ForeColor = Color.White;
                prompt.MaximizeBox = false;
                prompt.MinimizeBox = false;

                Label headerLabel = new Label()
                {
                    Left = 20,
                    Top = 14,
                    Width = 445,
                    Height = 22,
                    Text = "Multi-Provider AI Setup (Gemini, OpenAI, Claude, OpenRouter, Groq, Custom)",
                    ForeColor = Color.FromArgb(45, 212, 191),
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold)
                };

                Label provLabel = new Label()
                {
                    Left = 20,
                    Top = 48,
                    Width = 105,
                    Text = "Provider:",
                    ForeColor = Color.LightGray,
                    Font = new Font("Segoe UI", 9f)
                };
                ComboBox provCombo = new ComboBox()
                {
                    Left = 130,
                    Top = 45,
                    Width = 330,
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    BackColor = Color.FromArgb(23, 37, 84),
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 9.5f)
                };
                provCombo.Items.AddRange(PROVIDERS);
                int idx = Array.IndexOf(PROVIDERS, selectedProvider);
                provCombo.SelectedIndex = idx >= 0 ? idx : 0;

                Label keyLabel = new Label()
                {
                    Left = 20,
                    Top = 90,
                    Width = 105,
                    Text = "API Key:",
                    ForeColor = Color.LightGray,
                    Font = new Font("Segoe UI", 9f)
                };
                TextBox keyBox = new TextBox()
                {
                    Left = 130,
                    Top = 87,
                    Width = 330,
                    Text = currentApiKey,
                    BackColor = Color.FromArgb(23, 37, 84),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Segoe UI", 9.5f)
                };

                Label modelLabel = new Label()
                {
                    Left = 20,
                    Top = 132,
                    Width = 105,
                    Text = "Model (opt.):",
                    ForeColor = Color.LightGray,
                    Font = new Font("Segoe UI", 9f)
                };
                TextBox modelBox = new TextBox()
                {
                    Left = 130,
                    Top = 129,
                    Width = 330,
                    Text = customModel,
                    BackColor = Color.FromArgb(23, 37, 84),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Segoe UI", 9.5f)
                };

                Label urlLabel = new Label()
                {
                    Left = 20,
                    Top = 174,
                    Width = 105,
                    Text = "Endpoint (opt.):",
                    ForeColor = Color.LightGray,
                    Font = new Font("Segoe UI", 9f)
                };
                TextBox urlBox = new TextBox()
                {
                    Left = 130,
                    Top = 171,
                    Width = 330,
                    Text = customBaseUrl,
                    BackColor = Color.FromArgb(23, 37, 84),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = new Font("Segoe UI", 9.5f)
                };

                Label hintLabel = new Label()
                {
                    Left = 20,
                    Top = 212,
                    Width = 445,
                    Height = 36,
                    ForeColor = Color.FromArgb(148, 163, 184),
                    Font = new Font("Segoe UI", 8.2f),
                    Text = "Leave Model/Endpoint blank for defaults.\n" +
                           "Active: " + ResolveProvider() + "  |  Model: " + GetResolvedModel(ResolveProvider())
                };

                Button saveBtn = new Button()
                {
                    Text = "Save Settings",
                    Left = 245,
                    Width = 110,
                    Height = 32,
                    Top = 262,
                    DialogResult = DialogResult.OK,
                    BackColor = Color.FromArgb(16, 185, 129),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };
                saveBtn.FlatAppearance.BorderSize = 0;

                Button cancelBtn = new Button()
                {
                    Text = "Cancel",
                    Left = 365,
                    Width = 95,
                    Height = 32,
                    Top = 262,
                    DialogResult = DialogResult.Cancel,
                    BackColor = Color.FromArgb(31, 41, 55),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9f),
                    Cursor = Cursors.Hand
                };
                cancelBtn.FlatAppearance.BorderSize = 0;

                provCombo.SelectedIndexChanged += delegate
                {
                    string chosen = provCombo.SelectedItem.ToString();
                    string active = chosen == "Auto-Detect" ? DetectProviderFromKey(keyBox.Text) : chosen;
                    hintLabel.Text = "Leave Model/Endpoint blank for defaults.\n" +
                                     "Default model: " + GetDefaultModel(active) + "  |  URL: " + GetDefaultBaseUrl(active);
                };

                saveBtn.Click += delegate { prompt.Close(); };
                cancelBtn.Click += delegate { prompt.Close(); };

                prompt.Controls.Add(headerLabel);
                prompt.Controls.Add(provLabel);
                prompt.Controls.Add(provCombo);
                prompt.Controls.Add(keyLabel);
                prompt.Controls.Add(keyBox);
                prompt.Controls.Add(modelLabel);
                prompt.Controls.Add(modelBox);
                prompt.Controls.Add(urlLabel);
                prompt.Controls.Add(urlBox);
                prompt.Controls.Add(hintLabel);
                prompt.Controls.Add(saveBtn);
                prompt.Controls.Add(cancelBtn);
                prompt.AcceptButton = saveBtn;
                prompt.CancelButton = cancelBtn;

                if (prompt.ShowDialog() == DialogResult.OK)
                {
                    currentApiKey = keyBox.Text.Trim();
                    selectedProvider = provCombo.SelectedItem != null ? provCombo.SelectedItem.ToString() : "Auto-Detect";
                    customModel = modelBox.Text.Trim();
                    customBaseUrl = urlBox.Text.Trim();
                    SaveConfig();

                    string active = ResolveProvider();
                    this.Text = "★ shirSEARCH [" + active + "]";
                    if (trayIcon != null)
                    {
                        trayIcon.BalloonTipTitle = "shirSEARCH";
                        trayIcon.BalloonTipText = "Saved! Active: " + active + " (" + GetResolvedModel(active) + ")";
                        trayIcon.ShowBalloonTip(3000);
                    }
                }
            }
        }

        private void InitializeStealthTaskbarForm()
        {
            // Show in taskbar, but keep window surface invisible off-screen
            this.ShowInTaskbar = true;
            this.FormBorderStyle = FormBorderStyle.FixedToolWindow;
            this.StartPosition = FormStartPosition.Manual;
            this.Location = new Point(-32000, -32000); // Placed completely off-screen
            this.Size = new Size(100, 100);
            this.Opacity = 0.0; // Completely transparent
            this.Text = "★ shirSEARCH [Ready: Ctrl+Win+Alt]";

            // Anti-recording stealth flag
            SetWindowDisplayAffinity(this.Handle, WDA_EXCLUDEFROMCAPTURE);

            UpdateBadgeIcon("?");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            isPollerRunning = false;
            if (pollerThread != null && pollerThread.IsAlive)
            {
                pollerThread.Abort();
            }

            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
            }
            base.OnFormClosing(e);
        }

        // --- Background Key Poller: Detects Ctrl + Win + Alt (and Ctrl+Alt+S / F9) Globally ---
        private void StartGlobalKeyPoller()
        {
            pollerThread = new Thread(new ThreadStart(KeyPollerLoop));
            pollerThread.IsBackground = true;
            pollerThread.Priority = ThreadPriority.AboveNormal;
            pollerThread.Start();
        }

        private void KeyPollerLoop()
        {
            while (isPollerRunning)
            {
                try
                {
                    bool ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0; // VK_CONTROL
                    bool alt  = (GetAsyncKeyState(0x12) & 0x8000) != 0; // VK_MENU (Alt)
                    bool lwin = (GetAsyncKeyState(0x5B) & 0x8000) != 0; // VK_LWIN
                    bool rwin = (GetAsyncKeyState(0x5C) & 0x8000) != 0; // VK_RWIN
                    bool win  = lwin || rwin;

                    bool sKey = (GetAsyncKeyState(0x53) & 0x8000) != 0; // S key
                    bool f9   = (GetAsyncKeyState(0x78) & 0x8000) != 0; // F9 key

                    bool triggerCombo1 = ctrl && alt && win;
                    bool triggerCombo2 = ctrl && alt && sKey;
                    bool triggerCombo3 = f9;

                    if (triggerCombo1 || triggerCombo2 || triggerCombo3)
                    {
                        long now = DateTime.UtcNow.Ticks;
                        if (now - lastTriggerTicks > 15000000 && !isProcessing)
                        {
                            lastTriggerTicks = now;
                            string trigType = triggerCombo1 ? "Ctrl+Win+Alt" : (triggerCombo2 ? "Ctrl+Alt+S" : "F9");
                            LogToFile("Triggered via " + trigType);
                            this.BeginInvoke(new Action(TriggerScanAndSolveSilently));
                        }
                    }
                }
                catch { }

                Thread.Sleep(25);
            }
        }

        // --- Whole-Screen Capture Using GDI BitBlt & CAPTUREBLT ---
        private Bitmap CaptureWholeScreen()
        {
            Rectangle bounds = Screen.PrimaryScreen.Bounds;
            int w = bounds.Width;
            int h = bounds.Height;

            IntPtr hDesk = GetDesktopWindow();
            IntPtr hdcSrc = GetDC(hDesk);
            IntPtr hdcDest = CreateCompatibleDC(hdcSrc);
            IntPtr hBmp = CreateCompatibleBitmap(hdcSrc, w, h);
            IntPtr hOld = SelectObject(hdcDest, hBmp);

            BitBlt(hdcDest, 0, 0, w, h, hdcSrc, bounds.X, bounds.Y, SRCCOPY | CAPTUREBLT);

            Bitmap capturedImage = Image.FromHbitmap(hBmp);

            SelectObject(hdcDest, hOld);
            DeleteObject(hBmp);
            DeleteDC(hdcDest);
            ReleaseDC(hDesk, hdcSrc);

            return capturedImage;
        }

        // --- Silent Whole-Page Screen Scan & Multi-Provider Solver Flow ---
        public void TriggerScanAndSolveSilently()
        {
            if (isProcessing) return;

            string provider = ResolveProvider();
            if (string.IsNullOrEmpty(currentApiKey) && provider != "Custom (OpenAI-Compatible)")
            {
                this.Text = "⚠ [SET API KEY] Right-click tray";
                UpdateBadgeIcon("?");
                if (trayIcon != null)
                {
                    trayIcon.Text = "shirSEARCH: No API key set. Right-click tray -> Settings.";
                }
                return;
            }

            isProcessing = true;

            try { SystemSounds.Asterisk.Play(); } catch { }

            this.Text = "◌ [SCANNING WITH " + provider.ToUpper() + "...]";
            UpdateBadgeIcon("…");

            if (trayIcon != null)
            {
                trayIcon.Text = "shirSEARCH: Scanning whole page...";
            }

            LogToFile("Starting whole-page scan via " + provider + "...");

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Bitmap screenBmp = CaptureWholeScreen();
                    byte[] imageBytes;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        screenBmp.Save(ms, ImageFormat.Jpeg);
                        imageBytes = ms.ToArray();
                    }
                    screenBmp.Dispose();

                    LogToFile("Full screen captured: " + imageBytes.Length + " bytes. Querying " + provider + "...");

                    string base64Image = Convert.ToBase64String(imageBytes);
                    string result = CallVisionProvider(provider, base64Image);
                    LogToFile(provider + " response: " + result.Substring(0, Math.Min(120, result.Length)));

                    this.BeginInvoke(new Action<string>(ProcessResultSilently), result);
                }
                catch (Exception ex)
                {
                    LogToFile("Error during scan/solve: " + ex.ToString());
                    this.BeginInvoke(new Action(delegate
                    {
                        isProcessing = false;
                        this.Text = "✖ [ERROR] Check shirSEARCH.log";
                        UpdateBadgeIcon("X");
                        if (trayIcon != null)
                        {
                            trayIcon.Text = "shirSEARCH Error. Right-click tray -> Settings.";
                        }
                    }));
                }
            });
        }

        private string GetSolverPrompt()
        {
            return "You are an automated expert question and exam solver.\n" +
                   "Look at this screenshot of the computer screen.\n" +
                   "1. Scan the whole page to find any question or test problem.\n" +
                   "2. Read the question and all options (A, B, C, D or 1, 2, 3, 4, 5).\n" +
                   "3. Solve it and choose the correct option.\n" +
                   "4. Your VERY FIRST LINE must be EXACTLY:\n" +
                   "ANSWER: [Letter]\n" +
                   "For example: ANSWER: A or ANSWER: B or ANSWER: C or ANSWER: D\n" +
                   "5. On the next lines, output:\n" +
                   "QUESTION: [Question text found]\n" +
                   "REASON: [1-2 sentences explaining why this option is correct].";
        }

        private string CallVisionProvider(string provider, string base64Image)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
            string model = GetResolvedModel(provider);
            string baseUrl = GetResolvedBaseUrl(provider);
            string promptText = GetSolverPrompt();

            if (provider == "Google Gemini")
            {
                string url = baseUrl.TrimEnd('/') + "/models/" + model + ":generateContent?key=" + currentApiKey;
                string body = "{\"contents\":[{\"parts\":[" +
                              "{\"text\":\"" + EscapeJson(promptText) + "\"}," +
                              "{\"inline_data\":{\"mime_type\":\"image/jpeg\",\"data\":\"" + base64Image + "\"}}" +
                              "]}]}";
                string resp = PostJson(url, body, null);
                Match m = Regex.Match(resp, "\"text\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
                return m.Success ? UnescapeJson(m.Groups[1].Value) : resp;
            }
            else if (provider == "Anthropic Claude")
            {
                string body = "{\"model\":\"" + EscapeJson(model) + "\",\"max_tokens\":150,\"messages\":[{\"role\":\"user\",\"content\":[" +
                              "{\"type\":\"image\",\"source\":{\"type\":\"base64\",\"media_type\":\"image/jpeg\",\"data\":\"" + base64Image + "\"}}," +
                              "{\"type\":\"text\",\"text\":\"" + EscapeJson(promptText) + "\"}" +
                              "]}]}";
                WebHeaderCollection headers = new WebHeaderCollection();
                headers.Add("x-api-key", currentApiKey);
                headers.Add("anthropic-version", "2023-06-01");
                string resp = PostJson(baseUrl, body, headers);
                Match m = Regex.Match(resp, "\"text\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
                return m.Success ? UnescapeJson(m.Groups[1].Value) : resp;
            }
            else
            {
                // OpenAI, OpenRouter, Groq, Custom (OpenAI-compatible)
                string body = "{\"model\":\"" + EscapeJson(model) + "\",\"max_tokens\":150,\"temperature\":0.1,\"messages\":[{\"role\":\"user\",\"content\":[" +
                              "{\"type\":\"text\",\"text\":\"" + EscapeJson(promptText) + "\"}," +
                              "{\"type\":\"image_url\",\"image_url\":{\"url\":\"data:image/jpeg;base64," + base64Image + "\"}}" +
                              "]}]}";
                WebHeaderCollection headers = new WebHeaderCollection();
                if (!string.IsNullOrEmpty(currentApiKey))
                {
                    headers.Add("Authorization", "Bearer " + currentApiKey);
                }
                if (provider == "OpenRouter")
                {
                    headers.Add("HTTP-Referer", "https://github.com/ShirishSingh0/shirSEARCH");
                    headers.Add("X-Title", "shirSEARCH");
                }
                string resp = PostJson(baseUrl, body, headers);
                Match m = Regex.Match(resp, "\"content\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
                return m.Success ? UnescapeJson(m.Groups[1].Value) : resp;
            }
        }

        private static string PostJson(string url, string jsonBody, WebHeaderCollection extraHeaders)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.Timeout = 30000;

            if (extraHeaders != null)
            {
                foreach (string key in extraHeaders.AllKeys)
                {
                    req.Headers.Add(key, extraHeaders[key]);
                }
            }

            byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);
            req.ContentLength = bodyBytes.Length;

            using (Stream os = req.GetRequestStream())
            {
                os.Write(bodyBytes, 0, bodyBytes.Length);
            }

            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
            catch (WebException webEx)
            {
                string errDetails = "";
                if (webEx.Response != null)
                {
                    using (Stream s = webEx.Response.GetResponseStream())
                    using (StreamReader sr = new StreamReader(s))
                    {
                        errDetails = sr.ReadToEnd();
                    }
                }
                throw new Exception("API WebException: " + (string.IsNullOrEmpty(errDetails) ? webEx.Message : errDetails));
            }
        }

        private void ProcessResultSilently(string rawText)
        {
            isProcessing = false;
            string letter = "A";
            string explanation = rawText;

            Match letterMatch = Regex.Match(rawText, @"ANSWER:\s*\[?([A-Da-d1-5])\]?", RegexOptions.IgnoreCase);
            if (letterMatch.Success)
            {
                string val = letterMatch.Groups[1].Value.ToUpper();
                if (val == "1") letter = "A";
                else if (val == "2") letter = "B";
                else if (val == "3") letter = "C";
                else if (val == "4") letter = "D";
                else letter = val;
            }
            else
            {
                Match fallback = Regex.Match(rawText, @"\b([A-D])\b");
                if (fallback.Success)
                {
                    letter = fallback.Groups[1].Value.ToUpper();
                }
            }

            explanation = Regex.Replace(rawText, @"^ANSWER:\s*.*?\n", "", RegexOptions.IgnoreCase).Trim();

            string cleanReason = explanation.Replace("\r", " ").Replace("\n", " ").Trim();
            if (cleanReason.Length > 45) cleanReason = cleanReason.Substring(0, 42) + "...";

            // 1. Update Windows Taskbar Title
            this.Text = "★ [ANSWER: " + letter + "]  " + cleanReason;

            // 2. Update Taskbar & Tray Badge Icon
            UpdateBadgeIcon(letter);

            // 3. Update Tray Tooltip
            if (trayIcon != null)
            {
                trayIcon.Text = "shirSEARCH: [" + letter + "] - " + cleanReason;
                trayIcon.BalloonTipTitle = "shirSEARCH: Answer " + letter;
                trayIcon.BalloonTipText = explanation.Length > 90 ? explanation.Substring(0, 87) + "..." : explanation;
                trayIcon.ShowBalloonTip(3000);
            }

            try { SystemSounds.Exclamation.Play(); } catch { }

            LogToFile("Solution successfully updated on Taskbar: " + letter);
        }

        private Color GetColorForLetter(string letter)
        {
            switch (letter.ToUpper())
            {
                case "A": return Color.FromArgb(16, 185, 129); // Emerald Green
                case "B": return Color.FromArgb(14, 165, 233); // Sky Blue
                case "C": return Color.FromArgb(168, 85, 247); // Purple
                case "D": return Color.FromArgb(249, 115, 22); // Orange
                default: return Color.FromArgb(45, 212, 191);
            }
        }

        private void UpdateBadgeIcon(string letter)
        {
            try
            {
                using (Bitmap bmp = new Bitmap(32, 32))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.Clear(Color.Transparent);

                        Color bg = GetColorForLetter(letter);
                        using (Brush b = new SolidBrush(bg))
                        {
                            g.FillEllipse(b, 1, 1, 30, 30);
                        }

                        using (Pen p = new Pen(Color.White, 1.5f))
                        {
                            g.DrawEllipse(p, 2, 2, 28, 28);
                        }

                        using (Brush tb = new SolidBrush(Color.White))
                        {
                            using (Font f = new Font("Arial", 16f, FontStyle.Bold, GraphicsUnit.Pixel))
                            {
                                StringFormat sf = new StringFormat();
                                sf.Alignment = StringAlignment.Center;
                                sf.LineAlignment = StringAlignment.Center;
                                g.DrawString(letter, f, tb, new RectangleF(0, 0, 32, 32), sf);
                            }
                        }
                    }

                    Icon icon = Icon.FromHandle(bmp.GetHicon());
                    this.Icon = icon;
                    if (trayIcon != null)
                    {
                        trayIcon.Icon = icon;
                    }
                }
            }
            catch { }
        }

        private void LogToFile(string msg)
        {
            try
            {
                string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "shirSEARCH.log");
                File.AppendAllText(logPath, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + msg + Environment.NewLine);
            }
            catch { }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");
        }

        private static string UnescapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\n", "\n").Replace("\\r", "").Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        private void SetupTray()
        {
            try
            {
                trayIcon = new NotifyIcon();
                trayIcon.Icon = this.Icon ?? SystemIcons.Application;
                trayIcon.Text = "shirSEARCH (Ctrl+Win+Alt)";
                trayIcon.Visible = true;

                ContextMenu menu = new ContextMenu();
                menu.MenuItems.Add("Scan Whole Page (Ctrl+Win+Alt / F9)", delegate { TriggerScanAndSolveSilently(); });
                menu.MenuItems.Add("-");
                menu.MenuItems.Add("Settings & API Key...", delegate { ShowSettingsDialog(); });
                menu.MenuItems.Add("-");
                menu.MenuItems.Add("Exit", delegate { Application.Exit(); });
                trayIcon.ContextMenu = menu;

                trayIcon.DoubleClick += delegate { TriggerScanAndSolveSilently(); };
            }
            catch (Exception ex)
            {
                LogToFile("Error in SetupTray: " + ex.Message);
            }
        }
    }
}
