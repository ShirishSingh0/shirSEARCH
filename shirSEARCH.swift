import Cocoa
import Foundation
import CoreGraphics

// ============================================================================
// shirSEARCH v2.0 for macOS
// Locked Dark Frosted-Glass Control Center & Stealth Menu Bar HUD
// Supports: Gemini, OpenAI, Anthropic Claude, OpenRouter, Groq, Local Ollama
// ============================================================================

enum AIProvider: String, CaseIterable {
    case auto = "Auto-Detect"
    case gemini = "Google Gemini"
    case openai = "OpenAI"
    case anthropic = "Anthropic Claude"
    case openrouter = "OpenRouter"
    case groq = "Groq"
    case custom = "Custom (OpenAI-Compatible)"

    var shortLabel: String {
        switch self {
        case .auto:       return "Auto-Detect"
        case .gemini:     return "Google Gemini"
        case .openai:     return "OpenAI"
        case .anthropic:  return "Anthropic Claude"
        case .openrouter: return "OpenRouter"
        case .groq:       return "Groq"
        case .custom:     return "Local Ollama"
        }
    }

    var defaultModel: String {
        switch self {
        case .auto:       return ""
        case .gemini:     return "gemini-2.5-flash-lite"
        case .openai:     return "gpt-4o-mini"
        case .anthropic:  return "claude-sonnet-4-20250514"
        case .openrouter: return "openrouter/free"
        case .groq:       return "qwen/qwen3.8-27b"
        case .custom:     return "qwen2.5vl"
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
        if trimmed.hasPrefix("AIza") || trimmed.hasPrefix("AQ.") { return .gemini }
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

struct LogEntry {
    let time: String
    let badge: String
    let status: String
    let message: String
}

// MARK: - Design Tokens (Locked Dark Frosted Glass)
struct Theme {
    static let shellTop      = NSColor(calibratedRed: 0.082, green: 0.110, blue: 0.180, alpha: 0.94)
    static let shellBottom   = NSColor(calibratedRed: 0.035, green: 0.051, blue: 0.094, alpha: 0.96)
    static let railBg        = NSColor(calibratedWhite: 1.0, alpha: 0.05)
    static let cardBg        = NSColor(calibratedWhite: 1.0, alpha: 0.075)
    static let cardBgSoft    = NSColor(calibratedWhite: 1.0, alpha: 0.055)
    static let cardElevated  = NSColor(calibratedRed: 0.118, green: 0.161, blue: 0.267, alpha: 0.90)
    static let rimBorder     = NSColor(calibratedWhite: 1.0, alpha: 0.16)
    static let subtleBorder  = NSColor(calibratedWhite: 1.0, alpha: 0.11)
    static let inputBg       = NSColor(calibratedRed: 0.043, green: 0.063, blue: 0.114, alpha: 0.85)
    static let inputBorder   = NSColor(calibratedWhite: 1.0, alpha: 0.18)

    static let textPrimary   = NSColor(calibratedRed: 0.945, green: 0.961, blue: 0.976, alpha: 1.0)
    static let textHeading   = NSColor(calibratedRed: 0.780, green: 0.824, blue: 0.996, alpha: 1.0)
    static let textAccent    = NSColor(calibratedRed: 0.647, green: 0.706, blue: 0.988, alpha: 1.0)
    static let textSecondary = NSColor(calibratedRed: 0.580, green: 0.639, blue: 0.722, alpha: 1.0)
    static let textMuted     = NSColor(calibratedRed: 0.392, green: 0.455, blue: 0.545, alpha: 1.0)

    static let pillLightBg   = NSColor(calibratedRed: 0.945, green: 0.961, blue: 0.976, alpha: 1.0)
    static let pillLightFg   = NSColor(calibratedRed: 0.059, green: 0.090, blue: 0.165, alpha: 1.0)
    static let pillGhostBg   = NSColor(calibratedWhite: 1.0, alpha: 0.13)
    static let activeHalo    = NSColor(calibratedRed: 0.145, green: 0.388, blue: 0.922, alpha: 1.0)
    static let amber         = NSColor(calibratedRed: 0.961, green: 0.620, blue: 0.043, alpha: 1.0)
    static let red           = NSColor(calibratedRed: 0.937, green: 0.267, blue: 0.267, alpha: 1.0)
    static let emerald       = NSColor(calibratedRed: 0.063, green: 0.725, blue: 0.506, alpha: 1.0)
    static let royalBlue     = NSColor(calibratedRed: 0.231, green: 0.510, blue: 0.965, alpha: 1.0)
    static let violet        = NSColor(calibratedRed: 0.545, green: 0.361, blue: 0.965, alpha: 1.0)
    static let orange        = NSColor(calibratedRed: 0.976, green: 0.451, blue: 0.086, alpha: 1.0)

    static func badgeColor(for letter: String) -> NSColor {
        switch letter.uppercased() {
        case "A": return emerald
        case "B": return royalBlue
        case "C": return violet
        case "D": return orange
        case "!": return red
        default:  return activeHalo
        }
    }
}

// MARK: - Helpers
class FlippedView: NSView {
    override var isFlipped: Bool { return true }
}

func makeCard(frame: NSRect, radius: CGFloat, fill: NSColor, border: NSColor = Theme.subtleBorder, borderWidth: CGFloat = 1.0) -> NSView {
    let v = FlippedView(frame: frame)
    v.wantsLayer = true
    v.layer?.backgroundColor = fill.cgColor
    v.layer?.cornerRadius = radius
    v.layer?.borderColor = border.cgColor
    v.layer?.borderWidth = borderWidth
    return v
}

func makeLabel(_ text: String, frame: NSRect, size: CGFloat, weight: NSFont.Weight = .regular, color: NSColor = Theme.textPrimary, mono: Bool = false) -> NSTextField {
    let lbl = NSTextField(labelWithString: text)
    lbl.frame = frame
    lbl.font = mono ? NSFont.monospacedSystemFont(ofSize: size, weight: weight) : NSFont.systemFont(ofSize: size, weight: weight)
    lbl.textColor = color
    lbl.isEditable = false
    lbl.isSelectable = false
    lbl.isBezeled = false
    lbl.drawsBackground = false
    return lbl
}

func makePillButton(_ title: String, frame: NSRect, primary: Bool, target: AnyObject, action: Selector) -> NSButton {
    let btn = NSButton(frame: frame)
    btn.title = title
    btn.bezelStyle = .regular
    btn.isBordered = false
    btn.wantsLayer = true
    btn.layer?.cornerRadius = frame.height / 2.0
    btn.layer?.backgroundColor = primary ? Theme.pillLightBg.cgColor : Theme.pillGhostBg.cgColor
    if !primary {
        btn.layer?.borderColor = NSColor(calibratedWhite: 1.0, alpha: 0.18).cgColor
        btn.layer?.borderWidth = 1.0
    }
    let attrs: [NSAttributedString.Key: Any] = [
        .foregroundColor: primary ? Theme.pillLightFg : Theme.textPrimary,
        .font: NSFont.systemFont(ofSize: 10.5, weight: .bold)
    ]
    btn.attributedTitle = NSAttributedString(string: title, attributes: attrs)
    btn.target = target
    btn.action = action
    return btn
}

// MARK: - AppDelegate
class AppDelegate: NSObject, NSApplicationDelegate {
    var statusItem: NSStatusItem!
    var controlWindow: NSWindow?

    // Tabs & views
    var currentTab: String = "home"
    var viewHome: NSView?
    var viewProviders: NSView?
    var viewHistory: NSView?
    var viewSystem: NSView?
    var navHalos: [String: NSView] = [:]
    var navButtons: [String: NSButton] = [:]

    // Dynamic UI refs
    var statusPillView: NSView?
    var statusPillLabel: NSTextField?
    var homeProviderLabel: NSTextField?
    var homeModelLabel: NSTextField?
    var homeTimelineStack: FlippedView?
    var fullHistoryStack: FlippedView?
    var badgeStatusLabel: NSTextField?

    var providerPillViews: [AIProvider: NSButton] = [:]
    var pwdKeyField: NSSecureTextField?
    var txtKeyField: NSTextField?
    var btnToggleKey: NSButton?
    var txtModelField: NSTextField?
    var txtEndpointField: NSTextField?
    var txtSearchField: NSTextField?
    var lblDetected: NSTextField?
    var lblSaveToast: NSTextField?

    var isKeyVisible: Bool = false

    // Config state
    var currentApiKey: String = ""
    var selectedProvider: AIProvider = .auto
    var customModel: String = ""
    var customBaseURL: String = ""
    var lastAnswer: String = "?"
    var lastReason: String = ""

    // Runtime state
    var isProcessing: Bool = false
    var pollerThread: Thread?
    var isPollerRunning: Bool = true
    var lastTriggerTime: TimeInterval = 0

    let launchAgentIdentifier = "com.shirish.shirsearch"
    let systemPrompt = "Analyze this screen capture immediately. Find the main multiple-choice or true/false question. Answer with ONLY a single line in this exact format: [ANSWER: X] Reasoning. Where X is A, B, C, or D (or True/False). Keep explanation strictly under 15 words. Be accurate and fast."

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)
        NSApp.appearance = NSAppearance(named: .darkAqua)

        loadConfig()
        setupStatusBar()
        checkScreenRecordingPermission(promptIfNeeded: false)
        startKeyPoller()
        logToFile("shirSEARCH macOS started. Provider=\(resolvedProvider().rawValue), keySet=\(!currentApiKey.isEmpty)")

        if currentApiKey.isEmpty {
            DispatchQueue.main.async {
                self.showControlCenter()
            }
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showControlCenter()
        return true
    }

    func applicationWillTerminate(_ notification: Notification) {
        isPollerRunning = false
        pollerThread?.cancel()
    }

    // MARK: - Provider Helpers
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

    // MARK: - Status Bar (Menu Bar HUD)
    func setupStatusBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.isVisible = true
        statusItem.autosaveName = "shirSEARCHStatusItem"
        setIdleStatusIcon()
        rebuildMenu()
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
            if !toolTip.isEmpty { button.toolTip = toolTip }
        }
    }

    func rebuildMenu() {
        let menu = NSMenu()
        let scanItem = NSMenuItem(title: "Scan Whole Screen (Cmd+Ctrl+Opt / F9)", action: #selector(menuTriggerScan), keyEquivalent: "")
        scanItem.target = self
        menu.addItem(scanItem)
        menu.addItem(NSMenuItem.separator())

        let openItem = NSMenuItem(title: "Open Control Center...", action: #selector(showControlCenter), keyEquivalent: ",")
        openItem.target = self
        menu.addItem(openItem)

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

    // MARK: - Control Center (Locked Dark Frosted Glass)
    @objc func showControlCenter() {
        if let win = controlWindow {
            refreshAllUI()
            NSApp.activate(ignoringOtherApps: true)
            win.makeKeyAndOrderFront(nil)
            return
        }

        let W: CGFloat = 920
        let H: CGFloat = 590

        let win = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: W, height: H),
            styleMask: [.titled, .closable, .miniaturizable, .fullSizeContentView],
            backing: .buffered,
            defer: false
        )
        win.appearance = NSAppearance(named: .darkAqua)
        win.titlebarAppearsTransparent = true
        win.titleVisibility = .hidden
        win.isOpaque = false
        win.backgroundColor = .clear
        win.isMovableByWindowBackground = true
        win.isReleasedWhenClosed = false
        win.center()

        // Frosted Dark Glass Shell
        let effectView = NSVisualEffectView(frame: NSRect(x: 0, y: 0, width: W, height: H))
        effectView.material = .hudWindow
        effectView.blendingMode = .behindWindow
        effectView.state = .active
        effectView.appearance = NSAppearance(named: .darkAqua)
        effectView.wantsLayer = true
        effectView.layer?.cornerRadius = 26
        effectView.layer?.masksToBounds = true
        effectView.layer?.borderColor = Theme.rimBorder.cgColor
        effectView.layer?.borderWidth = 1.2
        win.contentView = effectView

        let root = FlippedView(frame: NSRect(x: 0, y: 0, width: W, height: H))
        root.wantsLayer = true
        let shellGrad = CAGradientLayer()
        shellGrad.frame = root.bounds
        shellGrad.colors = [Theme.shellTop.cgColor, Theme.shellBottom.cgColor]
        shellGrad.startPoint = CGPoint(x: 0, y: 0)
        shellGrad.endPoint = CGPoint(x: 1, y: 1)
        root.layer?.insertSublayer(shellGrad, at: 0)
        effectView.addSubview(root)

        // Slim 76px Icon Rail Sidebar
        let rail = FlippedView(frame: NSRect(x: 0, y: 0, width: 76, height: H))
        rail.wantsLayer = true
        rail.layer?.backgroundColor = Theme.railBg.cgColor
        let railLine = NSView(frame: NSRect(x: 75, y: 0, width: 1, height: H))
        railLine.wantsLayer = true
        railLine.layer?.backgroundColor = Theme.subtleBorder.cgColor
        rail.addSubview(railLine)
        root.addSubview(rail)

        // Logo Tile
        let logoTile = makeCard(frame: NSRect(x: 17, y: 42, width: 42, height: 42), radius: 14, fill: NSColor(calibratedRed: 0.118, green: 0.161, blue: 0.259, alpha: 1.0), border: Theme.rimBorder, borderWidth: 1)
        if #available(macOS 11.0, *), let img = NSImage(systemSymbolName: "sparkle", accessibilityDescription: "shirSEARCH") {
            let iv = NSImageView(frame: NSRect(x: 10, y: 10, width: 22, height: 22))
            iv.image = img
            iv.contentTintColor = .white
            logoTile.addSubview(iv)
        } else {
            logoTile.addSubview(makeLabel("★", frame: NSRect(x: 0, y: 10, width: 42, height: 22), size: 18, weight: .bold, color: .white))
        }
        rail.addSubview(logoTile)

        // Nav Rail Buttons
        let navSpecs: [(String, String, Selector)] = [
            ("home", "house", #selector(navHomeClicked)),
            ("providers", "sparkles", #selector(navProvidersClicked)),
            ("history", "bookmark", #selector(navHistoryClicked)),
            ("system", "slider.horizontal.3", #selector(navSystemClicked))
        ]
        for (idx, spec) in navSpecs.enumerated() {
            let yPos: CGFloat = 122 + CGFloat(idx) * 56
            let halo = makeCard(frame: NSRect(x: 19, y: yPos, width: 38, height: 38), radius: 19, fill: NSColor(calibratedWhite: 1.0, alpha: 0.08), border: .clear, borderWidth: 0)
            rail.addSubview(halo)
            navHalos[spec.0] = halo

            let btn = NSButton(frame: halo.frame)
            btn.isBordered = false
            btn.title = ""
            btn.target = self
            btn.action = spec.2
            if #available(macOS 11.0, *), let sym = NSImage(systemSymbolName: spec.1, accessibilityDescription: spec.0) {
                btn.image = sym
                btn.contentTintColor = Theme.textSecondary
            }
            rail.addSubview(btn)
            navButtons[spec.0] = btn
        }

        // Bottom Avatar Badge
        let avatar = makeCard(frame: NSRect(x: 20, y: H - 56, width: 36, height: 36), radius: 18, fill: Theme.activeHalo, border: .clear, borderWidth: 0)
        let avLbl = makeLabel("S", frame: NSRect(x: 0, y: 8, width: 36, height: 20), size: 14, weight: .bold, color: .white)
        avLbl.alignment = .center
        avatar.addSubview(avLbl)
        rail.addSubview(avatar)

        // Main Area Header
        let mainX: CGFloat = 104
        let mainW: CGFloat = W - mainX - 28

        let hour = Calendar.current.component(.hour, from: Date())
        let tod = hour < 12 ? "Good morning" : (hour < 17 ? "Good afternoon" : "Good evening")
        let greet = makeLabel("\(tod), shirSEARCH!", frame: NSRect(x: mainX, y: 30, width: 420, height: 30), size: 22, weight: .semibold, color: Theme.textHeading)
        root.addSubview(greet)

        let pill = makeCard(frame: NSRect(x: W - 210, y: 34, width: 170, height: 26), radius: 13, fill: Theme.amber, border: .clear, borderWidth: 0)
        let pillLbl = makeLabel("ACTIVE", frame: NSRect(x: 6, y: 5, width: 158, height: 16), size: 9.5, weight: .bold, color: .white)
        pillLbl.alignment = .center
        pill.addSubview(pillLbl)
        root.addSubview(pill)
        statusPillView = pill
        statusPillLabel = pillLbl

        // Build Views
        let contentFrame = NSRect(x: mainX, y: 82, width: mainW, height: H - 108)
        let vHome = buildHomeView(frame: contentFrame)
        let vProv = buildProvidersView(frame: contentFrame)
        let vHist = buildHistoryView(frame: contentFrame)
        let vSys  = buildSystemView(frame: contentFrame)

        root.addSubview(vHome)
        root.addSubview(vProv)
        root.addSubview(vHist)
        root.addSubview(vSys)

        viewHome = vHome
        viewProviders = vProv
        viewHistory = vHist
        viewSystem = vSys

        controlWindow = win
        refreshAllUI()
        selectTab(currentTab)

        NSApp.activate(ignoringOtherApps: true)
        win.makeKeyAndOrderFront(nil)
    }

    func buildHomeView(frame: NSRect) -> NSView {
        let v = FlippedView(frame: frame)
        let rightW: CGFloat = 224
        let leftW: CGFloat = frame.width - rightW - 16

        // Left Timeline Card
        let leftCard = makeCard(frame: NSRect(x: 0, y: 0, width: leftW, height: frame.height), radius: 24, fill: Theme.cardBg, border: Theme.subtleBorder, borderWidth: 1.2)
        leftCard.addSubview(makeLabel("Activity", frame: NSRect(x: 22, y: 18, width: 200, height: 20), size: 14, weight: .bold, color: Theme.textPrimary))
        leftCard.addSubview(makeLabel("Recent screen scans and Menu Bar updates", frame: NSRect(x: 22, y: 38, width: 320, height: 16), size: 11, color: Theme.textSecondary))
        let scanBtn = makePillButton("TEST SCAN", frame: NSRect(x: leftW - 122, y: 20, width: 100, height: 32), primary: true, target: self, action: #selector(menuTriggerScan))
        leftCard.addSubview(scanBtn)

        let scroll = NSScrollView(frame: NSRect(x: 16, y: 66, width: leftW - 32, height: frame.height - 82))
        scroll.hasVerticalScroller = true
        scroll.drawsBackground = false
        let stack = FlippedView(frame: NSRect(x: 0, y: 0, width: leftW - 44, height: 400))
        scroll.documentView = stack
        leftCard.addSubview(scroll)
        homeTimelineStack = stack
        v.addSubview(leftCard)

        // Right Top Bento: Active Provider
        let bentoH: CGFloat = (frame.height - 14) / 2.0
        let topCard = makeCard(frame: NSRect(x: leftW + 16, y: 0, width: rightW, height: bentoH), radius: 22, fill: Theme.cardBg, border: Theme.subtleBorder, borderWidth: 1.2)
        topCard.addSubview(makeLabel("Active provider", frame: NSRect(x: 20, y: 20, width: rightW - 40, height: 22), size: 15, weight: .semibold, color: Theme.textPrimary))
        let pName = makeLabel("Google Gemini", frame: NSRect(x: 20, y: 50, width: rightW - 40, height: 28), size: 18, weight: .bold, color: Theme.textAccent)
        let pModel = makeLabel("gemini-2.5-flash-lite", frame: NSRect(x: 20, y: 80, width: rightW - 40, height: 18), size: 11, color: Theme.textSecondary, mono: true)
        topCard.addSubview(pName)
        topCard.addSubview(pModel)
        homeProviderLabel = pName
        homeModelLabel = pModel

        let plusBtn = makePillButton("+", frame: NSRect(x: 20, y: bentoH - 54, width: 36, height: 36), primary: true, target: self, action: #selector(navProvidersClicked))
        let cfgBtn = makePillButton("CONFIGURE", frame: NSRect(x: 66, y: bentoH - 54, width: 114, height: 36), primary: false, target: self, action: #selector(navProvidersClicked))
        topCard.addSubview(plusBtn)
        topCard.addSubview(cfgBtn)
        v.addSubview(topCard)

        // Right Bottom Bento: Did you know?
        let botCard = makeCard(frame: NSRect(x: leftW + 16, y: bentoH + 14, width: rightW, height: bentoH), radius: 22, fill: Theme.cardBgSoft, border: Theme.subtleBorder, borderWidth: 1.2)
        botCard.addSubview(makeLabel("Did you know?", frame: NSRect(x: 20, y: 20, width: rightW - 40, height: 22), size: 15, weight: .semibold, color: Theme.textPrimary))
        let tip = NSTextField(wrappingLabelWithString: "Press Cmd+Ctrl+Opt or F9 anytime to scan silently. You can also run locally via Ollama with zero API keys.")
        tip.frame = NSRect(x: 20, y: 50, width: rightW - 40, height: 76)
        tip.font = NSFont.systemFont(ofSize: 11.5)
        tip.textColor = Theme.textSecondary
        botCard.addSubview(tip)
        let ollamaBtn = makePillButton("USE LOCAL OLLAMA", frame: NSRect(x: 20, y: bentoH - 54, width: rightW - 40, height: 36), primary: false, target: self, action: #selector(applyOllamaAndOpenProviders))
        botCard.addSubview(ollamaBtn)
        v.addSubview(botCard)

        return v
    }

    func buildProvidersView(frame: NSRect) -> NSView {
        let v = FlippedView(frame: frame)
        v.addSubview(makeLabel("Complete your setup to get the most out of shirSEARCH", frame: NSRect(x: 0, y: 0, width: frame.width, height: 26), size: 17, weight: .semibold, color: Theme.textPrimary))

        // Provider Selector Pills
        var x: CGFloat = 0
        var y: CGFloat = 40
        for (idx, p) in AIProvider.allCases.enumerated() {
            let label = p.shortLabel
            let w: CGFloat = max(92, CGFloat(label.count) * 7.6 + 26)
            if x + w > frame.width {
                x = 0
                y += 38
            }
            let btn = NSButton(frame: NSRect(x: x, y: y, width: w, height: 31))
            btn.title = label
            btn.tag = idx
            btn.isBordered = false
            btn.wantsLayer = true
            btn.layer?.cornerRadius = 15.5
            btn.target = self
            btn.action = #selector(providerPillClicked(_:))
            v.addSubview(btn)
            providerPillViews[p] = btn
            x += w + 8
        }

        // Frosted Config Card
        let cardY = y + 48
        let card = makeCard(frame: NSRect(x: 0, y: cardY, width: frame.width, height: 286), radius: 24, fill: Theme.cardBg, border: Theme.rimBorder, borderWidth: 1.2)
        card.addSubview(makeLabel("API Key", frame: NSRect(x: 24, y: 24, width: 140, height: 20), size: 12.5, weight: .bold, color: Theme.textPrimary))
        let detected = makeLabel("Google Gemini", frame: NSRect(x: frame.width - 360, y: 25, width: 336, height: 18), size: 11.5, weight: .bold, color: Theme.textAccent)
        detected.alignment = .right
        card.addSubview(detected)
        lblDetected = detected

        let keyWrap = makeCard(frame: NSRect(x: 24, y: 50, width: frame.width - 140, height: 38), radius: 14, fill: Theme.inputBg, border: Theme.inputBorder, borderWidth: 1)
        let pwd = NSSecureTextField(frame: NSRect(x: 12, y: 8, width: frame.width - 164, height: 22))
        pwd.isBordered = false
        pwd.drawsBackground = false
        pwd.textColor = Theme.textPrimary
        pwd.font = NSFont.monospacedSystemFont(ofSize: 12, weight: .regular)
        let txt = NSTextField(frame: pwd.frame)
        txt.isBordered = false
        txt.drawsBackground = false
        txt.textColor = Theme.textPrimary
        txt.font = pwd.font
        txt.isHidden = true
        keyWrap.addSubview(pwd)
        keyWrap.addSubview(txt)
        card.addSubview(keyWrap)
        pwdKeyField = pwd
        txtKeyField = txt

        let showBtn = makePillButton("SHOW", frame: NSRect(x: frame.width - 104, y: 50, width: 80, height: 38), primary: false, target: self, action: #selector(toggleKeyVisibility))
        card.addSubview(showBtn)
        btnToggleKey = showBtn

        let halfW = (frame.width - 68) / 2.0
        card.addSubview(makeLabel("Model Override (optional)", frame: NSRect(x: 24, y: 110, width: halfW, height: 18), size: 11.5, weight: .semibold, color: Theme.textSecondary))
        let mWrap = makeCard(frame: NSRect(x: 24, y: 132, width: halfW, height: 36), radius: 14, fill: Theme.inputBg, border: Theme.inputBorder, borderWidth: 1)
        let mField = NSTextField(frame: NSRect(x: 12, y: 7, width: halfW - 24, height: 22))
        mField.isBordered = false
        mField.drawsBackground = false
        mField.textColor = Theme.textPrimary
        mField.font = NSFont.monospacedSystemFont(ofSize: 11.5, weight: .regular)
        mWrap.addSubview(mField)
        card.addSubview(mWrap)
        txtModelField = mField

        card.addSubview(makeLabel("Endpoint URL (optional)", frame: NSRect(x: 44 + halfW, y: 110, width: halfW, height: 18), size: 11.5, weight: .semibold, color: Theme.textSecondary))
        let eWrap = makeCard(frame: NSRect(x: 44 + halfW, y: 132, width: halfW, height: 36), radius: 14, fill: Theme.inputBg, border: Theme.inputBorder, borderWidth: 1)
        let eField = NSTextField(frame: NSRect(x: 12, y: 7, width: halfW - 24, height: 22))
        eField.isBordered = false
        eField.drawsBackground = false
        eField.textColor = Theme.textPrimary
        eField.font = NSFont.monospacedSystemFont(ofSize: 11.5, weight: .regular)
        eWrap.addSubview(eField)
        card.addSubview(eWrap)
        txtEndpointField = eField

        let toast = makeLabel("Stored locally in ~/.shirsearch/config.json — never uploaded.", frame: NSRect(x: 24, y: 214, width: frame.width - 320, height: 20), size: 11.5, color: Theme.textSecondary)
        card.addSubview(toast)
        lblSaveToast = toast

        let localBtn = makePillButton("LOCAL PRESET", frame: NSRect(x: frame.width - 284, y: 206, width: 124, height: 36), primary: false, target: self, action: #selector(applyOllamaPreset))
        let saveBtn = makePillButton("SAVE SETTINGS", frame: NSRect(x: frame.width - 150, y: 206, width: 126, height: 36), primary: true, target: self, action: #selector(saveFromControlCenter))
        card.addSubview(localBtn)
        card.addSubview(saveBtn)

        v.addSubview(card)
        return v
    }

    func buildHistoryView(frame: NSRect) -> NSView {
        let v = FlippedView(frame: frame)
        let card = makeCard(frame: NSRect(x: 0, y: 0, width: frame.width, height: frame.height), radius: 24, fill: Theme.cardBg, border: Theme.subtleBorder, borderWidth: 1.2)

        let sWrap = makeCard(frame: NSRect(x: 20, y: 18, width: frame.width - 144, height: 36), radius: 16, fill: Theme.inputBg, border: Theme.inputBorder, borderWidth: 1)
        let sField = NSTextField(frame: NSRect(x: 14, y: 7, width: frame.width - 172, height: 22))
        sField.placeholderString = "Filter scans..."
        sField.isBordered = false
        sField.drawsBackground = false
        sField.textColor = Theme.textPrimary
        sField.target = self
        sField.action = #selector(refreshHistoryClicked)
        sWrap.addSubview(sField)
        card.addSubview(sWrap)
        txtSearchField = sField

        let refBtn = makePillButton("REFRESH", frame: NSRect(x: frame.width - 114, y: 18, width: 94, height: 36), primary: true, target: self, action: #selector(refreshHistoryClicked))
        card.addSubview(refBtn)

        let scroll = NSScrollView(frame: NSRect(x: 16, y: 68, width: frame.width - 32, height: frame.height - 84))
        scroll.hasVerticalScroller = true
        scroll.drawsBackground = false
        let stack = FlippedView(frame: NSRect(x: 0, y: 0, width: frame.width - 44, height: 400))
        scroll.documentView = stack
        card.addSubview(scroll)
        fullHistoryStack = stack

        v.addSubview(card)
        return v
    }

    func buildSystemView(frame: NSRect) -> NSView {
        let v = FlippedView(frame: frame)
        let card = makeCard(frame: NSRect(x: 0, y: 0, width: frame.width, height: frame.height), radius: 24, fill: Theme.cardBg, border: Theme.rimBorder, borderWidth: 1.2)

        let colW = (frame.width - 76) / 2.0
        card.addSubview(makeLabel("shirSEARCH Suite", frame: NSRect(x: 28, y: 30, width: colW, height: 18), size: 12, weight: .semibold, color: Theme.textSecondary))
        card.addSubview(makeLabel("System", frame: NSRect(x: 28, y: 50, width: colW, height: 34), size: 28, weight: .bold, color: Theme.textPrimary))
        let st = makeLabel("Idle — ready to scan", frame: NSRect(x: 28, y: 92, width: colW, height: 20), size: 13, weight: .semibold, color: Theme.textAccent)
        card.addSubview(st)
        badgeStatusLabel = st

        card.addSubview(makePillButton("SCREEN RECORDING PERMISSION", frame: NSRect(x: 28, y: 140, width: colW, height: 38), primary: true, target: self, action: #selector(showScreenRecordingPermissionAlert)))
        card.addSubview(makePillButton("OPEN APP FOLDER", frame: NSRect(x: 28, y: 190, width: colW, height: 38), primary: false, target: self, action: #selector(openAppFolder)))
        card.addSubview(makePillButton("VIEW SHIRSEARCH.LOG", frame: NSRect(x: 28, y: 240, width: colW, height: 38), primary: false, target: self, action: #selector(openLogFile)))
        card.addSubview(makePillButton("RESET MENU BAR BADGE", frame: NSRect(x: 28, y: 290, width: colW, height: 38), primary: false, target: self, action: #selector(resetStatus)))

        let legend: [(String, String, NSColor)] = [
            ("A", "Option A  —  Emerald Badge", Theme.emerald),
            ("B", "Option B  —  Royal Blue Badge", Theme.royalBlue),
            ("C", "Option C  —  Violet Badge", Theme.violet),
            ("D", "Option D  —  Amber Badge", Theme.orange)
        ]
        for (i, item) in legend.enumerated() {
            let rowY: CGFloat = 116 + CGFloat(i) * 58
            let rx = 50 + colW
            let circle = makeCard(frame: NSRect(x: rx, y: rowY, width: 34, height: 34), radius: 17, fill: item.2, border: .clear, borderWidth: 0)
            let cLbl = makeLabel(item.0, frame: NSRect(x: 0, y: 7, width: 34, height: 20), size: 14, weight: .bold, color: .white)
            cLbl.alignment = .center
            circle.addSubview(cLbl)
            card.addSubview(circle)
            card.addSubview(makeLabel(item.1, frame: NSRect(x: rx + 48, y: rowY + 8, width: colW - 48, height: 20), size: 13, weight: .semibold, color: Theme.textPrimary))
            if i < 3 {
                let div = NSView(frame: NSRect(x: rx, y: rowY + 46, width: colW, height: 1))
                div.wantsLayer = true
                div.layer?.backgroundColor = Theme.subtleBorder.cgColor
                card.addSubview(div)
            }
        }

        v.addSubview(card)
        return v
    }

    // MARK: - UI State Sync
    func selectTab(_ tab: String) {
        currentTab = tab
        viewHome?.isHidden = (tab != "home")
        viewProviders?.isHidden = (tab != "providers")
        viewHistory?.isHidden = (tab != "history")
        viewSystem?.isHidden = (tab != "system")

        for (name, halo) in navHalos {
            let act = (name == tab)
            halo.layer?.backgroundColor = act ? Theme.activeHalo.cgColor : NSColor(calibratedWhite: 1.0, alpha: 0.08).cgColor
            if act {
                halo.layer?.shadowColor = Theme.royalBlue.cgColor
                halo.layer?.shadowRadius = 12
                halo.layer?.shadowOpacity = 0.85
                halo.layer?.shadowOffset = .zero
            } else {
                halo.layer?.shadowOpacity = 0
            }
            if let btn = navButtons[name] {
                btn.contentTintColor = act ? .white : Theme.textSecondary
            }
        }
        if tab == "home" { populateTimeline(in: homeTimelineStack, limit: 5, filter: "") }
        if tab == "history" { populateTimeline(in: fullHistoryStack, limit: 30, filter: txtSearchField?.stringValue ?? "") }
    }

    func refreshAllUI() {
        pwdKeyField?.stringValue = currentApiKey
        txtKeyField?.stringValue = currentApiKey
        txtModelField?.stringValue = customModel
        txtEndpointField?.stringValue = customBaseURL

        let active = resolvedProvider()
        let model = resolvedModel(for: active)
        let hasKey = !currentApiKey.isEmpty || active == .custom

        lblDetected?.stringValue = "\(active.shortLabel)  •  \(model)"
        homeProviderLabel?.stringValue = active.shortLabel
        homeModelLabel?.stringValue = model
        statusPillView?.layer?.backgroundColor = hasKey ? Theme.amber.cgColor : Theme.red.cgColor
        statusPillLabel?.stringValue = hasKey ? "\(active.shortLabel.uppercased()) • ACTIVE" : "API KEY NEEDED"

        for (p, btn) in providerPillViews {
            let sel = (p == selectedProvider)
            btn.layer?.backgroundColor = sel ? Theme.pillLightBg.cgColor : Theme.pillGhostBg.cgColor
            let attrs: [NSAttributedString.Key: Any] = [
                .foregroundColor: sel ? Theme.pillLightFg : Theme.textPrimary,
                .font: NSFont.systemFont(ofSize: 11.5, weight: .semibold)
            ]
            btn.attributedTitle = NSAttributedString(string: p.shortLabel, attributes: attrs)
        }

        badgeStatusLabel?.stringValue = lastAnswer == "?" ? "Idle — ready to scan" : "Last answer: Option \(lastAnswer)"
        populateTimeline(in: homeTimelineStack, limit: 5, filter: "")
        populateTimeline(in: fullHistoryStack, limit: 30, filter: txtSearchField?.stringValue ?? "")
    }

    func populateTimeline(in container: FlippedView?, limit: Int, filter: String) {
        guard let stack = container else { return }
        stack.subviews.forEach { $0.removeFromSuperview() }
        let entries = loadLogEntries(limit: limit, filter: filter)
        let rowW = max(240, stack.frame.width)

        if entries.isEmpty {
            let empty = makeLabel("No scans yet. Press Cmd+Ctrl+Opt (or click Test Scan).", frame: NSRect(x: 12, y: 24, width: rowW - 24, height: 22), size: 12, color: Theme.textSecondary)
            empty.alignment = .center
            stack.addSubview(empty)
            stack.frame.size.height = 80
            return
        }

        var y: CGFloat = 4
        for (i, e) in entries.enumerated() {
            let isFirst = (i == 0)
            let h: CGFloat = isFirst ? 72 : 52
            let row = makeCard(
                frame: NSRect(x: 0, y: y, width: rowW, height: h),
                radius: 16,
                fill: isFirst ? Theme.cardElevated : .clear,
                border: isFirst ? Theme.rimBorder : .clear,
                borderWidth: isFirst ? 1 : 0
            )
            let col = Theme.badgeColor(for: e.badge)
            row.addSubview(makeLabel(e.time, frame: NSRect(x: 14, y: h / 2 - 8, width: 46, height: 16), size: 11, weight: isFirst ? .bold : .medium, color: isFirst ? Theme.textPrimary : Theme.textMuted))

            let dot = makeCard(frame: NSRect(x: 68, y: h / 2 - 5, width: 10, height: 10), radius: 5, fill: isFirst ? col.withAlphaComponent(0.35) : .clear, border: isFirst ? col : Theme.textMuted, borderWidth: 2)
            row.addSubview(dot)

            if isFirst {
                row.addSubview(makeLabel("|  \(e.status)", frame: NSRect(x: 92, y: 14, width: rowW - 144, height: 16), size: 11, weight: .bold, color: Theme.textAccent))
                let msg = makeLabel(e.message, frame: NSRect(x: 92, y: 34, width: rowW - 144, height: 22), size: 12, color: Theme.textPrimary)
                row.addSubview(msg)
            } else {
                row.addSubview(makeLabel(e.message, frame: NSRect(x: 92, y: h / 2 - 9, width: rowW - 144, height: 18), size: 11.5, color: Theme.textSecondary))
            }

            let badge = makeCard(frame: NSRect(x: rowW - 42, y: h / 2 - 14, width: 28, height: 28), radius: 14, fill: isFirst ? col : Theme.pillGhostBg, border: .clear, borderWidth: 0)
            let bLbl = makeLabel(e.badge, frame: NSRect(x: 0, y: 6, width: 28, height: 16), size: 11, weight: .bold, color: .white)
            bLbl.alignment = .center
            badge.addSubview(bLbl)
            row.addSubview(badge)

            stack.addSubview(row)
            y += h + 8
        }
        stack.frame.size.height = y + 8
    }

    func loadLogEntries(limit: Int, filter: String) -> [LogEntry] {
        var result: [LogEntry] = []
        let logURL = getAppDirectory().appendingPathComponent("shirSEARCH.log")
        guard let content = try? String(contentsOf: logURL, encoding: .utf8) else { return result }
        let lines = content.components(separatedBy: .newlines).reversed()
        let f = filter.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()

        for line in lines {
            if result.count >= limit { break }
            if line.isEmpty { continue }
            let interesting = line.contains("Answer:") || line.contains("error:") || line.contains("Config saved") || line.contains("started.")
            if !interesting { continue }
            if !f.isEmpty && !line.lowercased().contains(f) { continue }

            var timeStr = ""
            var body = line
            if let r = line.range(of: #"^\[.*?\]\s*"#, options: .regularExpression) {
                let bracket = String(line[r])
                if bracket.count >= 18 {
                    let sIdx = bracket.index(bracket.startIndex, offsetBy: 12)
                    let eIdx = bracket.index(sIdx, offsetBy: 5, limitedBy: bracket.endIndex) ?? bracket.endIndex
                    timeStr = String(bracket[sIdx..<eIdx])
                }
                body = String(line[r.upperBound...])
            }

            var badge = "•"
            var status = "Event"
            if body.contains("Answer:") {
                if let mr = body.range(of: #"[A-D]"#, options: .regularExpression) {
                    badge = String(body[mr])
                }
                status = "Option \(badge)"
            } else if body.contains("error:") {
                badge = "!"
                status = "Error"
            } else if body.contains("Config saved") {
                badge = "S"
                status = "Configured"
            } else if body.contains("started.") {
                badge = "R"
                status = "Ready"
            }
            let clipped = body.count > 95 ? String(body.prefix(92)) + "..." : body
            result.append(LogEntry(time: timeStr, badge: badge, status: status, message: clipped))
        }
        return result
    }

    // MARK: - Actions
    @objc func navHomeClicked() { selectTab("home") }
    @objc func navProvidersClicked() { selectTab("providers") }
    @objc func navHistoryClicked() { selectTab("history") }
    @objc func navSystemClicked() { selectTab("system") }
    @objc func refreshHistoryClicked() { populateTimeline(in: fullHistoryStack, limit: 30, filter: txtSearchField?.stringValue ?? "") }

    @objc func providerPillClicked(_ sender: NSButton) {
        let all = AIProvider.allCases
        if sender.tag >= 0 && sender.tag < all.count {
            selectedProvider = all[sender.tag]
            if selectedProvider == .custom && (txtEndpointField?.stringValue.isEmpty ?? true) {
                customModel = "qwen2.5vl"
                customBaseURL = "http://localhost:11434/v1/chat/completions"
            }
            lblSaveToast?.stringValue = ""
            refreshAllUI()
        }
    }

    @objc func applyOllamaPreset() {
        selectedProvider = .custom
        currentApiKey = ""
        customModel = "qwen2.5vl"
        customBaseURL = "http://localhost:11434/v1/chat/completions"
        lblSaveToast?.stringValue = "Local Ollama preset loaded — click Save Settings."
        lblSaveToast?.textColor = Theme.textAccent
        refreshAllUI()
    }

    @objc func applyOllamaAndOpenProviders() {
        applyOllamaPreset()
        selectTab("providers")
    }

    @objc func toggleKeyVisibility() {
        guard let pwd = pwdKeyField, let txt = txtKeyField, let btn = btnToggleKey else { return }
        if !isKeyVisible {
            txt.stringValue = pwd.stringValue
            pwd.isHidden = true
            txt.isHidden = false
            btn.attributedTitle = NSAttributedString(string: "HIDE", attributes: [.foregroundColor: Theme.textPrimary, .font: NSFont.systemFont(ofSize: 10.5, weight: .bold)])
            isKeyVisible = true
        } else {
            pwd.stringValue = txt.stringValue
            txt.isHidden = true
            pwd.isHidden = false
            btn.attributedTitle = NSAttributedString(string: "SHOW", attributes: [.foregroundColor: Theme.textPrimary, .font: NSFont.systemFont(ofSize: 10.5, weight: .bold)])
            isKeyVisible = false
        }
    }

    @objc func saveFromControlCenter() {
        let keyVal = (isKeyVisible ? txtKeyField?.stringValue : pwdKeyField?.stringValue) ?? ""
        currentApiKey = keyVal.trimmingCharacters(in: .whitespacesAndNewlines)
        customModel = (txtModelField?.stringValue ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        customBaseURL = (txtEndpointField?.stringValue ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        saveConfig()
        setIdleStatusIcon()
        rebuildMenu()
        lblSaveToast?.stringValue = "Saved locally to ~/.shirsearch/config.json!"
        lblSaveToast?.textColor = Theme.emerald
        refreshAllUI()
    }

    @objc func openAppFolder() {
        NSWorkspace.shared.open(getAppDirectory())
    }

    @objc func openLogFile() {
        let logURL = getAppDirectory().appendingPathComponent("shirSEARCH.log")
        if FileManager.default.fileExists(atPath: logURL.path) {
            NSWorkspace.shared.open(logURL)
        }
    }

    @objc func resetStatus() {
        lastAnswer = "?"
        lastReason = ""
        setIdleStatusIcon()
        badgeStatusLabel?.stringValue = "Idle — ready to scan"
    }

    @objc func menuTriggerScan() { triggerScanAndSolve() }
    @objc func quitApp() { NSApplication.shared.terminate(nil) }

    // MARK: - Config Persistence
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
            if !currentApiKey.isEmpty || selectedProvider == .custom { return }
        }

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
        let cfg = AppConfig(apiKey: currentApiKey, provider: selectedProvider.rawValue, model: customModel, baseURL: customBaseURL)
        if let data = try? JSONEncoder().encode(cfg) {
            try? data.write(to: getConfigFileURL(), options: .atomic)
        }
        if !currentApiKey.isEmpty {
            try? currentApiKey.write(to: folder.appendingPathComponent("apikey.txt"), atomically: true, encoding: .utf8)
        }
        logToFile("Config saved. Provider=\(resolvedProvider().rawValue), model=\(resolvedModel(for: resolvedProvider()))")
    }

    // MARK: - Launch at Login
    func launchAgentURL() -> URL {
        return FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents/\(launchAgentIdentifier).plist")
    }

    func isLaunchAtLoginEnabled() -> Bool {
        return FileManager.default.fileExists(atPath: launchAgentURL().path)
    }

    @objc func toggleLaunchAtLogin() {
        let plistURL = launchAgentURL()
        if isLaunchAtLoginEnabled() {
            try? FileManager.default.removeItem(at: plistURL)
        } else {
            let execPath = Bundle.main.executablePath ?? CommandLine.arguments[0]
            let plistContent = """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
                <key>Label</key><string>\(launchAgentIdentifier)</string>
                <key>ProgramArguments</key><array><string>\(execPath)</string></array>
                <key>RunAtLoad</key><true/>
                <key>KeepAlive</key><false/>
            </dict>
            </plist>
            """
            try? FileManager.default.createDirectory(at: plistURL.deletingLastPathComponent(), withIntermediateDirectories: true, attributes: nil)
            try? plistContent.write(to: plistURL, atomically: true, encoding: .utf8)
        }
        rebuildMenu()
    }

    // MARK: - Global Key Poller
    func startKeyPoller() {
        pollerThread = Thread { [weak self] in
            while let self = self, self.isPollerRunning {
                let cmd = CGEventSource.keyState(.combinedSessionState, key: 0x37) || CGEventSource.keyState(.combinedSessionState, key: 0x36)
                let ctrl = CGEventSource.keyState(.combinedSessionState, key: 0x3B) || CGEventSource.keyState(.combinedSessionState, key: 0x3E)
                let opt = CGEventSource.keyState(.combinedSessionState, key: 0x3A) || CGEventSource.keyState(.combinedSessionState, key: 0x3D)
                let sKey = CGEventSource.keyState(.combinedSessionState, key: 0x01)
                let f9Key = CGEventSource.keyState(.combinedSessionState, key: 0x65)

                if (cmd && ctrl && opt) || (cmd && opt && sKey) || f9Key {
                    let now = Date().timeIntervalSince1970
                    if now - self.lastTriggerTime > 1.5 && !self.isProcessing {
                        self.lastTriggerTime = now
                        DispatchQueue.main.async { self.triggerScanAndSolve() }
                    }
                }
                usleep(25000)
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
            updateStatusText("⚠", toolTip: "No API key set. Click to open Control Center.")
            showControlCenter()
            return
        }

        isProcessing = true
        updateStatusText("…", toolTip: "Capturing screen and querying \(provider.rawValue)...")

        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            guard let self = self else { return }
            guard let base64Data = self.captureScreenAsBase64() else {
                self.logToFile("error: Failed to capture screen. Check Screen Recording permission for shirSEARCH.app.")
                self.updateStatusText("✗", toolTip: "Capture failed. Click menu -> Fix Screen Recording Permission...")
                self.isProcessing = false
                return
            }

            self.callVisionProvider(provider: provider, base64Image: base64Data) { result in
                DispatchQueue.main.async {
                    self.isProcessing = false
                    switch result {
                    case .success(let responseText):
                        self.handleSolveSuccess(responseText)
                    case .failure(let error):
                        let friendly = self.formatFriendlyError(error.localizedDescription)
                        self.lastAnswer = "!"
                        self.lastReason = friendly.detail
                        self.logToFile("\(provider.rawValue) error: \(friendly.detail)")
                        self.updateStatusText(friendly.badge, toolTip: "\(provider.rawValue): \(friendly.detail)")
                    }
                    self.refreshAllUI()
                }
            }
        }
    }

    func formatFriendlyError(_ raw: String) -> (badge: String, detail: String) {
        let lower = raw.lowercased()
        var extracted = raw
        if let regex = try? NSRegularExpression(pattern: #""message"\s*:\s*"((?:\\.|[^"])*)""#, options: []),
           let match = regex.firstMatch(in: raw, options: [], range: NSRange(location: 0, length: raw.utf16.count)),
           let r = Range(match.range(at: 1), in: raw) {
            extracted = String(raw[r])
        }
        if lower.contains("429") || lower.contains("rate limit") || lower.contains("rate_limit") ||
           lower.contains("quota") || lower.contains("resource_exhausted") || lower.contains("too many requests") {
            return ("⚠ 429", "API limit reached (429) — wait ~60s or switch key. \(extracted)")
        } else if lower.contains("401") || lower.contains("403") || lower.contains("invalid_api_key") || lower.contains("incorrect api key") || lower.contains("unauthorized") {
            return ("⚠ KEY", "Invalid/expired API key (401/403). Update in Providers. \(extracted)")
        } else if lower.contains("404") || lower.contains("model_not_found") || lower.contains("no longer available") || lower.contains("does not exist") {
            return ("⚠ 404", "Model unavailable (404). Clear Model override. \(extracted)")
        } else if lower.contains("503") || lower.contains("502") || lower.contains("500") || lower.contains("unavailable") || lower.contains("overloaded") {
            return ("⚠ 503", "Provider temporarily down (503). Retry or switch. \(extracted)")
        } else if lower.contains("timed out") || lower.contains("timeout") {
            return ("⚠ TIME", "Request timed out — check internet and retry.")
        } else if lower.contains("offline") || lower.contains("cannot find host") || lower.contains("internet") {
            return ("⚠ NET", "No internet / DNS error.")
        }
        return ("✗ ERR", extracted)
    }

    func hasScreenRecordingPermission() -> Bool {
        if #available(macOS 10.15, *) { return CGPreflightScreenCaptureAccess() }
        return true
    }

    func checkScreenRecordingPermission(promptIfNeeded: Bool = false) {
        if !hasScreenRecordingPermission() && promptIfNeeded {
            showScreenRecordingPermissionAlert()
        }
    }

    @objc func showScreenRecordingPermissionAlert() {
        if #available(macOS 10.15, *) { CGRequestScreenCaptureAccess() }
        let alert = NSAlert()
        alert.messageText = "Screen Recording Permission Required"
        alert.informativeText = "macOS requires Screen Recording permission for shirSEARCH to capture your screen.\n\n1. Open System Settings\n2. Enable shirSEARCH under Screen & System Audio Recording\n3. Quit & reopen shirSEARCH if prompted."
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

        if FileManager.default.fileExists(atPath: tempFile),
           let fileData = try? Data(contentsOf: URL(fileURLWithPath: tempFile)),
           fileData.count > 1000 {
            try? FileManager.default.removeItem(atPath: tempFile)
            return fileData.base64EncodedString()
        }
        return nil
    }

    func callVisionProvider(provider: AIProvider, base64Image: String, completion: @escaping (Result<String, Error>) -> Void) {
        switch provider {
        case .gemini: callGeminiVision(base64Image: base64Image, completion: completion)
        case .anthropic: callAnthropicVision(base64Image: base64Image, completion: completion)
        case .openai, .openrouter, .groq, .custom, .auto: callOpenAICompatibleVision(provider: provider, base64Image: base64Image, completion: completion)
        }
    }

    func callGeminiVision(base64Image: String, completion: @escaping (Result<String, Error>) -> Void) {
        let model = resolvedModel(for: .gemini)
        let base = resolvedBaseURL(for: .gemini).trimmingCharacters(in: CharacterSet(charactersIn: "/"))
        guard let url = URL(string: "\(base)/models/\(model):generateContent?key=\(currentApiKey)") else {
            completion(.failure(makeError("Invalid Gemini URL")))
            return
        }
        let payload: [String: Any] = [
            "contents": [["parts": [["text": systemPrompt], ["inline_data": ["mime_type": "image/jpeg", "data": base64Image]]]]],
            "generationConfig": ["temperature": 0.1, "maxOutputTokens": 60]
        ]
        sendJSONRequest(url: url, headers: ["Content-Type": "application/json"], payload: payload, parse: { data in
            guard let json = try? JSONSerialization.jsonObject(with: data, options: []) as? [String: Any],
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
        guard let url = URL(string: resolvedBaseURL(for: .anthropic)) else {
            completion(.failure(makeError("Invalid Anthropic URL")))
            return
        }
        let payload: [String: Any] = [
            "model": resolvedModel(for: .anthropic),
            "max_tokens": 80,
            "messages": [["role": "user", "content": [
                ["type": "image", "source": ["type": "base64", "media_type": "image/jpeg", "data": base64Image]],
                ["type": "text", "text": systemPrompt]
            ]]]
        ]
        let headers = ["Content-Type": "application/json", "x-api-key": currentApiKey, "anthropic-version": "2023-06-01"]
        sendJSONRequest(url: url, headers: headers, payload: payload, parse: { data in
            guard let json = try? JSONSerialization.jsonObject(with: data, options: []) as? [String: Any],
                  let content = json["content"] as? [[String: Any]],
                  let text = content.first?["text"] as? String else {
                return .failure(self.makeError("Failed to parse Anthropic response"))
            }
            return .success(text.trimmingCharacters(in: .whitespacesAndNewlines))
        }, completion: completion)
    }

    func callOpenAICompatibleVision(provider: AIProvider, base64Image: String, completion: @escaping (Result<String, Error>) -> Void) {
        let urlString = resolvedBaseURL(for: provider)
        guard let url = URL(string: urlString) else {
            completion(.failure(makeError("Invalid endpoint URL: \(urlString)")))
            return
        }
        let payload: [String: Any] = [
            "model": resolvedModel(for: provider),
            "max_tokens": 80,
            "temperature": 0.1,
            "messages": [["role": "user", "content": [
                ["type": "text", "text": systemPrompt],
                ["type": "image_url", "image_url": ["url": "data:image/jpeg;base64,\(base64Image)"]]
            ]]]
        ]
        var headers = ["Content-Type": "application/json"]
        if !currentApiKey.isEmpty { headers["Authorization"] = "Bearer \(currentApiKey)" }
        if provider == .openrouter {
            headers["HTTP-Referer"] = "https://github.com/ShirishSingh0/shirSEARCH"
            headers["X-Title"] = "shirSEARCH"
        }
        sendJSONRequest(url: url, headers: headers, payload: payload, parse: { data in
            guard let json = try? JSONSerialization.jsonObject(with: data, options: []) as? [String: Any],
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
        for (k, v) in headers { request.setValue(v, forHTTPHeaderField: k) }

        URLSession.shared.dataTask(with: request) { data, response, error in
            if let error = error { completion(.failure(error)); return }
            guard let data = data else { completion(.failure(self.makeError("Empty response from API"))); return }
            if let http = response as? HTTPURLResponse, !(200...299).contains(http.statusCode) {
                let errBody = String(data: data, encoding: .utf8) ?? "HTTP \(http.statusCode)"
                completion(.failure(self.makeError("API Error (\(http.statusCode)): \(errBody)")))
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
            if let lr = Range(match.range(at: 1), in: responseText) {
                solvedLetter = String(responseText[lr]).uppercased()
            }
            explanation = regex.stringByReplacingMatches(in: responseText, options: [], range: NSRange(location: 0, length: responseText.utf16.count), withTemplate: "").trimmingCharacters(in: .whitespacesAndNewlines)
        }
        lastAnswer = solvedLetter
        lastReason = explanation

        let badge: String
        switch solvedLetter {
        case "A": badge = "🟢 A"
        case "B": badge = "🔵 B"
        case "C": badge = "🟣 C"
        case "D": badge = "🟠 D"
        default:  badge = "[\(solvedLetter)]"
        }
        updateStatusText(badge, toolTip: "Option: \(solvedLetter)\n\(explanation)")
    }

    // MARK: - Logging
    func logToFile(_ msg: String) {
        let formatter = DateFormatter()
        formatter.dateFormat = "yyyy-MM-dd HH:mm:ss"
        let line = "[\(formatter.string(from: Date()))] \(msg)\n"
        let logURL = getAppDirectory().appendingPathComponent("shirSEARCH.log")
        if let handle = try? FileHandle(forWritingTo: logURL) {
            handle.seekToEndOfFile()
            if let data = line.data(using: .utf8) { handle.write(data) }
            try? handle.close()
        } else {
            try? line.write(to: logURL, atomically: true, encoding: .utf8)
        }
    }
}

// MARK: - Main Entry
let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.run()
