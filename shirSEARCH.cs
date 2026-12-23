using System;
using System.Collections.Generic;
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
                bool openSettingsOnLaunch = false;
                if (args != null)
                {
                    foreach (string a in args)
                    {
                        if (a == "--settings") openSettingsOnLaunch = true;
                    }
                }
                Application.Run(new MainWindow(openSettingsOnLaunch));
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
        private string lastAnswer = "?";
        private string lastReason = "";
        private string lastScanTime = "";

        // Multi-Key Rotation State
        private int currentKeyIndex = 0;
        private readonly Dictionary<string, DateTime> keyCooldowns = new Dictionary<string, DateTime>();
        private readonly object keyLock = new object();

        // Global Key Polling Thread
        private Thread pollerThread;
        private volatile bool isPollerRunning = true;
        private long lastTriggerTicks = 0;
        private bool isProcessing = false;

        // UI / Tray
        private NotifyIcon trayIcon;

        public MainWindow() : this(false) { }

        public MainWindow(bool openSettingsOnLaunch)
        {
            SetProcessDPIAware();
            LoadConfig();
            InitializeStealthTaskbarForm();
            SetupTray();
            StartGlobalKeyPoller();
            LogToFile("shirSEARCH started in Stealth Taskbar Mode. Provider=" + ResolveProvider());
            if (openSettingsOnLaunch)
            {
                this.Shown += delegate
                {
                    this.BeginInvoke(new Action(ShowSettingsDialog));
                };
            }
        }

        // --- Provider Helpers ---
        private static List<string> ParseApiKeys(string raw)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(raw)) return list;
            string[] parts = raw.Split(new char[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                string trimmed = part.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#")) continue;
                if (!list.Contains(trimmed)) list.Add(trimmed);
            }
            return list;
        }

        private string GetProviderForKey(string apiKey)
        {
            if (!string.IsNullOrEmpty(selectedProvider) && selectedProvider != "Auto-Detect")
            {
                return selectedProvider;
            }
            return DetectProviderFromKey(apiKey);
        }

        private string ResolveProvider()
        {
            List<string> keys = ParseApiKeys(currentApiKey);
            string firstKey = keys.Count > 0 ? keys[currentKeyIndex % keys.Count] : "";
            return GetProviderForKey(firstKey);
        }

        private static string DetectProviderFromKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return "Google Gemini";
            string trimmed = key.Trim();
            if (trimmed.StartsWith("AIza") || trimmed.StartsWith("AQ.")) return "Google Gemini";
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
                case "OpenRouter": return "openrouter/free";
                case "Groq": return "qwen/qwen3.8-27b";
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
            ControlCenterConfig cfg = new ControlCenterConfig()
            {
                ApiKey = currentApiKey,
                Provider = selectedProvider,
                Model = customModel,
                BaseUrl = customBaseUrl,
                LastAnswer = lastAnswer,
                LastReason = lastReason,
                LastScanTime = lastScanTime
            };

            ControlCenterLauncher.Show(
                cfg,
                delegate(ControlCenterConfig updated)
                {
                    currentApiKey = updated.ApiKey ?? "";
                    selectedProvider = string.IsNullOrEmpty(updated.Provider) ? "Auto-Detect" : updated.Provider;
                    customModel = updated.Model ?? "";
                    customBaseUrl = updated.BaseUrl ?? "";
                    SaveConfig();
                    string active = ResolveProvider();
                    this.Text = "★ shirSEARCH [" + active + "]";
                    if (trayIcon != null)
                    {
                        trayIcon.BalloonTipTitle = "shirSEARCH";
                        trayIcon.BalloonTipText = "Saved! Active: " + active + " (" + GetResolvedModel(active) + ")";
                        trayIcon.ShowBalloonTip(3000);
                    }
                },
                delegate
                {
                    this.BeginInvoke(new Action(TriggerScanAndSolveSilently));
                },
                delegate
                {
                    lastAnswer = "?";
                    lastReason = "";
                    this.Text = "★ shirSEARCH [Ready: Ctrl+Win+Alt]";
                    UpdateBadgeIcon("?");
                },
                AppDomain.CurrentDomain.BaseDirectory
            );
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

            List<string> keys = ParseApiKeys(currentApiKey);
            bool isLocalCustom = (selectedProvider == "Custom (OpenAI-Compatible)");
            if (keys.Count == 0 && !isLocalCustom)
            {
                this.Text = "⚠ [SET API KEY] Right-click tray";
                UpdateBadgeIcon("?");
                SetTrayTextSafe("shirSEARCH: No API key set. Right-click tray -> Settings.");
                return;
            }
            if (keys.Count == 0 && isLocalCustom)
            {
                keys.Add("");
            }

            string startProvider = GetProviderForKey(keys[currentKeyIndex % keys.Count]);
            isProcessing = true;

            try { SystemSounds.Asterisk.Play(); } catch { }

            this.Text = "◌ [SCANNING WITH " + startProvider.ToUpper() + "...]";
            UpdateBadgeIcon("…");
            SetTrayTextSafe("shirSEARCH: Scanning whole page...");

            LogToFile("Starting whole-page scan (" + keys.Count + " key(s) configured)...");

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

                    string base64Image = Convert.ToBase64String(imageBytes);
                    LogToFile("Full screen captured: " + imageBytes.Length + " bytes.");

                    // Build rotation order: non-cooled keys first starting at currentKeyIndex,
                    // then cooled keys sorted by earliest expiry so we can always switch back and forth.
                    List<int> order = new List<int>();
                    List<int> cooled = new List<int>();
                    DateTime now = DateTime.UtcNow;
                    int startIdx;
                    lock (keyLock)
                    {
                        startIdx = currentKeyIndex % keys.Count;
                        for (int offset = 0; offset < keys.Count; offset++)
                        {
                            int idx = (startIdx + offset) % keys.Count;
                            DateTime until;
                            if (keyCooldowns.TryGetValue(keys[idx], out until) && until > now)
                            {
                                cooled.Add(idx);
                            }
                            else
                            {
                                order.Add(idx);
                            }
                        }
                    }
                    if (order.Count == 0)
                    {
                        // All keys are on cooldown; try the soonest-expiring one first anyway
                        cooled.Sort(delegate(int a, int b)
                        {
                            DateTime ua, ub;
                            lock (keyLock)
                            {
                                keyCooldowns.TryGetValue(keys[a], out ua);
                                keyCooldowns.TryGetValue(keys[b], out ub);
                            }
                            return ua.CompareTo(ub);
                        });
                        order.AddRange(cooled);
                    }

                    string result = null;
                    string succeededProvider = startProvider;
                    int succeededIndex = startIdx;
                    Exception lastEx = null;

                    foreach (int idx in order)
                    {
                        string key = keys[idx];
                        string prov = GetProviderForKey(key);
                        try
                        {
                            if (idx != startIdx)
                            {
                                LogToFile("Rotating to key #" + (idx + 1) + "/" + keys.Count + " (" + prov + ")...");
                            }
                            result = CallVisionProvider(prov, key, base64Image);
                            succeededProvider = prov;
                            succeededIndex = idx;
                            lock (keyLock)
                            {
                                keyCooldowns.Remove(key);
                                currentKeyIndex = idx;
                            }
                            break;
                        }
                        catch (Exception keyEx)
                        {
                            lastEx = keyEx;
                            string lower = keyEx.Message.ToLower();
                            int cooldownSecs = 0;
                            if (lower.Contains("429") || lower.Contains("rate limit") || lower.Contains("rate_limit") ||
                                lower.Contains("quota") || lower.Contains("resource_exhausted") || lower.Contains("too many requests"))
                            {
                                cooldownSecs = 65;
                            }
                            else if (lower.Contains("401") || lower.Contains("403") || lower.Contains("invalid_api_key") || lower.Contains("incorrect api key"))
                            {
                                cooldownSecs = 300;
                            }
                            else if (lower.Contains("503") || lower.Contains("502") || lower.Contains("500") || lower.Contains("unavailable"))
                            {
                                cooldownSecs = 45;
                            }

                            if (cooldownSecs > 0)
                            {
                                lock (keyLock)
                                {
                                    keyCooldowns[key] = DateTime.UtcNow.AddSeconds(cooldownSecs);
                                }
                            }
                            LogToFile("Key #" + (idx + 1) + " (" + prov + ") failed (cooldown=" + cooldownSecs + "s): " + keyEx.Message);
                        }
                    }

                    if (result == null)
                    {
                        string prefix = keys.Count > 1 ? "All " + keys.Count + " keys failed. Last: " : "";
                        throw new Exception(prefix + (lastEx != null ? lastEx.Message : "Unknown error"));
                    }

                    LogToFile(succeededProvider + " [key #" + (succeededIndex + 1) + "] response: " + result.Substring(0, Math.Min(120, result.Length)));
                    this.BeginInvoke(new Action<string>(ProcessResultSilently), result);
                }
                catch (Exception ex)
                {
                    LogToFile("Error during scan/solve: " + ex.ToString());
                    string shortTitle;
                    string hoverText;
                    string detailText;
                    FormatFriendlyError(ex, out shortTitle, out hoverText, out detailText);
                    this.BeginInvoke(new Action(delegate
                    {
                        isProcessing = false;
                        lastAnswer = "!";
                        lastReason = detailText;
                        lastScanTime = DateTime.Now.ToString("HH:mm:ss");
                        this.Text = shortTitle;
                        UpdateBadgeIcon("X");
                        if (trayIcon != null)
                        {
                            SetTrayTextSafe(hoverText);
                            trayIcon.BalloonTipTitle = "shirSEARCH Error";
                            trayIcon.BalloonTipText = detailText.Length > 180 ? detailText.Substring(0, 177) + "..." : detailText;
                            trayIcon.ShowBalloonTip(4000);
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

        private string CallVisionProvider(string provider, string apiKey, string base64Image)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
            string model = GetResolvedModel(provider);
            string baseUrl = GetResolvedBaseUrl(provider);
            string promptText = GetSolverPrompt();

            if (provider == "Google Gemini")
            {
                string url = baseUrl.TrimEnd('/') + "/models/" + model + ":generateContent?key=" + apiKey;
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
                headers.Add("x-api-key", apiKey);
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
                if (!string.IsNullOrEmpty(apiKey))
                {
                    headers.Add("Authorization", "Bearer " + apiKey);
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

            // 3. Update state for Control Center + Tray Tooltip
            lastAnswer = letter;
            lastReason = cleanReason;
            lastScanTime = DateTime.Now.ToString("HH:mm:ss");
            if (trayIcon != null)
            {
                SetTrayTextSafe("shirSEARCH: [" + letter + "] - " + cleanReason);
                trayIcon.BalloonTipTitle = "shirSEARCH: Answer " + letter;
                trayIcon.BalloonTipText = explanation.Length > 90 ? explanation.Substring(0, 87) + "..." : explanation;
                trayIcon.ShowBalloonTip(3000);
            }

            try { SystemSounds.Exclamation.Play(); } catch { }

            LogToFile("Solution successfully updated on Taskbar: " + letter);
        }

        private void SetTrayTextSafe(string text)
        {
            if (trayIcon == null) return;
            if (string.IsNullOrEmpty(text)) { trayIcon.Text = "shirSEARCH"; return; }
            trayIcon.Text = text.Length > 63 ? text.Substring(0, 60) + "..." : text;
        }

        private static void FormatFriendlyError(Exception ex, out string taskbarTitle, out string hoverText, out string detailText)
        {
            string raw = ex != null ? ex.Message : "Unknown error";
            string lower = raw.ToLower();

            // Extract JSON "message" field if present
            string extracted = "";
            Match mm = Regex.Match(raw, "\"message\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
            if (mm.Success)
            {
                extracted = UnescapeJson(mm.Groups[1].Value).Replace("\r", " ").Replace("\n", " ").Trim();
            }

            if (lower.Contains("429") || lower.Contains("rate limit") || lower.Contains("rate_limit") ||
                lower.Contains("quota") || lower.Contains("resource_exhausted") || lower.Contains("too many requests"))
            {
                taskbarTitle = "⚠ [LIMIT REACHED] API quota/rate limit — wait ~60s";
                hoverText = "shirSEARCH: API limit reached (429). Wait ~60s.";
                detailText = string.IsNullOrEmpty(extracted) ? "API rate limit / quota reached (HTTP 429). Wait ~60 seconds or switch API key." : extracted;
            }
            else if (lower.Contains("401") || lower.Contains("403") || lower.Contains("invalid_api_key") ||
                     lower.Contains("incorrect api key") || lower.Contains("unauthorized") || lower.Contains("api key not valid"))
            {
                taskbarTitle = "✖ [INVALID KEY] Check API key in Settings";
                hoverText = "shirSEARCH: Invalid/expired API key (401/403).";
                detailText = string.IsNullOrEmpty(extracted) ? "Invalid or unauthorized API key. Open Settings to update it." : extracted;
            }
            else if (lower.Contains("404") || lower.Contains("model_not_found") || lower.Contains("no longer available") || lower.Contains("does not exist"))
            {
                taskbarTitle = "✖ [MODEL ERROR] Clear Model override in Settings";
                hoverText = "shirSEARCH: Model not found / deprecated (404).";
                detailText = string.IsNullOrEmpty(extracted) ? "Selected model is unavailable (HTTP 404). Clear Model override in Settings." : extracted;
            }
            else if (lower.Contains("503") || lower.Contains("502") || lower.Contains("500") || lower.Contains("unavailable") || lower.Contains("overloaded"))
            {
                taskbarTitle = "✖ [PROVIDER DOWN] Temporarily unavailable (503)";
                hoverText = "shirSEARCH: Provider down (503). Retry or switch.";
                detailText = string.IsNullOrEmpty(extracted) ? "AI provider is temporarily unavailable (503). Retry shortly or switch provider." : extracted;
            }
            else if (lower.Contains("timed out") || lower.Contains("timeout"))
            {
                taskbarTitle = "✖ [TIMEOUT] Request timed out — retry";
                hoverText = "shirSEARCH: Request timed out. Retry scan.";
                detailText = "Request timed out after 30 seconds. Check connection and try again.";
            }
            else if (lower.Contains("could not be resolved") || lower.Contains("unable to connect") || lower.Contains("no such host"))
            {
                taskbarTitle = "✖ [NO INTERNET] Check network connection";
                hoverText = "shirSEARCH: Network/DNS error. Check internet.";
                detailText = "Could not reach AI provider. Check your internet connection.";
            }
            else
            {
                string clean = string.IsNullOrEmpty(extracted) ? raw : extracted;
                clean = clean.Replace("\r", " ").Replace("\n", " ").Trim();
                if (clean.Length > 55) clean = clean.Substring(0, 52) + "...";
                taskbarTitle = "✖ [ERROR] " + clean;
                hoverText = "shirSEARCH Error: " + clean;
                detailText = string.IsNullOrEmpty(extracted) ? raw : extracted;
            }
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
