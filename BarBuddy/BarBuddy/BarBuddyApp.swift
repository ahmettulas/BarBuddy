//
//  BarBuddyApp.swift
//  BarBuddy
//
//  Created by Ahmet Ulaş on 23.09.2026.
//

import SwiftUI
import AppKit

@main
struct BarBuddyApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var appDelegate

    var body: some Scene {
        MenuBarExtra("BarBuddy", systemImage: "pawprint.fill") {
            CharacterMenuContent()
                .environmentObject(appDelegate.appState)
        }
        .menuBarExtraStyle(.window)
    }
}

// Borderless overlay window mouse eventlerini almıyor ki tıklama
// alttaki uygulamaya değil, karaktere gitsin (bkz. ContentView hover-polling).
private final class OverlayWindow: NSWindow {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    let appState = AppState()
    private var overlayWindow: NSWindow?
    private var edgeGlow: EdgeGlowController?

    func applicationDidFinishLaunching(_ notification: Notification) {
        // Dock ikonu yok, sadece menü çubuğu — masaüstü minik uygulama davranışı.
        NSApp.setActivationPolicy(.accessory)
        edgeGlow = EdgeGlowController(appState: appState)
        setupOverlayWindow()
    }

    private func setupOverlayWindow() {
        guard let screen = NSScreen.main else { return }

        let window = OverlayWindow(
            contentRect: screen.frame,
            styleMask: [.borderless],
            backing: .buffered,
            defer: false
        )
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = false
        // .screenSaver seviyesi Dock ve menü çubuğunun da üstünde —
        // karakter ikonların/yazıların üzerinden geçsin diye.
        window.level = .screenSaver
        window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        window.ignoresMouseEvents = true // varsayılan: tamamen tıklama geçirgen

        let hosting = NSHostingView(rootView: ContentView().environmentObject(appState))
        hosting.frame = screen.frame
        window.contentView = hosting

        window.orderFrontRegardless()
        overlayWindow = window
        appState.overlayWindow = window
    }
}
