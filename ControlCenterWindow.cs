using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace shirSEARCH
{
    public class ControlCenterConfig
    {
        public string ApiKey;
        public string Provider;
        public string Model;
        public string BaseUrl;
        public string LastAnswer;
        public string LastReason;
        public string LastScanTime;
    }

    public static class ControlCenterLauncher
    {
        public static void Show(
            ControlCenterConfig current,
            Action<ControlCenterConfig> onSave,
            Action onTestScan,
            Action onResetBadge,
            string baseDir)
        {
            string xaml = BuildXaml();
            Window win = (Window)XamlReader.Parse(xaml);

            // Drag & Window Controls
            Border dragBar = (Border)win.FindName("DragBar");
            Button btnClose = (Button)win.FindName("BtnClose");
            Button btnMin = (Button)win.FindName("BtnMin");
            dragBar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed) win.DragMove();
            };
            btnClose.Click += delegate { win.Close(); };
            btnMin.Click += delegate { win.WindowState = WindowState.Minimized; };

            // Views
            Grid viewHome = (Grid)win.FindName("ViewHome");
            Grid viewProviders = (Grid)win.FindName("ViewProviders");
            Grid viewHistory = (Grid)win.FindName("ViewHistory");
            Grid viewSettings = (Grid)win.FindName("ViewSettings");

            // Icon Rail Nav Buttons
            Button navHome = (Button)win.FindName("NavHome");
            Button navProviders = (Button)win.FindName("NavProviders");
            Button navHistory = (Button)win.FindName("NavHistory");
            Button navSettings = (Button)win.FindName("NavSettings");
            Border haloHome = (Border)win.FindName("HaloHome");
            Border haloProviders = (Border)win.FindName("HaloProviders");
            Border haloHistory = (Border)win.FindName("HaloHistory");
            Border haloSettings = (Border)win.FindName("HaloSettings");
            System.Windows.Shapes.Path iconHome = (System.Windows.Shapes.Path)win.FindName("IconHome");
            System.Windows.Shapes.Path iconProviders = (System.Windows.Shapes.Path)win.FindName("IconProviders");
            System.Windows.Shapes.Path iconHistory = (System.Windows.Shapes.Path)win.FindName("IconHistory");
            System.Windows.Shapes.Path iconSettings = (System.Windows.Shapes.Path)win.FindName("IconSettings");

            // Header
            TextBlock greetingText = (TextBlock)win.FindName("GreetingText");
            Border statusPill = (Border)win.FindName("StatusPill");
            TextBlock statusPillText = (TextBlock)win.FindName("StatusPillText");

            // Home controls
            TextBlock homeProviderName = (TextBlock)win.FindName("HomeProviderName");
            TextBlock homeProviderModel = (TextBlock)win.FindName("HomeProviderModel");
            StackPanel homeTimelinePanel = (StackPanel)win.FindName("HomeTimelinePanel");
            Button btnHomeScan = (Button)win.FindName("BtnHomeScan");
            Button btnHomeConnect = (Button)win.FindName("BtnHomeConnect");
            Button btnHomeOllama = (Button)win.FindName("BtnHomeOllama");
            Button btnViewKeys = (Button)win.FindName("BtnViewKeys");

            // Providers controls
            TextBox txtApiKey = (TextBox)win.FindName("TxtApiKey");
            PasswordBox pwdApiKey = (PasswordBox)win.FindName("PwdApiKey");
            Button btnToggleKey = (Button)win.FindName("BtnToggleKey");
            TextBox txtModel = (TextBox)win.FindName("TxtModel");
            TextBox txtEndpoint = (TextBox)win.FindName("TxtEndpoint");
            TextBlock lblDetected = (TextBlock)win.FindName("LblDetected");
            TextBlock lblSaveToast = (TextBlock)win.FindName("LblSaveToast");
            Button btnSave = (Button)win.FindName("BtnSave");
            Button btnUseOllama = (Button)win.FindName("BtnUseOllama");

            // History controls
            StackPanel fullHistoryPanel = (StackPanel)win.FindName("FullHistoryPanel");
            TextBox txtSearch = (TextBox)win.FindName("TxtSearch");
            Button btnRefreshHistory = (Button)win.FindName("BtnRefreshHistory");

            // Settings controls
            Button btnOpenFolder = (Button)win.FindName("BtnOpenFolder");
            Button btnOpenLog = (Button)win.FindName("BtnOpenLog");
            Button btnResetHud = (Button)win.FindName("BtnResetHud");
            TextBlock badgeStatusText = (TextBlock)win.FindName("BadgeStatusText");

            // Greeting based on time of day
            int hour = DateTime.Now.Hour;
            string tod = hour < 12 ? "Good morning" : (hour < 17 ? "Good afternoon" : "Good evening");
            greetingText.Text = tod + ", shirSEARCH!";

            // State
            string selectedProvider = string.IsNullOrEmpty(current.Provider) ? "Auto-Detect" : current.Provider;
            bool keyVisible = false;

            Dictionary<string, Border> providerPills = new Dictionary<string, Border>();
            providerPills["Auto-Detect"] = (Border)win.FindName("PillAuto");
            providerPills["Google Gemini"] = (Border)win.FindName("PillGemini");
            providerPills["OpenAI"] = (Border)win.FindName("PillOpenAI");
            providerPills["Anthropic Claude"] = (Border)win.FindName("PillClaude");
            providerPills["OpenRouter"] = (Border)win.FindName("PillOpenRouter");
            providerPills["Groq"] = (Border)win.FindName("PillGroq");
            providerPills["Custom (OpenAI-Compatible)"] = (Border)win.FindName("PillOllama");

            Func<string, string> detectFromKey = delegate(string key)
            {
                if (string.IsNullOrEmpty(key)) return "Google Gemini";
                string k = key.Trim();
                if (k.StartsWith("AIza") || k.StartsWith("AQ.")) return "Google Gemini";
                if (k.StartsWith("sk-ant-")) return "Anthropic Claude";
                if (k.StartsWith("sk-or-")) return "OpenRouter";
                if (k.StartsWith("gsk_")) return "Groq";
                if (k.StartsWith("sk-")) return "OpenAI";
                return "OpenAI";
            };

            Func<string, string> defaultModelFor = delegate(string p)
            {
                switch (p)
                {
                    case "Google Gemini": return "gemini-2.5-flash-lite";
                    case "OpenAI": return "gpt-4o-mini";
                    case "Anthropic Claude": return "claude-sonnet-4-20250514";
                    case "OpenRouter": return "openrouter/free";
                    case "Groq": return "qwen/qwen3.8-27b";
                    case "Custom (OpenAI-Compatible)": return "qwen2.5vl";
                    default: return "gemini-2.5-flash-lite";
                }
            };

            Func<string, Color> answerColorFor = delegate(string letter)
            {
                string l = (letter ?? "").ToUpper();
                if (l == "A") return Color.FromRgb(16, 185, 129);
                if (l == "B") return Color.FromRgb(59, 130, 246);
                if (l == "C") return Color.FromRgb(139, 92, 246);
                if (l == "D") return Color.FromRgb(249, 115, 22);
                if (l == "!") return Color.FromRgb(239, 68, 68);
                return Color.FromRgb(79, 70, 229);
            };

            Func<string, List<string>> parseKeys = delegate(string raw)
            {
                List<string> list = new List<string>();
                if (string.IsNullOrEmpty(raw)) return list;
                string[] parts = raw.Split(new char[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string p in parts)
                {
                    string t = p.Trim();
                    if (!string.IsNullOrEmpty(t) && !t.StartsWith("#") && !list.Contains(t)) list.Add(t);
                }
                return list;
            };

            Func<string> getActiveKey = delegate
            {
                return (txtApiKey.Text ?? "").Trim();
            };

            Action refreshProviderUI = delegate
            {
                foreach (KeyValuePair<string, Border> kv in providerPills)
                {
                    bool active = kv.Key == selectedProvider;
                    kv.Value.Background = active
                        ? new SolidColorBrush(Color.FromRgb(241, 245, 249))
                        : new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
                    TextBlock tb = kv.Value.Child as TextBlock;
                    if (tb != null)
                    {
                        tb.Foreground = active
                            ? (Brush)new SolidColorBrush(Color.FromRgb(15, 23, 42))
                            : new SolidColorBrush(Color.FromRgb(203, 213, 225));
                    }
                }

                List<string> keys = parseKeys(getActiveKey());
                string firstKey = keys.Count > 0 ? keys[0] : "";
                string resolved = selectedProvider == "Auto-Detect" ? detectFromKey(firstKey) : selectedProvider;
                string modelShow = string.IsNullOrEmpty(txtModel.Text.Trim()) ? defaultModelFor(resolved) : txtModel.Text.Trim();
                bool hasKey = keys.Count > 0 || resolved == "Custom (OpenAI-Compatible)";

                string countLabel = keys.Count == 1 ? "1 key" : keys.Count + " keys";
                lblDetected.Text = countLabel + "  •  " + resolved + "  •  " + modelShow;
                homeProviderName.Text = resolved == "Custom (OpenAI-Compatible)" ? "Local Ollama" : resolved;
                homeProviderModel.Text = keys.Count > 1 ? countLabel + " (auto-rotate)  •  " + modelShow : modelShow;

                if (hasKey)
                {
                    statusPill.Background = new SolidColorBrush(Color.FromRgb(255, 146, 20));
                    statusPillText.Text = keys.Count > 1 ? keys.Count + " KEYS  •  ROTATING" : resolved.ToUpper() + "  •  ACTIVE";
                }
                else
                {
                    statusPill.Background = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                    statusPillText.Text = "API KEY NEEDED";
                }
            };

            // Parse log events into clean timeline entries
            Func<int, string, List<string[]>> loadLogEntries = delegate(int maxCount, string filter)
            {
                List<string[]> items = new List<string[]>();
                string logPath = System.IO.Path.Combine(baseDir, "shirSEARCH.log");
                if (!File.Exists(logPath)) return items;
                try
                {
                    string[] lines = File.ReadAllLines(logPath);
                    string f = (filter ?? "").Trim().ToLower();
                    for (int i = lines.Length - 1; i >= 0 && items.Count < maxCount; i--)
                    {
                        string line = lines[i];
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        bool interesting = line.Contains("Solution successfully updated") ||
                                           line.Contains("Error during scan/solve:") ||
                                           line.Contains("Saved config") ||
                                           line.Contains("started in Stealth");
                        if (!interesting) continue;
                        if (!string.IsNullOrEmpty(f) && !line.ToLower().Contains(f)) continue;

                        Match m = Regex.Match(line, @"^\[(.*?)\]\s*(.*)$");
                        string ts = m.Success ? m.Groups[1].Value : "";
                        string msg = m.Success ? m.Groups[2].Value : line;
                        string timeShort = ts.Length >= 19 ? ts.Substring(11, 5).Replace('.', ':') : ts;

                        string badge = "OK";
                        string status = "Completed";
                        if (msg.Contains("Solution successfully updated on Taskbar:"))
                        {
                            Match bm = Regex.Match(msg, @"Taskbar:\s*([A-D])");
                            badge = bm.Success ? bm.Groups[1].Value : "OK";
                            status = "Option " + badge;
                            msg = "Screen scanned and updated Taskbar badge to " + status + ".";
                        }
                        else if (msg.Contains("Error during scan/solve:"))
                        {
                            badge = "!";
                            status = "Error";
                            if (msg.Length > 105) msg = msg.Substring(0, 102) + "...";
                        }
                        else if (msg.Contains("Saved config"))
                        {
                            badge = "S";
                            status = "Configured";
                        }
                        else if (msg.Contains("started in Stealth"))
                        {
                            badge = "R";
                            status = "Ready";
                            msg = "shirSEARCH started silently in background.";
                        }
                        items.Add(new string[] { timeShort, badge, status, msg });
                    }
                }
                catch { }
                return items;
            };

            Action<StackPanel, int, string> populateTimeline = delegate(StackPanel target, int maxCount, string filter)
            {
                target.Children.Clear();
                List<string[]> entries = loadLogEntries(maxCount, filter);
                if (entries.Count == 0)
                {
                    target.Children.Add(new TextBlock()
                    {
                        Text = "No scans yet. Press Ctrl+Win+Alt (or click Test Scan) to begin.",
                        Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                        FontSize = 12,
                        Margin = new Thickness(12, 24, 12, 0),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    return;
                }

                for (int i = 0; i < entries.Count; i++)
                {
                    string[] e = entries[i];
                    bool isFirst = (i == 0);
                    Color dotCol = answerColorFor(e[1]);

                    Border card = new Border()
                    {
                        CornerRadius = new CornerRadius(16),
                        Padding = new Thickness(16, 13, 16, 13),
                        Margin = new Thickness(0, 0, 0, isFirst ? 10 : 6),
                        Background = isFirst
                            ? (Brush)new SolidColorBrush(Color.FromArgb(220, 30, 41, 68))
                            : Brushes.Transparent,
                        BorderBrush = isFirst
                            ? (Brush)new SolidColorBrush(Color.FromArgb(46, 255, 255, 255))
                            : Brushes.Transparent,
                        BorderThickness = isFirst ? new Thickness(1) : new Thickness(0)
                    };
                    if (isFirst)
                    {
                        card.Effect = new DropShadowEffect()
                        {
                            Color = Colors.Black,
                            BlurRadius = 18,
                            ShadowDepth = 4,
                            Opacity = 0.35
                        };
                    }

                    Grid row = new Grid();
                    row.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(60) });
                    row.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(32) });
                    row.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition() { Width = GridLength.Auto });

                    // Time
                    TextBlock tTb = new TextBlock()
                    {
                        Text = e[0],
                        Foreground = isFirst
                            ? new SolidColorBrush(Color.FromRgb(241, 245, 249))
                            : new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                        FontWeight = isFirst ? FontWeights.Bold : FontWeights.Medium,
                        FontSize = 11.5,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(tTb, 0);

                    // Timeline Dot
                    Border dot = new Border()
                    {
                        Width = isFirst ? 12 : 9,
                        Height = isFirst ? 12 : 9,
                        CornerRadius = new CornerRadius(8),
                        BorderBrush = new SolidColorBrush(isFirst ? dotCol : Color.FromRgb(71, 85, 105)),
                        BorderThickness = new Thickness(2.2),
                        Background = isFirst ? new SolidColorBrush(Color.FromArgb(65, dotCol.R, dotCol.G, dotCol.B)) : Brushes.Transparent,
                        VerticalAlignment = VerticalAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    Grid.SetColumn(dot, 1);

                    // Body
                    StackPanel sp = new StackPanel() { Margin = new Thickness(6, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                    if (isFirst)
                    {
                        TextBlock st = new TextBlock()
                        {
                            Text = "|  " + e[2],
                            Foreground = new SolidColorBrush(Color.FromRgb(165, 180, 252)),
                            FontSize = 11,
                            FontWeight = FontWeights.Bold,
                            Margin = new Thickness(0, 0, 0, 2)
                        };
                        sp.Children.Add(st);
                    }
                    sp.Children.Add(new TextBlock()
                    {
                        Text = e[3],
                        Foreground = isFirst
                            ? new SolidColorBrush(Color.FromRgb(226, 232, 240))
                            : new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap
                    });
                    Grid.SetColumn(sp, 2);

                    // Pill Badge
                    Border bPill = new Border()
                    {
                        Width = 28,
                        Height = 28,
                        CornerRadius = new CornerRadius(14),
                        Background = isFirst
                            ? (Brush)new SolidColorBrush(dotCol)
                            : new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    bPill.Child = new TextBlock()
                    {
                        Text = e[1],
                        Foreground = isFirst ? Brushes.White : new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(bPill, 3);

                    row.Children.Add(tTb);
                    row.Children.Add(dot);
                    row.Children.Add(sp);
                    row.Children.Add(bPill);
                    card.Child = row;
                    target.Children.Add(card);
                }
            };

            Action<string> selectTab = delegate(string tab)
            {
                viewHome.Visibility = tab == "home" ? Visibility.Visible : Visibility.Collapsed;
                viewProviders.Visibility = tab == "providers" ? Visibility.Visible : Visibility.Collapsed;
                viewHistory.Visibility = tab == "history" ? Visibility.Visible : Visibility.Collapsed;
                viewSettings.Visibility = tab == "settings" ? Visibility.Visible : Visibility.Collapsed;

                Border[] halos = new Border[] { haloHome, haloProviders, haloHistory, haloSettings };
                System.Windows.Shapes.Path[] icons = new System.Windows.Shapes.Path[] { iconHome, iconProviders, iconHistory, iconSettings };
                string[] names = new string[] { "home", "providers", "history", "settings" };

                for (int i = 0; i < names.Length; i++)
                {
                    bool act = names[i] == tab;
                    if (act)
                    {
                        RadialGradientBrush glow = new RadialGradientBrush();
                        glow.GradientStops.Add(new GradientStop(Color.FromRgb(96, 165, 250), 0));
                        glow.GradientStops.Add(new GradientStop(Color.FromRgb(37, 99, 235), 1));
                        halos[i].Background = glow;
                        halos[i].Effect = new DropShadowEffect()
                        {
                            Color = Color.FromRgb(59, 130, 246),
                            BlurRadius = 20,
                            ShadowDepth = 0,
                            Opacity = 0.75
                        };
                        icons[i].Stroke = Brushes.White;
                    }
                    else
                    {
                        halos[i].Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
                        halos[i].Effect = null;
                        icons[i].Stroke = new SolidColorBrush(Color.FromRgb(148, 163, 184));
                    }
                }

                if (tab == "home") populateTimeline(homeTimelinePanel, 4, "");
                if (tab == "history") populateTimeline(fullHistoryPanel, 30, txtSearch.Text);
            };

            // Initialize state
            pwdApiKey.Password = current.ApiKey ?? "";
            txtApiKey.Text = current.ApiKey ?? "";
            txtModel.Text = current.Model ?? "";
            txtEndpoint.Text = current.BaseUrl ?? "";
            badgeStatusText.Text = string.IsNullOrEmpty(current.LastAnswer) || current.LastAnswer == "?"
                ? "Idle — ready to scan"
                : "Last answer: Option " + current.LastAnswer;

            refreshProviderUI();
            selectTab("home");

            // Provider pill clicks
            foreach (KeyValuePair<string, Border> kv in providerPills)
            {
                string provName = kv.Key;
                kv.Value.MouseLeftButtonUp += delegate
                {
                    selectedProvider = provName;
                    if (provName == "Custom (OpenAI-Compatible)" && string.IsNullOrEmpty(txtEndpoint.Text.Trim()))
                    {
                        txtModel.Text = "qwen2.5vl";
                        txtEndpoint.Text = "http://localhost:11434/v1/chat/completions";
                    }
                    lblSaveToast.Text = "";
                    refreshProviderUI();
                };
            }

            // Nav clicks
            navHome.Click += delegate { selectTab("home"); };
            navProviders.Click += delegate { selectTab("providers"); };
            navHistory.Click += delegate { selectTab("history"); };
            navSettings.Click += delegate { selectTab("settings"); };

            // Home shortcuts
            btnHomeScan.Click += delegate { if (onTestScan != null) onTestScan(); };
            btnHomeConnect.Click += delegate { selectTab("providers"); };
            btnViewKeys.Click += delegate { selectTab("providers"); };
            btnHomeOllama.Click += delegate
            {
                selectedProvider = "Custom (OpenAI-Compatible)";
                txtModel.Text = "qwen2.5vl";
                txtEndpoint.Text = "http://localhost:11434/v1/chat/completions";
                pwdApiKey.Password = "";
                txtApiKey.Text = "";
                refreshProviderUI();
                selectTab("providers");
            };

            btnUseOllama.Click += delegate
            {
                selectedProvider = "Custom (OpenAI-Compatible)";
                txtModel.Text = "qwen2.5vl";
                txtEndpoint.Text = "http://localhost:11434/v1/chat/completions";
                pwdApiKey.Password = "";
                txtApiKey.Text = "";
                lblSaveToast.Text = "Local Ollama preset loaded — click Save Settings.";
                lblSaveToast.Foreground = new SolidColorBrush(Color.FromRgb(67, 83, 183));
                refreshProviderUI();
            };

            btnToggleKey.Click += delegate
            {
                txtApiKey.Text = "";
                pwdApiKey.Password = "";
                refreshProviderUI();
            };

            pwdApiKey.PasswordChanged += delegate { refreshProviderUI(); };
            txtApiKey.TextChanged += delegate { refreshProviderUI(); };
            txtModel.TextChanged += delegate { refreshProviderUI(); };

            btnSave.Click += delegate
            {
                ControlCenterConfig updated = new ControlCenterConfig()
                {
                    ApiKey = getActiveKey(),
                    Provider = selectedProvider,
                    Model = txtModel.Text.Trim(),
                    BaseUrl = txtEndpoint.Text.Trim()
                };
                if (onSave != null) onSave(updated);
                lblSaveToast.Text = "Saved locally to config.json!";
                lblSaveToast.Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                refreshProviderUI();
            };

            txtSearch.TextChanged += delegate { populateTimeline(fullHistoryPanel, 30, txtSearch.Text); };
            btnRefreshHistory.Click += delegate { populateTimeline(fullHistoryPanel, 30, txtSearch.Text); };

            btnOpenFolder.Click += delegate { try { Process.Start("explorer.exe", baseDir); } catch { } };
            btnOpenLog.Click += delegate
            {
                string lp = System.IO.Path.Combine(baseDir, "shirSEARCH.log");
                try { if (File.Exists(lp)) Process.Start("notepad.exe", lp); } catch { }
            };
            btnResetHud.Click += delegate
            {
                if (onResetBadge != null) onResetBadge();
                badgeStatusText.Text = "Badge reset to idle";
            };

            win.Effect = new DropShadowEffect()
            {
                Color = Colors.Black,
                BlurRadius = 42,
                ShadowDepth = 10,
                Opacity = 0.72
            };

            win.ShowDialog();
        }

        private static string BuildXaml()
        {
            return @"<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='shirSEARCH'
        Width='960' Height='630'
        WindowStartupLocation='CenterScreen'
        WindowStyle='None'
        AllowsTransparency='True'
        Background='Transparent'
        ResizeMode='NoResize'
        FontFamily='Segoe UI'>
  <Window.Resources>
    <Style x:Key='DarkPillBtn' TargetType='Button'>
      <Setter Property='Background' Value='#F1F5F9'/>
      <Setter Property='Foreground' Value='#0F172A'/>
      <Setter Property='FontSize' Value='10.5'/>
      <Setter Property='FontWeight' Value='Bold'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='b' Background='{TemplateBinding Background}' CornerRadius='18' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Background' Value='#FFFFFF'/>
              </Trigger>
              <Trigger Property='IsPressed' Value='True'>
                <Setter TargetName='b' Property='Opacity' Value='0.85'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='LightPillBtn' TargetType='Button'>
      <Setter Property='Background' Value='#22FFFFFF'/>
      <Setter Property='Foreground' Value='#E2E8F0'/>
      <Setter Property='FontSize' Value='10.5'/>
      <Setter Property='FontWeight' Value='Bold'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='BorderThickness' Value='1'/>
      <Setter Property='BorderBrush' Value='#2EFFFFFF'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='18' Padding='{TemplateBinding Padding}'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'>
                <Setter TargetName='b' Property='Background' Value='#38FFFFFF'/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key='RailBtn' TargetType='Button'>
      <Setter Property='Background' Value='Transparent'/>
      <Setter Property='BorderThickness' Value='0'/>
      <Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Width' Value='42'/>
      <Setter Property='Height' Value='42'/>
      <Setter Property='Margin' Value='0,0,0,12'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='Button'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>

  <!-- Outer Dark Frosted Glass Shell -->
  <Border Margin='20' CornerRadius='26' BorderBrush='#2EFFFFFF' BorderThickness='1.2'>
    <Border.Background>
      <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
        <GradientStop Color='#151C2E' Offset='0'/>
        <GradientStop Color='#0E1422' Offset='0.55'/>
        <GradientStop Color='#090D18' Offset='1'/>
      </LinearGradientBrush>
    </Border.Background>

    <Grid>
      <Grid.ColumnDefinitions>
        <ColumnDefinition Width='76'/>
        <ColumnDefinition Width='*'/>
      </Grid.ColumnDefinitions>

      <!-- Subtle Ambient Glow -->
      <Border Grid.ColumnSpan='2' CornerRadius='26' IsHitTestVisible='False'>
        <Border.Background>
          <RadialGradientBrush Center='0.82,0.12' RadiusX='0.55' RadiusY='0.55'>
            <GradientStop Color='#263B82F6' Offset='0'/>
            <GradientStop Color='#00090D18' Offset='1'/>
          </RadialGradientBrush>
        </Border.Background>
      </Border>

      <!-- Left Slim Icon Rail Sidebar -->
      <Border Grid.Column='0' BorderBrush='#18FFFFFF' BorderThickness='0,0,1,0' CornerRadius='26,0,0,26'>
        <Border.Background>
          <LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>
            <GradientStop Color='#14FFFFFF' Offset='0'/>
            <GradientStop Color='#06FFFFFF' Offset='1'/>
          </LinearGradientBrush>
        </Border.Background>
        <DockPanel Margin='0,22,0,22'>
          <!-- App Logo Tile -->
          <Border DockPanel.Dock='Top' Width='42' Height='42' CornerRadius='14' Background='#1E2942' BorderBrush='#2EFFFFFF' BorderThickness='1' HorizontalAlignment='Center' Margin='0,0,0,34'>
            <Border.Effect>
              <DropShadowEffect Color='#3B82F6' BlurRadius='14' ShadowDepth='0' Opacity='0.35'/>
            </Border.Effect>
            <Path Data='M12 2L14.3 9.2L21.5 11.5L14.3 13.8L12 21L9.7 13.8L2.5 11.5L9.7 9.2Z' Fill='#F8FAFC' Stretch='Uniform' Margin='11'/>
          </Border>

          <!-- Bottom Status Dot Avatar -->
          <Border DockPanel.Dock='Bottom' Width='36' Height='36' CornerRadius='18' Background='#2563EB' HorizontalAlignment='Center'>
            <TextBlock Text='S' Foreground='White' FontWeight='Bold' FontSize='14' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>

          <!-- Navigation Icons -->
          <StackPanel HorizontalAlignment='Center'>
            <Button x:Name='NavHome' Style='{StaticResource RailBtn}' ToolTip='Overview'>
              <Border x:Name='HaloHome' Width='38' Height='38' CornerRadius='19' Background='#2563EB'>
                <Path x:Name='IconHome' Data='M3 10.5L12 3l9 7.5V20a1 1 0 0 1-1 1h-5.5v-6h-5v6H4a1 1 0 0 1-1-1z' Stroke='#FFFFFF' StrokeThickness='1.8' Fill='Transparent' Width='16' Height='16' Stretch='Uniform'/>
              </Border>
            </Button>
            <Button x:Name='NavProviders' Style='{StaticResource RailBtn}' ToolTip='Providers &amp; API Keys'>
              <Border x:Name='HaloProviders' Width='38' Height='38' CornerRadius='19' Background='#14FFFFFF'>
                <Path x:Name='IconProviders' Data='M12 2L14.3 9.2L21.5 11.5L14.3 13.8L12 21L9.7 13.8L2.5 11.5L9.7 9.2Z' Stroke='#94A3B8' StrokeThickness='1.7' Fill='Transparent' Width='15' Height='15' Stretch='Uniform'/>
              </Border>
            </Button>
            <Button x:Name='NavHistory' Style='{StaticResource RailBtn}' ToolTip='Scan History'>
              <Border x:Name='HaloHistory' Width='38' Height='38' CornerRadius='19' Background='#14FFFFFF'>
                <Path x:Name='IconHistory' Data='M5 4h14a1 1 0 0 1 1 1v15l-8-4-8 4V5a1 1 0 0 1 1-1z' Stroke='#94A3B8' StrokeThickness='1.7' Fill='Transparent' Width='14' Height='14' Stretch='Uniform'/>
              </Border>
            </Button>
            <Button x:Name='NavSettings' Style='{StaticResource RailBtn}' ToolTip='System &amp; About'>
              <Border x:Name='HaloSettings' Width='38' Height='38' CornerRadius='19' Background='#14FFFFFF'>
                <Path x:Name='IconSettings' Data='M4 6h16M4 12h16M4 18h16 M8 4v4 M16 10v4 M10 16v4' Stroke='#94A3B8' StrokeThickness='1.7' Fill='Transparent' Width='15' Height='15' Stretch='Uniform'/>
              </Border>
            </Button>
          </StackPanel>
        </DockPanel>
      </Border>

      <!-- Main Content Panel -->
      <Grid Grid.Column='1'>
        <Grid.RowDefinitions>
          <RowDefinition Height='76'/>
          <RowDefinition Height='*'/>
        </Grid.RowDefinitions>

        <!-- Drag Bar -->
        <Border x:Name='DragBar' Grid.Row='0' Background='Transparent' Padding='32,20,24,0'>
          <DockPanel>
            <StackPanel DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center'>
              <Border x:Name='StatusPill' Background='#F59E0B' CornerRadius='13' Padding='13,6' Margin='0,0,18,0'>
                <TextBlock x:Name='StatusPillText' Text='GROQ  •  ACTIVE' Foreground='White' FontSize='9.5' FontWeight='Bold'/>
              </Border>
              <Button x:Name='BtnMin' Content='—' Width='28' Height='28' Background='Transparent' Foreground='#94A3B8' BorderThickness='0' Cursor='Hand' FontSize='12'/>
              <Button x:Name='BtnClose' Content='✕' Width='28' Height='28' Background='Transparent' Foreground='#94A3B8' BorderThickness='0' Cursor='Hand' FontSize='12' Margin='4,0,0,0'/>
            </StackPanel>
            <StackPanel VerticalAlignment='Center'>
              <TextBlock x:Name='GreetingText' Text='Good evening, shirSEARCH!' Foreground='#C7D2FE' FontSize='22' FontWeight='SemiBold'/>
            </StackPanel>
          </DockPanel>
        </Border>

        <!-- Active View Container -->
        <Grid Grid.Row='1' Margin='32,12,28,26'>

          <!-- VIEW 1: HOME BENTO -->
          <Grid x:Name='ViewHome'>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width='*'/>
              <ColumnDefinition Width='226'/>
            </Grid.ColumnDefinitions>

            <!-- Left Frosted Timeline Card -->
            <Border Grid.Column='0' Margin='0,0,16,0' CornerRadius='24' BorderBrush='#1EFFFFFF' BorderThickness='1.2' Padding='20,18'>
              <Border.Background>
                <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                  <GradientStop Color='#1AFFFFFF' Offset='0'/>
                  <GradientStop Color='#0BFFFFFF' Offset='1'/>
                </LinearGradientBrush>
              </Border.Background>
              <DockPanel>
                <DockPanel DockPanel.Dock='Top' Margin='4,0,4,14'>
                  <Button x:Name='BtnHomeScan' DockPanel.Dock='Right' Style='{StaticResource DarkPillBtn}' Content='TEST SCAN' Padding='16,7'/>
                  <StackPanel>
                    <TextBlock Text='Activity' Foreground='#F8FAFC' FontSize='14' FontWeight='Bold'/>
                    <TextBlock Text='Recent screen scans and Taskbar updates' Foreground='#94A3B8' FontSize='11' Margin='0,2,0,0'/>
                  </StackPanel>
                </DockPanel>
                <ScrollViewer VerticalScrollBarVisibility='Auto'>
                  <StackPanel x:Name='HomeTimelinePanel'/>
                </ScrollViewer>
              </DockPanel>
            </Border>

            <!-- Right 2 Stacked Bento Cards -->
            <Grid Grid.Column='1'>
              <Grid.RowDefinitions>
                <RowDefinition Height='*'/>
                <RowDefinition Height='14'/>
                <RowDefinition Height='*'/>
              </Grid.RowDefinitions>

              <!-- Top Bento: Active Provider -->
              <Border Grid.Row='0' CornerRadius='22' BorderBrush='#1EFFFFFF' BorderThickness='1.2' Padding='20'>
                <Border.Background>
                  <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                    <GradientStop Color='#1CFFFFFF' Offset='0'/>
                    <GradientStop Color='#0AFFFFFF' Offset='1'/>
                  </LinearGradientBrush>
                </Border.Background>
                <DockPanel>
                  <StackPanel DockPanel.Dock='Bottom' Orientation='Horizontal'>
                    <Button x:Name='BtnHomeConnect' Width='36' Height='36' Style='{StaticResource DarkPillBtn}' Content='+' FontSize='17' Padding='0'/>
                    <Button x:Name='BtnViewKeys' Style='{StaticResource LightPillBtn}' Content='CONFIGURE' Padding='14,0' Height='36' Margin='10,0,0,0'/>
                  </StackPanel>
                  <StackPanel>
                    <TextBlock Text='Active provider' Foreground='#E2E8F0' FontSize='15' FontWeight='SemiBold'/>
                    <TextBlock x:Name='HomeProviderName' Text='Groq' Foreground='#A5B4FC' FontSize='19' FontWeight='Bold' Margin='0,8,0,2' TextTrimming='CharacterEllipsis'/>
                    <TextBlock x:Name='HomeProviderModel' Text='qwen/qwen3.8-27b' Foreground='#94A3B8' FontFamily='Consolas' FontSize='11' TextTrimming='CharacterEllipsis'/>
                  </StackPanel>
                </DockPanel>
              </Border>

              <!-- Bottom Bento: Local Ollama / Shortcuts -->
              <Border Grid.Row='2' CornerRadius='22' BorderBrush='#1EFFFFFF' BorderThickness='1.2' Padding='20'>
                <Border.Background>
                  <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                    <GradientStop Color='#18FFFFFF' Offset='0'/>
                    <GradientStop Color='#0AFFFFFF' Offset='1'/>
                  </LinearGradientBrush>
                </Border.Background>
                <DockPanel>
                  <Button x:Name='BtnHomeOllama' DockPanel.Dock='Bottom' Style='{StaticResource LightPillBtn}' Content='USE LOCAL OLLAMA' Padding='0,10' HorizontalAlignment='Stretch'/>
                  <StackPanel>
                    <TextBlock Text='Did you know?' Foreground='#E2E8F0' FontSize='15' FontWeight='SemiBold'/>
                    <TextBlock Text='Press Ctrl+Win+Alt or F9 anytime to scan silently. You can also run locally via Ollama with zero API keys.' Foreground='#94A3B8' FontSize='11.5' TextWrapping='Wrap' Margin='0,8,0,0'/>
                  </StackPanel>
                </DockPanel>
              </Border>
            </Grid>
          </Grid>

          <!-- VIEW 2: PROVIDERS & KEYS -->
          <Grid x:Name='ViewProviders' Visibility='Collapsed'>
            <StackPanel>
              <TextBlock Text='Complete your setup to get the most out of shirSEARCH' Foreground='#F1F5F9' FontSize='18' FontWeight='SemiBold' Margin='0,0,0,14'/>

              <!-- Provider Selector Pills -->
              <WrapPanel Margin='0,0,0,14'>
                <Border x:Name='PillAuto' CornerRadius='16' Padding='15,8' Margin='0,0,8,8' Background='#F1F5F9' Cursor='Hand'><TextBlock Text='Auto-Detect' Foreground='#0F172A' FontSize='11.5' FontWeight='SemiBold'/></Border>
                <Border x:Name='PillGemini' CornerRadius='16' Padding='15,8' Margin='0,0,8,8' Background='#1AFFFFFF' Cursor='Hand'><TextBlock Text='Google Gemini' Foreground='#CBD5E1' FontSize='11.5' FontWeight='SemiBold'/></Border>
                <Border x:Name='PillOpenAI' CornerRadius='16' Padding='15,8' Margin='0,0,8,8' Background='#1AFFFFFF' Cursor='Hand'><TextBlock Text='OpenAI' Foreground='#CBD5E1' FontSize='11.5' FontWeight='SemiBold'/></Border>
                <Border x:Name='PillClaude' CornerRadius='16' Padding='15,8' Margin='0,0,8,8' Background='#1AFFFFFF' Cursor='Hand'><TextBlock Text='Anthropic Claude' Foreground='#CBD5E1' FontSize='11.5' FontWeight='SemiBold'/></Border>
                <Border x:Name='PillOpenRouter' CornerRadius='16' Padding='15,8' Margin='0,0,8,8' Background='#1AFFFFFF' Cursor='Hand'><TextBlock Text='OpenRouter' Foreground='#CBD5E1' FontSize='11.5' FontWeight='SemiBold'/></Border>
                <Border x:Name='PillGroq' CornerRadius='16' Padding='15,8' Margin='0,0,8,8' Background='#1AFFFFFF' Cursor='Hand'><TextBlock Text='Groq' Foreground='#CBD5E1' FontSize='11.5' FontWeight='SemiBold'/></Border>
                <Border x:Name='PillOllama' CornerRadius='16' Padding='15,8' Margin='0,0,8,8' Background='#1AFFFFFF' Cursor='Hand'><TextBlock Text='Local Ollama' Foreground='#CBD5E1' FontSize='11.5' FontWeight='SemiBold'/></Border>
              </WrapPanel>

              <!-- Frosted Config Card -->
              <Border CornerRadius='24' BorderBrush='#22FFFFFF' BorderThickness='1.2' Padding='24,22'>
                <Border.Background>
                  <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                    <GradientStop Color='#1DFFFFFF' Offset='0'/>
                    <GradientStop Color='#0CFFFFFF' Offset='1'/>
                  </LinearGradientBrush>
                </Border.Background>
                <StackPanel>
                  <DockPanel Margin='0,0,0,6'>
                    <TextBlock x:Name='LblDetected' DockPanel.Dock='Right' Text='0 keys  •  Google Gemini' Foreground='#A5B4FC' FontSize='11.5' FontWeight='Bold'/>
                    <TextBlock Text='API Keys (one per line — auto-rotates on 429)' Foreground='#F1F5F9' FontSize='12.5' FontWeight='Bold'/>
                  </DockPanel>
                  <Grid Margin='0,0,0,14'>
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width='*'/>
                      <ColumnDefinition Width='84'/>
                    </Grid.ColumnDefinitions>
                    <Border Grid.Column='0' Background='#B00B101D' BorderBrush='#2EFFFFFF' BorderThickness='1' CornerRadius='14' Padding='4,4'>
                      <Grid>
                        <PasswordBox x:Name='PwdApiKey' Height='32' Background='Transparent' Foreground='#F8FAFC' CaretBrush='#F8FAFC' BorderThickness='0' Padding='10,6' FontFamily='Consolas' FontSize='12' Visibility='Collapsed'/>
                        <TextBox x:Name='TxtApiKey' Height='70' AcceptsReturn='True' VerticalScrollBarVisibility='Auto' Background='Transparent' Foreground='#F8FAFC' CaretBrush='#F8FAFC' BorderThickness='0' Padding='10,6' FontFamily='Consolas' FontSize='11.5'/>
                      </Grid>
                    </Border>
                    <Button x:Name='BtnToggleKey' Grid.Column='1' Style='{StaticResource LightPillBtn}' Content='CLEAR' Height='36' VerticalAlignment='Top' Margin='10,0,0,0'/>
                  </Grid>

                  <UniformGrid Columns='2' Margin='0,0,0,18'>
                    <StackPanel Margin='0,0,10,0'>
                      <TextBlock Text='Model Override (optional)' Foreground='#94A3B8' FontSize='11.5' FontWeight='SemiBold' Margin='0,0,0,6'/>
                      <Border Background='#B00B101D' BorderBrush='#2EFFFFFF' BorderThickness='1' CornerRadius='14' Padding='4,2'>
                        <TextBox x:Name='TxtModel' Height='30' Background='Transparent' Foreground='#F8FAFC' CaretBrush='#F8FAFC' BorderThickness='0' Padding='10,5' FontFamily='Consolas' FontSize='11.5'/>
                      </Border>
                    </StackPanel>
                    <StackPanel Margin='10,0,0,0'>
                      <TextBlock Text='Endpoint URL (optional)' Foreground='#94A3B8' FontSize='11.5' FontWeight='SemiBold' Margin='0,0,0,6'/>
                      <Border Background='#B00B101D' BorderBrush='#2EFFFFFF' BorderThickness='1' CornerRadius='14' Padding='4,2'>
                        <TextBox x:Name='TxtEndpoint' Height='30' Background='Transparent' Foreground='#F8FAFC' CaretBrush='#F8FAFC' BorderThickness='0' Padding='10,5' FontFamily='Consolas' FontSize='11.5'/>
                      </Border>
                    </StackPanel>
                  </UniformGrid>

                  <DockPanel>
                    <StackPanel DockPanel.Dock='Right' Orientation='Horizontal'>
                      <Button x:Name='BtnUseOllama' Style='{StaticResource LightPillBtn}' Content='LOCAL PRESET' Padding='18,10' Margin='0,0,10,0'/>
                      <Button x:Name='BtnSave' Style='{StaticResource DarkPillBtn}' Content='SAVE SETTINGS' Padding='24,10'/>
                    </StackPanel>
                    <TextBlock x:Name='LblSaveToast' Text='Stored locally in config.json — never uploaded.' Foreground='#94A3B8' FontSize='11.5' VerticalAlignment='Center'/>
                  </DockPanel>
                </StackPanel>
              </Border>
            </StackPanel>
          </Grid>

          <!-- VIEW 3: FULL HISTORY -->
          <Grid x:Name='ViewHistory' Visibility='Collapsed'>
            <Border CornerRadius='24' BorderBrush='#22FFFFFF' BorderThickness='1.2' Padding='22,18'>
              <Border.Background>
                <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                  <GradientStop Color='#1DFFFFFF' Offset='0'/>
                  <GradientStop Color='#0CFFFFFF' Offset='1'/>
                </LinearGradientBrush>
              </Border.Background>
              <Grid>
                <Grid.RowDefinitions>
                  <RowDefinition Height='50'/>
                  <RowDefinition Height='*'/>
                </Grid.RowDefinitions>
                <DockPanel Grid.Row='0' Margin='0,0,0,12'>
                  <Button x:Name='BtnRefreshHistory' DockPanel.Dock='Right' Style='{StaticResource DarkPillBtn}' Content='REFRESH' Padding='18,0' Height='36' Margin='10,0,0,0'/>
                  <Border Background='#B00B101D' BorderBrush='#2EFFFFFF' BorderThickness='1' CornerRadius='16' Padding='8,2'>
                    <TextBox x:Name='TxtSearch' Height='30' Background='Transparent' Foreground='#F8FAFC' CaretBrush='#F8FAFC' BorderThickness='0' Padding='8,5' FontSize='12'/>
                  </Border>
                </DockPanel>
                <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Auto'>
                  <StackPanel x:Name='FullHistoryPanel'/>
                </ScrollViewer>
              </Grid>
            </Border>
          </Grid>

          <!-- VIEW 4: SYSTEM & ABOUT -->
          <Grid x:Name='ViewSettings' Visibility='Collapsed'>
            <Border CornerRadius='24' BorderBrush='#22FFFFFF' BorderThickness='1.2' Padding='28,24'>
              <Border.Background>
                <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
                  <GradientStop Color='#1DFFFFFF' Offset='0'/>
                  <GradientStop Color='#0CFFFFFF' Offset='1'/>
                </LinearGradientBrush>
              </Border.Background>
              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width='*'/>
                  <ColumnDefinition Width='*'/>
                </Grid.ColumnDefinitions>

                <StackPanel Grid.Column='0' Margin='0,0,24,0'>
                  <TextBlock Text='shirSEARCH Suite' Foreground='#94A3B8' FontSize='12' FontWeight='SemiBold'/>
                  <TextBlock Text='System' Foreground='#F8FAFC' FontSize='26' FontWeight='Bold' Margin='0,2,0,14'/>
                  <TextBlock x:Name='BadgeStatusText' Text='Idle — ready to scan' Foreground='#A5B4FC' FontSize='13' FontWeight='SemiBold' Margin='0,0,0,20'/>

                  <Button x:Name='BtnOpenFolder' Style='{StaticResource DarkPillBtn}' Content='OPEN APP FOLDER' Padding='0,12' Margin='0,0,0,10' HorizontalAlignment='Stretch'/>
                  <Button x:Name='BtnOpenLog' Style='{StaticResource LightPillBtn}' Content='VIEW SHIRSEARCH.LOG' Padding='0,12' Margin='0,0,0,10' HorizontalAlignment='Stretch'/>
                  <Button x:Name='BtnResetHud' Style='{StaticResource LightPillBtn}' Content='RESET TASKBAR BADGE' Padding='0,12' HorizontalAlignment='Stretch'/>
                </StackPanel>

                <StackPanel Grid.Column='1' VerticalAlignment='Center'>
                  <Border BorderBrush='#18FFFFFF' BorderThickness='0,0,0,1' Padding='0,11'>
                    <StackPanel Orientation='Horizontal'>
                      <Border Width='34' Height='34' CornerRadius='17' Background='#10B981' Margin='0,0,14,0'><TextBlock Text='A' Foreground='White' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
                      <TextBlock Text='Option A  —  Emerald Badge' Foreground='#E2E8F0' FontSize='13' FontWeight='SemiBold' VerticalAlignment='Center'/>
                    </StackPanel>
                  </Border>
                  <Border BorderBrush='#18FFFFFF' BorderThickness='0,0,0,1' Padding='0,11'>
                    <StackPanel Orientation='Horizontal'>
                      <Border Width='34' Height='34' CornerRadius='17' Background='#3B82F6' Margin='0,0,14,0'><TextBlock Text='B' Foreground='White' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
                      <TextBlock Text='Option B  —  Royal Blue Badge' Foreground='#E2E8F0' FontSize='13' FontWeight='SemiBold' VerticalAlignment='Center'/>
                    </StackPanel>
                  </Border>
                  <Border BorderBrush='#18FFFFFF' BorderThickness='0,0,0,1' Padding='0,11'>
                    <StackPanel Orientation='Horizontal'>
                      <Border Width='34' Height='34' CornerRadius='17' Background='#8B5CF6' Margin='0,0,14,0'><TextBlock Text='C' Foreground='White' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
                      <TextBlock Text='Option C  —  Violet Badge' Foreground='#E2E8F0' FontSize='13' FontWeight='SemiBold' VerticalAlignment='Center'/>
                    </StackPanel>
                  </Border>
                  <Border Padding='0,11'>
                    <StackPanel Orientation='Horizontal'>
                      <Border Width='34' Height='34' CornerRadius='17' Background='#F97316' Margin='0,0,14,0'><TextBlock Text='D' Foreground='White' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
                      <TextBlock Text='Option D  —  Amber Badge' Foreground='#E2E8F0' FontSize='13' FontWeight='SemiBold' VerticalAlignment='Center'/>
                    </StackPanel>
                  </Border>
                </StackPanel>
              </Grid>
            </Border>
          </Grid>

        </Grid>
      </Grid>
    </Grid>
  </Border>
</Window>";
        }
    }
}
