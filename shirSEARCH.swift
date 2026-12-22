import Cocoa
import Foundation
import CoreGraphics

// ============================================================================
// shirSEARCH for macOS
// Stealth Whole-Screen AI Question Solver & Menu Bar HUD
// Supports: Gemini, OpenAI, Anthropic Claude, OpenRouter, Groq, Custom
// ============================================================================

enum AIProvider: String, CaseIterable {
    case auto = "Auto-Detect"
    case gemini = "Google Gemini"
    case openai = "OpenAI"
    case anthropic = "Anthropic Claude"
    case openrouter = "OpenRouter"
    case groq = "Groq"
    case custom = "Custom (OpenAI-Compatible)"

    var defaultModel: String {
        switch self {
        case .auto:       return ""
        case .gemini:     return "gemini-2.5-flash-lite"
        case .openai:     return "gpt-4o-mini"
        case .anthropic:  return "claude-sonnet-4-20250514"
        case .openrouter: return "google/gemini-2.5-flash"
        case .groq:       return "meta-llama/llama-4-scout-17b-16e-instruct"
        case .custom:     return "gpt-4o-mini"
        }
    }

    var defaultBaseURL: String {
        switch self {
        case .auto:       return ""
        case .gemini:     return "https://generativelanguage.googleapis.com/v1beta"
        case .openai:     return "https://api.openai.com/v1/chat/completions"
        case .anthropic:  return "https://api.anthropic.com/v1/messages"
        case .openrouter: return "https://openrouter.ai/api/v1/chat/completions"
        case .groq:       return "https://api.groq.com/openai/v1/chat/completions"
        case .custom:     return "http://localhost:11434/v1/chat/completions"
        }
    }

    static func detect(from key: String) -> AIProvider {
        let trimmed = key.trimmingCharacters(in: .whitespacesAndNewlines)
        if trimmed.hasPrefix("AIza") { return .gemini }
        if trimmed.hasPrefix("sk-ant-") { return .anthropic }
        if trimmed.hasPrefix("sk-or-") { return .openrouter }
        if trimmed.hasPrefix("gsk_") { return .groq }
        if trimmed.hasPrefix("sk-") { return .openai }
        return .openai
    }
}

struct AppConfig: Codable {
    var apiKey: String
    var provider: String
    var model: String
    var baseURL: String
}

class AppDelegate: NSObject, NSApplicationDelegate {
    var statusItem: NSStatusItem!
    var settingsWindow: NSWindow?

    var apiKeyField: NSTextField?
    var providerPopup: NSPopUpButton?
    var modelField: NSTextField?
    var baseURLField: NSTextField?
    var statusLabel: NSTextField?

    var currentApiKey: String = ""
    var selectedProvider: AIProvider = .auto
    var customModel: String = ""
    var customBaseURL: String = ""

    var isProcessing: Bool = false
    var pollerThread: Thread?
    var isPollerRunning: Bool = true
    var lastTriggerTime: TimeInterval = 0

    let launchAgentIdentifier = "com.shirish.shirsearch"
    let systemPrompt = "Analyze this screen capture immediately. Find the main multiple-choice or true/false question. Answer with ONLY a single line in this exact format: [ANSWER: X] Reasoning. Where X is A, B, C, or D (or True/False). Keep explanation strictly under 15 words. Be accurate and fast."

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)

        loadConfig()
        setupStatusBar()
        checkScreenRecordingPermission(promptIfNeeded: false)
        startKeyPoller()
        logToFile("shirSEARCH macOS started. Provider=\(resolvedProvider().rawValue), keySet=\(!currentApiKey.isEmpty)")

        // Show Settings window automatically on first run when no API key is configured
        // so opening shirSEARCH from Apps/Finder always gives immediate visible feedback.
        if currentApiKey.isEmpty {
            DispatchQueue.main.async {
                self.showSettingsWindow()
            }
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        // Double-clicking shirSEARCH.app in Finder/Apps while running opens Settings.
        showSettingsWindow()
        return true
    }

    func applicationWillTerminate(_ notification: Notification) {
        isPollerRunning = false
        pollerThread?.cancel()
    }

    // MARK: - Provider Resolution
    func resolvedProvider() -> AIProvider {
        if selectedProvider == .auto {
            return AIProvider.detect(from: currentApiKey)
        }
        return selectedProvider
    }

    func resolvedModel(for provider: AIProvider) -> String {
        let trimmed = customModel.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? provider.defaultModel : trimmed
    }

    func resolvedBaseURL(for provider: AIProvider) -> String {
        let trimmed = customBaseURL.trimmingCharacters(in: .whitespacesAndNewlines)
        return trimmed.isEmpty ? provider.defaultBaseURL : trimmed
    }

    // MARK: - Menu Bar Setup
    func setupStatusBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.isVisible = true
        statusItem.autosaveName = "shirSEARCHStatusItem"

        setIdleStatusIcon()
        rebuildMenu()
        logToFile("StatusBar item initialized. isVisible=\(statusItem.isVisible)")
    }

    func setIdleStatusIcon() {
        DispatchQueue.main.async { [weak self] in
            guard let self = self, let button = self.statusItem?.button else { return }
            if #available(macOS 11.0, *),
               let img = NSImage(systemSymbolName: "sparkle", accessibilityDescription: "shirSEARCH") {
                img.isTemplate = true
                button.image = img
                button.title = ""
            } else {
                button.image = nil
                button.title = "★"
            }
            button.toolTip = "shirSEARCH (\(self.resolvedProvider().rawValue) • Ready: Cmd+Ctrl+Opt or F9)"
        }
    }

    func updateStatusText(_ title: String, toolTip: String = "") {
        DispatchQueue.main.async { [weak self] in
            guard let self = self, let button = self.statusItem?.button else { return }
            button.image = nil
            button.title = title
            if !toolTip.isEmpty {
                button.toolTip = toolTip
            }
        }
    }

    func rebuildMenu() {
        let menu = NSMenu()

        let scanItem = NSMenuItem(title: "Scan Whole Screen (Cmd+Ctrl+Opt / F9)", action: #selector(menuTriggerScan), keyEquivalent: "")
        scanItem.target = self
        menu.addItem(scanItem)

        menu.addItem(NSMenuItem.separator())

        let settingsItem = NSMenuItem(title: "Settings & API Key...", action: #selector(showSettingsWindow), keyEquivalent: ",")
        settingsItem.target = self
        menu.addItem(settingsItem)

        let permItem = NSMenuItem(title: "Fix Screen Recording Permission...", action: #selector(showScreenRecordingPermissionAlert), keyEquivalent: "")
        permItem.target = self
        menu.addItem(permItem)

        let loginItem = NSMenuItem(title: "Start at Login", action: #selector(toggleLaunchAtLogin), keyEquivalent: "")
        loginItem.target = self
        loginItem.state = isLaunchAtLoginEnabled() ? .on : .off
        menu.addItem(loginItem)

        let resetItem = NSMenuItem(title: "Reset Icon", action: #selector(resetStatus), keyEquivalent: "")
        resetItem.target = self
        menu.addItem(resetItem)

        menu.addItem(NSMenuItem.separator())

        let quitItem = NSMenuItem(title: "Quit shirSEARCH", action: #selector(quitApp), keyEquivalent: "q")
        quitItem.target = self
        menu.addItem(quitItem)

        statusItem.menu = menu
    }

    @objc func resetStatus() {
        setIdleStatusIcon()
    }

    @objc func menuTriggerScan() {
        triggerScanAndSolve()
    }

    @objc func quitApp() {
        NSApplication.shared.terminate(nil)
    }

    // MARK: - Config Persistence (JSON + legacy apikey.txt fallback)
    func getAppDirectory() -> URL {
        return Bundle.main.bundleURL.deletingLastPathComponent()
    }

    func getUserFolderURL() -> URL {
        return FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".shirsearch")
    }

    func getConfigFileURL() -> URL {
        return getUserFolderURL().appendingPathComponent("config.json")
    }

    func loadConfig() {
        let configURL = getConfigFileURL()
        if let data = try? Data(contentsOf: configURL),
           let cfg = try? JSONDecoder().decode(AppConfig.self, from: data) {
            currentApiKey = cfg.apiKey.trimmingCharacters(in: .whitespacesAndNewlines)
            selectedProvider = AIProvider(rawValue: cfg.provider) ?? .auto
            customModel = cfg.model.trimmingCharacters(in: .whitespacesAndNewlines)
            customBaseURL = cfg.baseURL.trimmingCharacters(in: .whitespacesAndNewlines)
            if !currentApiKey.isEmpty {
                return
            }
        }

        // Fallback to legacy apikey.txt
        let legacyPaths = [
            getAppDirectory().appendingPathComponent("apikey.txt"),
            getUserFolderURL().appendingPathComponent("apikey.txt")
        ]
        for url in legacyPaths {
            if let key = try? String(contentsOf: url, encoding: .utf8) {
                let trimmed = key.trimmingCharacters(in: .whitespacesAndNewlines)
                if !trimmed.isEmpty {
                    currentApiKey = trimmed
                    selectedProvider = .auto
                    return
                }
            }
        }
    }

    func saveConfig() {
        let folder = getUserFolderURL()
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true, attributes: nil)

        let cfg = AppConfig(
            apiKey: currentApiKey,
            provider: selectedProvider.rawValue,
            model: customModel,
            baseURL: customBaseURL
        )

        if let data = try? JSONEncoder().encode(cfg) {
            try? data.write(to: getConfigFileURL(), options: .atomic)
        }

        // Keep legacy apikey.txt synced if key exists
        if !currentApiKey.isEmpty {
            let legacyURL = folder.appendingPathComponent("apikey.txt")
            try? currentApiKey.write(to: legacyURL, atomically: true, encoding: .utf8)
        }

        logToFile("Config saved. Provider=\(resolvedProvider().rawValue), model=\(resolvedModel(for: resolvedProvider()))")
    }

    // MARK: - Settings Window (Always visible when opened from Apps/Finder)
    @objc func showSettingsWindow() {
        if let win = settingsWindow {
            refreshSettingsFields()
            NSApp.activate(ignoringOtherApps: true)
            win.makeKeyAndOrderFront(nil)
            return
        }

        let win = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 480, height: 340),
            styleMask: [.titled, .closable, .miniaturizable],
            backing: .buffered,
            defer: false
        )
        win.title = "shirSEARCH Settings"
        win.center()
        win.isReleasedWhenClosed = false

        let content = NSView(frame: NSRect(x: 0, y: 0, width: 480, height: 340))
        win.contentView = content

        func makeLabel(_ text: String, x: CGFloat, y: CGFloat, w: CGFloat, bold: Bool = false) -> NSTextField {
            let lbl = NSTextField(labelWithString: text)
            lbl.frame = NSRect(x: x, y: y, width: w, height: 20)
            lbl.font = bold ? NSFont.boldSystemFont(ofSize: 13) : NSFont.systemFont(ofSize: 12)
            return lbl
        }

        content.addSubview(makeLabel("shirSEARCH — Multi-Provider AI Setup", x: 24, y: 300, w: 430, bold: true))
        let hint = makeLabel("Shortcuts: Cmd+Ctrl+Opt  •  Cmd+Opt+S  •  F9  (stealth Menu Bar HUD)", x: 24, y: 278, w: 430)
        hint.textColor = .secondaryLabelColor
        hint.font = NSFont.systemFont(ofSize: 11)
        content.addSubview(hint)

        // Provider picker
        content.addSubview(makeLabel("Provider:", x: 24, y: 240, w: 100))
        let popup = NSPopUpButton(frame: NSRect(x: 130, y: 236, width: 326, height: 26), pullsDown: false)
        for p in AIProvider.allCases {
            popup.addItem(withTitle: p.rawValue)
        }
        popup.target = self
        popup.action = #selector(providerChanged(_:))
        content.addSubview(popup)
        providerPopup = popup

        // API Key
        content.addSubview(makeLabel("API Key:", x: 24, y: 198, w: 100))
        let keyField = NSTextField(frame: NSRect(x: 130, y: 195, width: 326, height: 24))
        keyField.placeholderString = "Paste any key: AIza..., sk-..., sk-ant-..., sk-or-..., gsk_..."
        content.addSubview(keyField)
        apiKeyField = keyField

        // Model (optional override)
        content.addSubview(makeLabel("Model (opt.):", x: 24, y: 158, w: 100))
        let mField = NSTextField(frame: NSRect(x: 130, y: 155, width: 326, height: 24))
        mField.placeholderString = "Leave blank for provider default"
        content.addSubview(mField)
        modelField = mField

        // Base URL (optional override for custom/local endpoints)
        content.addSubview(makeLabel("Endpoint (opt.):", x: 24, y: 118, w: 105))
        let uField = NSTextField(frame: NSRect(x: 130, y: 115, width: 326, height: 24))
        uField.placeholderString = "Only needed for Custom (OpenAI-compatible)"
        content.addSubview(uField)
        baseURLField = uField

        // Status label
        let sLbl = makeLabel("", x: 24, y: 78, w: 432)
        sLbl.font = NSFont.systemFont(ofSize: 11)
        sLbl.textColor = .secondaryLabelColor
        content.addSubview(sLbl)
        statusLabel = sLbl

        // Buttons
        let permBtn = NSButton(title: "Screen Permission", target: self, action: #selector(showScreenRecordingPermissionAlert))
        permBtn.frame = NSRect(x: 20, y: 26, width: 145, height: 32)
        permBtn.bezelStyle = .rounded
        content.addSubview(permBtn)

        let testBtn = NSButton(title: "Test Scan", target: self, action: #selector(menuTriggerScan))
        testBtn.frame = NSRect(x: 175, y: 26, width: 95, height: 32)
        testBtn.bezelStyle = .rounded
        content.addSubview(testBtn)

        let saveBtn = NSButton(title: "Save Settings", target: self, action: #selector(saveFromWindow))
        saveBtn.frame = NSRect(x: 332, y: 26, width: 124, height: 32)
        saveBtn.bezelStyle = .rounded
        saveBtn.keyEquivalent = "\r"
        content.addSubview(saveBtn)

        settingsWindow = win
        refreshSettingsFields()

        NSApp.activate(ignoringOtherApps: true)
        win.makeKeyAndOrderFront(nil)
    }

    func refreshSettingsFields() {
        providerPopup?.selectItem(withTitle: selectedProvider.rawValue)
        apiKeyField?.stringValue = currentApiKey
        modelField?.stringValue = customModel
        baseURLField?.stringValue = customBaseURL

        let active = resolvedProvider()
        let permOK = hasScreenRecordingPermission()
        statusLabel?.stringValue = "Detected: \(active.rawValue) • Model: \(resolvedModel(for: active)) • Screen Capture: \(permOK ? "OK" : "Permission Needed")"
    }

    @objc func providerChanged(_ sender: NSPopUpButton) {
        if let title = sender.titleOfSelectedItem, let p = AIProvider(rawValue: title) {
            modelField?.placeholderString = p == .auto ? "Leave blank for provider default" : "Default: \(p.defaultModel)"
            baseURLField?.placeholderString = p == .auto ? "Only needed for Custom (OpenAI-compatible)" : p.defaultBaseURL
        }
    }

    @objc func saveFromWindow() {
        let key = apiKeyField?.stringValue.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        let providerTitle = providerPopup?.titleOfSelectedItem ?? AIProvider.auto.rawValue
        let model = modelField?.stringValue.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        let url = baseURLField?.stringValue.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""

        currentApiKey = key
        selectedProvider = AIProvider(rawValue: providerTitle) ?? .auto
        customModel = model
        customBaseURL = url

        saveConfig()
        setIdleStatusIcon()
        rebuildMenu()

        let active = resolvedProvider()
        statusLabel?.stringValue = "Saved! Active: \(active.rawValue) • Model: \(resolvedModel(for: active))"
        statusLabel?.textColor = .systemGreen
    }

    // MARK: - Launch at Login (macOS LaunchAgent)
    func launchAgentURL() -> URL {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return home.appendingPathComponent("Library/LaunchAgents/\(launchAgentIdentifier).plist")
    }

    func isLaunchAtLoginEnabled() -> Bool {
        return FileManager.default.fileExists(atPath: launchAgentURL().path)
    }

    @objc func toggleLaunchAtLogin() {
        let enabled = isLaunchAtLoginEnabled()
        let plistURL = launchAgentURL()

        if enabled {
            try? FileManager.default.removeItem(at: plistURL)
            logToFile("Launch at login disabled.")
        } else {
            let execPath = Bundle.main.executablePath ?? CommandLine.arguments[0]
            let plistContent = """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
                <key>Label</key>
                <string>\(launchAgentIdentifier)</string>
                <key>ProgramArguments</key>
                <array>
                    <string>\(execPath)</string>
                </array>
                <key>RunAtLoad</key>
                <true/>
                <key>KeepAlive</key>
                <false/>
            </dict>
            </plist>
            """

            let dir = plistURL.deletingLastPathComponent()
            try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true, attributes: nil)
            try? plistContent.write(to: plistURL, atomically: true, encoding: .utf8)
            logToFile("Launch at login enabled: \(execPath)")
        }

        rebuildMenu()
    }

    // MARK: - Global Key Poller
    func startKeyPoller() {
        pollerThread = Thread { [weak self] in
            while let self = self, self.isPollerRunning {
                let cmd = CGEventSource.keyState(.combinedSessionState, key: 0x37) ||
                          CGEventSource.keyState(.combinedSessionState, key: 0x36)
                let ctrl = CGEventSource.keyState(.combinedSessionState, key: 0x3B) ||
                           CGEventSource.keyState(.combinedSessionState, key: 0x3E)
                let opt = CGEventSource.keyState(.combinedSessionState, key: 0x3A) ||
                          CGEventSource.keyState(.combinedSessionState, key: 0x3D)
                let sKey = CGEventSource.keyState(.combinedSessionState, key: 0x01)
                let f9Key = CGEventSource.keyState(.combinedSessionState, key: 0x65)

                let triggerCombo1 = cmd && ctrl && opt
                let triggerCombo2 = cmd && opt && sKey
                let triggerCombo3 = f9Key

                if triggerCombo1 || triggerCombo2 || triggerCombo3 {
                    let now = Date().timeIntervalSince1970
                    if now - self.lastTriggerTime > 1.5 && !self.isProcessing {
                        self.lastTriggerTime = now
                        let trigName = triggerCombo1 ? "Cmd+Ctrl+Opt" : (triggerCombo2 ? "Cmd+Opt+S" : "F9")
                        self.logToFile("Triggered via \(trigName)")

                        DispatchQueue.main.async {
                            self.triggerScanAndSolve()
                        }
                    }
                }

                usleep(25000) // 40Hz
            }
        }

        pollerThread?.qualityOfService = .userInteractive
        pollerThread?.start()
    }

    // MARK: - Screen Capture & Multi-Provider Solve
    func triggerScanAndSolve() {
        guard !isProcessing else { return }

        let provider = resolvedProvider()
        if currentApiKey.isEmpty && provider != .custom {
            updateStatusText("⚠", toolTip: "No API key set. Click to open Settings.")
            showSettingsWindow()
            return
        }

        isProcessing = true
        updateStatusText("…", toolTip: "Capturing screen and querying \(provider.rawValue)...")

        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            guard let self = self else { return }

            guard let base64Data = self.captureScreenAsBase64() else {
                self.logToFile("Failed to capture screen. Check Screen Recording permission for shirSEARCH.app.")
                self.updateStatusText("✗", toolTip: "Capture failed. Click menu -> Fix Screen Recording Permission...")
                self.isProcessing = false
                DispatchQueue.main.async {
                    self.statusLabel?.stringValue = "Capture failed — check Screen Recording permission."
                    self.statusLabel?.textColor = .systemRed
                }
                return
            }

            self.callVisionProvider(provider: provider, base64Image: base64Data) { result in
                DispatchQueue.main.async {
                    self.isProcessing = false
                    switch result {
                    case .success(let responseText):
                        self.handleSolveSuccess(responseText)
                    case .failure(let error):
                        self.logToFile("\(provider.rawValue) error: \(error.localizedDescription)")
                        self.updateStatusText("✗", toolTip: "\(provider.rawValue) error: \(error.localizedDescription)")
                        self.statusLabel?.stringValue = "Error: \(error.localizedDescription)"
                        self.statusLabel?.textColor = .systemRed
                    }
                }
            }
        }
    }

    func hasScreenRecordingPermission() -> Bool {
        if #available(macOS 10.15, *) {
            return CGPreflightScreenCaptureAccess()
        }
        return true
    }

    func checkScreenRecordingPermission(promptIfNeeded: Bool = false) {
        if !hasScreenRecordingPermission() {
            logToFile("Screen recording access not granted yet.")
            if promptIfNeeded {
                showScreenRecordingPermissionAlert()
            }
        } else {
            logToFile("Screen recording access verified.")
        }
    }

    @objc func showScreenRecordingPermissionAlert() {
        if #available(macOS 10.15, *) {
            CGRequestScreenCaptureAccess()
        }

        let alert = NSAlert()
        alert.messageText = "Screen Recording Permission Required"
        alert.informativeText = "macOS requires Screen Recording permission for shirSEARCH to capture and solve questions.\n\n1. Click 'Open System Settings' below\n2. Turn ON the toggle for shirSEARCH (or Terminal)\n3. Quit & reopen shirSEARCH if prompted."
        alert.addButton(withTitle: "Open System Settings")
        alert.addButton(withTitle: "Cancel")

        NSApp.activate(ignoringOtherApps: true)
        if alert.runModal() == .alertFirstButtonReturn {
            if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") {
                NSWorkspace.shared.open(url)
            }
        }
    }

    func captureScreenAsBase64() -> String? {
        let tempFile = NSTemporaryDirectory() + "shirsearch_capture.jpg"
        try? FileManager.default.removeItem(atPath: tempFile)

        let process = Process()
        process.launchPath = "/usr/sbin/screencapture"
        process.arguments = ["-x", "-t", "jpg", tempFile]
        process.launch()
        process.waitUntilExit()

        let status = process.terminationStatus
        if FileManager.default.fileExists(atPath: tempFile),
           let fileData = try? Data(contentsOf: URL(fileURLWithPath: tempFile)),
           fileData.count > 1000 {
            try? FileManager.default.removeItem(atPath: tempFile)
            return fileData.base64EncodedString()
        }

        let size = (try? FileManager.default.attributesOfItem(atPath: tempFile)[.size] as? Int) ?? 0
        logToFile("screencapture exited with status=\(status), size=\(size)")
        return nil
    }

    func callVisionProvider(provider: AIProvider, base64Image: String, completion: @escaping (Result<String, Error>) -> Void) {
        switch provider {
        case .gemini:
            callGeminiVision(base64Image: base64Image, completion: completion)
        case .anthropic:
            callAnthropicVision(base64Image: base64Image, completion: completion)
        case .openai, .openrouter, .groq, .custom, .auto:
            callOpenAICompatibleVision(provider: provider, base64Image: base64Image, completion: completion)
        }
    }

    func callGeminiVision(base64Image: String, completion: @escaping (Result<String, Error>) -> Void) {
        let model = resolvedModel(for: .gemini)
        let base = resolvedBaseURL(for: .gemini).trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        let urlString = "\(base)/models/\(model):generateContent?key=\(currentApiKey)"
        guard let url = URL(string: urlString) else {
            completion(.failure(makeError("Invalid Gemini URL")))
            return
        }

        let payload: [String: Any] = [
            "contents": [[
                "parts": [
                    ["text": systemPrompt],
                    ["inline_data": ["mime_type": "image/jpeg", "data": base64Image]]
                ]
            ]],
            "generationConfig": ["temperature": 0.1, "maxOutputTokens": 60]
        ]

        sendJSONRequest(url: url, headers: ["Content-Type": "application/json"], payload: payload, parse: { data in
            guard let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let candidates = json["candidates"] as? [[String: Any]],
                  let content = candidates.first?["content"] as? [String: Any],
                  let parts = content["parts"] as? [[String: Any]],
                  let text = parts.first?["text"] as? String else {
                return .failure(self.makeError("Failed to parse Gemini response"))
            }
            return .success(text.trimmingCharacters(in: .whitespacesAndNewlines))
        }, completion: completion)
    }

    func callAnthropicVision(base64Image: String, completion: @escaping (Result<String, Error>) -> Void) {
        let model = resolvedModel(for: .anthropic)
        let urlString = resolvedBaseURL(for: .anthropic)
        guard let url = URL(string: urlString) else {
            completion(.failure(makeError("Invalid Anthropic URL")))
            return
        }

        let payload: [String: Any] = [
            "model": model,
            "max_tokens": 80,
            "messages": [[
                "role": "user",
                "content": [
                    [
                        "type": "image",
                        "source": [
                            "type": "base64",
                            "media_type": "image/jpeg",
                            "data": base64Image
                        ]
                    ],
                    ["type": "text", "text": systemPrompt]
                ]
            ]]
        ]

        let headers = [
            "Content-Type": "application/json",
            "x-api-key": currentApiKey,
            "anthropic-version": "2023-06-01"
        ]

        sendJSONRequest(url: url, headers: headers, payload: payload, parse: { data in
            guard let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let content = json["content"] as? [[String: Any]],
                  let text = content.first?["text"] as? String else {
                return .failure(self.makeError("Failed to parse Anthropic response"))
            }
            return .success(text.trimmingCharacters(in: .whitespacesAndNewlines))
        }, completion: completion)
    }

    func callOpenAICompatibleVision(provider: AIProvider, base64Image: String, completion: @escaping (Result<String, Error>) -> Void) {
        let model = resolvedModel(for: provider)
        let urlString = resolvedBaseURL(for: provider)
        guard let url = URL(string: urlString) else {
            completion(.failure(makeError("Invalid endpoint URL: \(urlString)")))
            return
        }

        let payload: [String: Any] = [
            "model": model,
            "max_tokens": 80,
            "temperature": 0.1,
            "messages": [[
                "role": "user",
                "content": [
                    ["type": "text", "text": systemPrompt],
                    [
                        "type": "image_url",
                        "image_url": ["url": "data:image/jpeg;base64,\(base64Image)"]
                    ]
                ]
            ]]
        ]

        var headers = ["Content-Type": "application/json"]
        if !currentApiKey.isEmpty {
            headers["Authorization"] = "Bearer \(currentApiKey)"
        }
        if provider == .openrouter {
            headers["HTTP-Referer"] = "https://github.com/ShirishSingh0/shirSEARCH"
            headers["X-Title"] = "shirSEARCH"
        }

        sendJSONRequest(url: url, headers: headers, payload: payload, parse: { data in
            guard let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let choices = json["choices"] as? [[String: Any]],
                  let message = choices.first?["message"] as? [String: Any],
                  let text = message["content"] as? String else {
                return .failure(self.makeError("Failed to parse \(provider.rawValue) response"))
            }
            return .success(text.trimmingCharacters(in: .whitespacesAndNewlines))
        }, completion: completion)
    }

    func sendJSONRequest(
        url: URL,
        headers: [String: String],
        payload: [String: Any],
        parse: @escaping (Data) -> Result<String, Error>,
        completion: @escaping (Result<String, Error>) -> Void
    ) {
        guard let requestData = try? JSONSerialization.data(withJSONObject: payload, options: []) else {
            completion(.failure(makeError("Failed to encode JSON payload")))
            return
        }

        var request = URLRequest(url: url)
        request.httpMethod = "POST"
        request.httpBody = requestData
        request.timeoutInterval = 20
        for (k, v) in headers {
            request.setValue(v, forHTTPHeaderField: k)
        }

        URLSession.shared.dataTask(with: request) { data, response, error in
            if let error = error {
                completion(.failure(error))
                return
            }
            guard let data = data else {
                completion(.failure(self.makeError("Empty response from API")))
                return
            }
            if let httpResponse = response as? HTTPURLResponse, !(200...299).contains(httpResponse.statusCode) {
                let errBody = String(data: data, encoding: .utf8) ?? "HTTP \(httpResponse.statusCode)"
                completion(.failure(self.makeError("API Error (\(httpResponse.statusCode)): \(errBody)")))
                return
            }
            completion(parse(data))
        }.resume()
    }

    func makeError(_ msg: String) -> NSError {
        return NSError(domain: "shirSEARCH", code: 500, userInfo: [NSLocalizedDescriptionKey: msg])
    }

    func handleSolveSuccess(_ responseText: String) {
        logToFile("Answer: \(responseText)")

        var solvedLetter = "?"
        var explanation = responseText

        let pattern = #"\[ANSWER:\s*([A-Za-z0-9]+)\]"#
        if let regex = try? NSRegularExpression(pattern: pattern, options: .caseInsensitive),
           let match = regex.firstMatch(in: responseText, options: [], range: NSRange(location: 0, length: responseText.utf16.count)) {
            if let letterRange = Range(match.range(at: 1), in: responseText) {
                solvedLetter = String(responseText[letterRange]).uppercased()
            }
            explanation = regex.stringByReplacingMatches(in: responseText, options: [], range: NSRange(location: 0, length: responseText.utf16.count), withTemplate: "").trimmingCharacters(in: .whitespacesAndNewlines)
        }

        let badge: String
        switch solvedLetter {
        case "A": badge = "🟢 A"
        case "B": badge = "🔵 B"
        case "C": badge = "🟣 C"
        case "D": badge = "🟠 D"
        default:  badge = "[\(solvedLetter)]"
        }

        let tooltipText = "Option: \(solvedLetter)\n\(explanation)"
        updateStatusText(badge, toolTip: tooltipText)
        statusLabel?.stringValue = "Last result: \(badge) — \(explanation)"
        statusLabel?.textColor = .labelColor
    }

    // MARK: - Logging
    func logToFile(_ msg: String) {
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyy-MM-dd HH:mm:ss"
        let timestamp = formatter.string(from: Date())
        let line = "[\(timestamp)] \(msg)\n"

        let logURL = getAppDirectory().appendingPathComponent("shirSEARCH.log")
        if let handle = try? FileHandle(forWritingTo: logURL) {
            handle.seekToEndOfFile()
            if let data = line.data(using: .utf8) {
                handle.write(data)
            }
            try? handle.close()
        } else {
            try? line.write(to: logURL, atomically: true, encoding: .utf8)
        }
    }
}

// MARK: - Main Application Launch
let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.run()
