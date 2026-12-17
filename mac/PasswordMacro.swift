import AppKit
import CryptoKit
import LocalAuthentication
import Security
import ApplicationServices

struct Login: Decodable {
    let Label: String
    let Password: String
    let App: String
}

enum VaultError: Error { case unavailable, invalid, keychain }

enum Vault {
    static let defaults = UserDefaults.standard
    static let query: [String: Any] = [
        kSecClass as String: kSecClassGenericPassword,
        kSecAttrService as String: "local.passwordmacro.device",
        kSecAttrAccount as String: "pairing-v1"
    ]

    static func readKey() throws -> Data {
        var options = query
        options[kSecReturnData as String] = true
        var result: CFTypeRef?
        guard SecItemCopyMatching(options as CFDictionary, &result) == errSecSuccess,
              let data = result as? Data, data.count == 32 else { throw VaultError.keychain }
        return data
    }

    static func saveKey(_ key: Data) throws {
        var options = query
        options[kSecValueData as String] = key
        options[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        guard SecItemAdd(options as CFDictionary, nil) == errSecSuccess else { throw VaultError.keychain }
    }

    static func fetch(_ host: String, key: Data) throws -> Data {
        var address = sockaddr_in()
        address.sin_len = UInt8(MemoryLayout<sockaddr_in>.size)
        address.sin_family = sa_family_t(AF_INET)
        address.sin_port = UInt16(48731).bigEndian
        guard inet_pton(AF_INET, host, &address.sin_addr) == 1 else { throw VaultError.invalid }
        let ip = UInt32(bigEndian: address.sin_addr.s_addr)
        guard ip >> 24 == 10 || ip >> 16 == 0xc0a8 || ip >> 20 == 0xac1 else { throw VaultError.invalid }
        let fd = socket(AF_INET, SOCK_STREAM, 0)
        guard fd >= 0 else { throw VaultError.unavailable }
        defer { close(fd) }
        var timeout = timeval(tv_sec: 5, tv_usec: 0)
        var enabled: Int32 = 1
        setsockopt(fd, SOL_SOCKET, SO_NOSIGPIPE, &enabled, socklen_t(MemoryLayout<Int32>.size))
        setsockopt(fd, SOL_SOCKET, SO_RCVTIMEO, &timeout, socklen_t(MemoryLayout<timeval>.size))
        setsockopt(fd, SOL_SOCKET, SO_SNDTIMEO, &timeout, socklen_t(MemoryLayout<timeval>.size))
        let connected = withUnsafePointer(to: &address) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                Darwin.connect(fd, $0, socklen_t(MemoryLayout<sockaddr_in>.size))
            }
        }
        guard connected == 0 else { throw VaultError.unavailable }
        var packet = Data(SHA256.hash(data: key))
        var challenge = [UInt8](repeating: 0, count: 32)
        guard SecRandomCopyBytes(kSecRandomDefault, 32, &challenge) == errSecSuccess else { throw VaultError.invalid }
        packet.append(contentsOf: challenge)
        let sent = packet.withUnsafeBytes { Darwin.send(fd, $0.baseAddress, $0.count, 0) }
        guard sent == 64 else { throw VaultError.unavailable }
        var block = [UInt8](repeating: 0, count: 8192)
        while true {
            let n = Darwin.recv(fd, &block, 8192, 0)
            if n == 0 { break }
            guard n > 0, packet.count + n <= 2000000 else { throw VaultError.unavailable }
            packet.append(contentsOf: block.prefix(n))
        }
        guard packet.count >= 92 else { throw VaultError.unavailable }
        return packet
    }

    static func open(_ packet: Data, key: Data) throws -> [Login] {
        let box = try AES.GCM.SealedBox(combined: packet.dropFirst(64))
        let data = try AES.GCM.open(box, using: SymmetricKey(data: key), authenticating: packet.prefix(64))
        return try JSONDecoder().decode([Login].self, from: data)
    }
}

final class Controller: NSObject, NSApplicationDelegate, NSPopoverDelegate {
    let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
    let popover = NSPopover()
    let stack = NSStackView()
    let host = NSTextField()
    let code = NSSecureTextField()
    let message = NSTextField(wrappingLabelWithString: "")
    var logins: [Login] = []
    var destination: NSRunningApplication?
    var expiry: Timer?
    var generation = 0
    var busy = false

    func applicationDidFinishLaunching(_ notification: Notification) {
        item.button?.title = "PM"
        item.button?.target = self
        item.button?.action = #selector(toggle)
        let controller = NSViewController()
        let scroll = NSScrollView(frame: NSRect(x: 0, y: 0, width: 380, height: 440))
        scroll.hasVerticalScroller = true
        stack.orientation = .vertical
        stack.alignment = .leading
        stack.spacing = 12
        stack.edgeInsets = NSEdgeInsets(top: 20, left: 20, bottom: 20, right: 20)
        stack.translatesAutoresizingMaskIntoConstraints = false
        scroll.documentView = stack
        stack.widthAnchor.constraint(equalToConstant: 360).isActive = true
        controller.view = scroll
        popover.contentViewController = controller
        popover.behavior = .transient
        popover.delegate = self
        host.placeholderString = "PC address"
        code.placeholderString = "Private pairing key"
        for view in [host, code, message] { view.widthAnchor.constraint(equalToConstant: 315).isActive = true }
        lock()
    }

    func clear() {
        for view in stack.arrangedSubviews {
            stack.removeArrangedSubview(view)
            view.removeFromSuperview()
        }
    }

    func button(_ text: String, _ action: Selector, _ index: Int = 0) {
        let button = NSButton(title: text, target: self, action: action)
        button.tag = index
        stack.addArrangedSubview(button)
    }

    @objc func toggle() {
        if popover.isShown { popover.performClose(nil); return }
        destination = NSWorkspace.shared.frontmostApplication
        guard let anchor = item.button else { return }
        popover.show(relativeTo: anchor.bounds, of: anchor, preferredEdge: .minY)
    }

    func popoverDidClose(_ notification: Notification) { lock() }

    @objc func lock() {
        generation += 1
        expiry?.invalidate()
        code.stringValue = ""
        logins = []
        clear()
        stack.addArrangedSubview(NSTextField(labelWithString: "Password Macro"))
        host.stringValue = Vault.defaults.string(forKey: "host") ?? ""
        stack.addArrangedSubview(host)
        if Vault.defaults.data(forKey: "cache") == nil { stack.addArrangedSubview(code) }
        button("Unlock and sync", #selector(unlock))
        button("Forget this device", #selector(forget))
        button("Quit", #selector(quit))
        message.stringValue = ""
        stack.addArrangedSubview(message)
    }

    @objc func quit() { NSApp.terminate(nil) }
    @objc func forget() { authenticate(true) }
    @objc func unlock() { authenticate(false) }

    func authenticate(_ erase: Bool) {
        guard !busy else { return }
        busy = true
        let ticket = generation
        let address = host.stringValue
        let typed = code.stringValue
        let reason = erase ? "Erase the offline vault" : "Unlock Password Macro"
        popover.behavior = .applicationDefined
        LAContext().evaluatePolicy(.deviceOwnerAuthentication, localizedReason: reason) { ok, _ in
            DispatchQueue.main.async {
                self.popover.behavior = .transient
                self.busy = false
                guard ok, ticket == self.generation, self.popover.isShown else { return }
                if erase {
                    let status = SecItemDelete(Vault.query as CFDictionary)
                    guard status == errSecSuccess || status == errSecItemNotFound else {
                        self.message.stringValue = "Unable to remove the Keychain item."
                        return
                    }
                    Vault.defaults.removeObject(forKey: "cache")
                    Vault.defaults.removeObject(forKey: "host")
                    self.lock()
                    return
                }
                self.sync(address, typed, ticket)
            }
        }
    }

    func sync(_ address: String, _ typed: String, _ ticket: Int) {
        busy = true
        message.stringValue = "Connecting…"
        DispatchQueue.global(qos: .userInitiated).async {
            do {
                let cache = Vault.defaults.data(forKey: "cache")
                let key: Data
                if cache != nil { key = try Vault.readKey() }
                else {
                    guard let decoded = Data(base64Encoded: typed), decoded.count == 32 else { throw VaultError.invalid }
                    key = decoded
                }
                let packet: Data
                let fresh: Bool
                do { packet = try Vault.fetch(address, key: key); fresh = true }
                catch VaultError.unavailable {
                    guard let saved = cache else { throw VaultError.unavailable }
                    packet = saved
                    fresh = false
                }
                let entries = try Vault.open(packet, key: key)
                DispatchQueue.main.async {
                    self.busy = false
                    guard self.generation == ticket else { return }
                    if cache == nil {
                        do { try Vault.saveKey(key) }
                        catch { self.message.stringValue = "Keychain save failed. Forget this device and retry."; return }
                    }
                    Vault.defaults.set(packet, forKey: "cache")
                    if fresh { Vault.defaults.set(address, forKey: "host") }
                    self.code.stringValue = ""
                    self.logins = entries
                    self.showList(fresh)
                }
            } catch {
                DispatchQueue.main.async {
                    self.busy = false
                    self.message.stringValue = "Could not verify vault. Check the PC address and key."
                }
            }
        }
    }

    func showList(_ fresh: Bool) {
        clear()
        button("Lock", #selector(lock))
        stack.addArrangedSubview(NSTextField(labelWithString: fresh ? "Synced with PC" : "Offline · saved copy"))
        for (index, login) in logins.enumerated() {
            button("Show " + login.Label, #selector(reveal(_:)), index)
            if !login.App.isEmpty && login.App == destination?.bundleIdentifier {
                button("Fill in " + login.App, #selector(fill(_:)), index)
            }
        }
        expiry = Timer.scheduledTimer(withTimeInterval: 60, repeats: false) { [weak self] _ in self?.lock() }
    }

    @objc func reveal(_ sender: NSButton) {
        let password = logins[sender.tag].Password
        clear()
        button("Hide and lock", #selector(lock))
        let value = NSTextField(wrappingLabelWithString: password)
        value.widthAnchor.constraint(equalToConstant: 315).isActive = true
        stack.addArrangedSubview(value)
    }

    @objc func fill(_ sender: NSButton) {
        let login = logins[sender.tag]
        guard let app = destination, !login.App.isEmpty, app.bundleIdentifier == login.App else { return }
        popover.performClose(nil)
        app.activate(options: [])
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.25) {
            guard app == NSWorkspace.shared.frontmostApplication, app.bundleIdentifier == login.App else { return }
            let target = AXUIElementCreateApplication(app.processIdentifier)
            var result: CFTypeRef?
            guard AXUIElementCopyAttributeValue(target, kAXFocusedUIElementAttribute as CFString, &result) == .success,
                  let element = result, CFGetTypeID(element) == AXUIElementGetTypeID() else { return }
            let field = element as! AXUIElement
            var role: CFTypeRef?
            guard AXUIElementCopyAttributeValue(field, kAXSubroleAttribute as CFString, &role) == .success,
                  role as? String == "AXSecureTextField", app == NSWorkspace.shared.frontmostApplication else { return }
            AXUIElementSetAttributeValue(field, kAXValueAttribute as CFString, login.Password as CFString)
        }
    }
}

let app = NSApplication.shared
let controller = Controller()
app.delegate = controller
app.setActivationPolicy(.accessory)
app.run()
