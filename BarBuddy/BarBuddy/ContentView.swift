//
//  ContentView.swift
//  BarBuddy
//
//  Created by Ahmet Ulaş on 23.09.2026.
//

import SwiftUI
import AppKit
import AVFoundation
import QuartzCore

struct ContentView: View {
    @EnvironmentObject var appState: AppState

    @State private var xPosition: CGFloat = 100
    @State private var characterY: CGFloat = 0
    @State private var facingRight: Bool = true
    @State private var isBouncing: Bool = false
    @State private var isPressed: Bool = false
    @State private var animationTime: Double = 0 // GIF karesi seçimi için, basılıyken durur
    @State private var audioPlayer: AVAudioPlayer?
    @State private var hitTestTimer: Timer?
    @State private var walkTimer: Timer?

    private let bottomCharacterSize: CGFloat = 80
    private let topCharacterSize: CGFloat = 22

    private var characterSize: CGFloat {
        let base = appState.walkBar == .top ? topCharacterSize : bottomCharacterSize
        return base * (appState.selectedCustom?.file.scale ?? 1)
    }

    // GIF'ler kare olmayabilir: yükseklik sabit, genişlik en-boy oranından.
    private var characterWidth: CGFloat {
        guard let custom = appState.selectedCustom else { return characterSize }
        return characterSize * custom.aspectRatio
    }

    private var facingScale: CGFloat {
        var right = facingRight
        if appState.selectedCustom?.facesLeft == true {
            right.toggle()
        }
        return right ? 1 : -1
    }

    @ViewBuilder
    private var characterImage: some View {
        if let custom = appState.selectedCustom {
            let frame = custom.frame(at: animationTime)
            // Küçük (pixel-art) GIF'ler büyütülünce bulanıklaşmasın.
            Image(decorative: frame, scale: 1)
                .resizable()
                .interpolation(CGFloat(frame.height) < characterSize ? .none : .high)
                .scaledToFit()
        } else {
            // GIF henüz yükleniyor (1-2 sn) veya hiç GIF yok.
            Color.clear
        }
    }

    var body: some View {
        GeometryReader { geo in
            characterImage
                .frame(width: characterWidth, height: characterSize)
                .scaleEffect(x: facingScale, y: 1)
                .scaleEffect(isBouncing ? 0.9 : 1)
                .position(x: xPosition, y: characterY)
                .opacity(appState.characterEnabled ? 1 : 0)
                // onTapGesture yerine minimumDistance: 0 drag: basılı tutma
                // süresini yakalayıp o sürede yürümeyi durdurabilmek için.
                .gesture(
                    DragGesture(minimumDistance: 0)
                        .onChanged { _ in
                            if !isPressed { isPressed = true }
                        }
                        .onEnded { _ in
                            isPressed = false
                            playSound()
                            bounce()
                        }
                )
                .onAppear {
                    characterY = yPosition(for: appState.walkBar, screenHeight: geo.size.height)
                    setActive(appState.characterEnabled, screenSize: geo.size)
                }
                .onChange(of: appState.characterEnabled) { _, enabled in
                    if !enabled { stopSound() }
                    setActive(enabled, screenSize: geo.size)
                }
                .onChange(of: appState.selectedID) { _, _ in
                    // Önceki karakterin şarkısı yeni karakterde çalmaya devam etmesin.
                    stopSound()
                    animationTime = 0
                    bounce()
                }
                // GIF seçilince veya kareleri sonradan yüklenince genişlik
                // değişiyor; kenar sınırlarını yeniden hesapla.
                .onChange(of: appState.selectedCustom?.file.id) { _, _ in
                    startWalking(screenWidth: geo.size.width)
                }
                .onChange(of: appState.walkBar) { _, newBar in
                    reposition(for: newBar, screenSize: geo.size)
                }
        }
        .ignoresSafeArea()
    }

    // Menü çubuğu ve Dock yüksekliğini screen.visibleFrame'den çıkarıyoruz.
    // Dock otomatik gizliyse inset 0 gelir, o yüzden alt sınırda fallback var.
    // Window level Dock/menü çubuğundan yüksek (.screenSaver) olduğu için
    // karakter ikonların/yazıların ÜSTÜNDEN geçiyor — o yüzden menü çubuğu
    // şeridinin ortasına, Dock'ta da ikon şeridinin ortasına konumlandırıyoruz.
    private func yPosition(for bar: WalkBar, screenHeight: CGFloat) -> CGFloat {
        guard let screen = appState.overlayWindow?.screen ?? NSScreen.main else {
            return bar == .top ? 14 : screenHeight - 40
        }
        switch bar {
        case .top:
            let menuBarHeight = screen.frame.maxY - screen.visibleFrame.maxY
            return max(menuBarHeight / 2, 12)
        case .bottom:
            let dockInset = screen.visibleFrame.minY - screen.frame.minY
            let dockHeight = max(dockInset, 60)
            return screenHeight - dockHeight / 2
        }
    }

    // Karakter kapalıyken pencere kaldırılmıyor (SwiftUI güncellemeleri
    // durabiliyor), sadece görünmez: timer'lar duruyor, pencere tamamen
    // tıklama geçirgen — boşta CPU harcamasın.
    private func setActive(_ active: Bool, screenSize: CGSize) {
        if active {
            startWalking(screenWidth: screenSize.width)
            startHitTestPolling(screenHeight: screenSize.height)
        } else {
            walkTimer?.invalidate()
            walkTimer = nil
            hitTestTimer?.invalidate()
            hitTestTimer = nil
            appState.overlayWindow?.ignoresMouseEvents = true
        }
    }

    private func reposition(for bar: WalkBar, screenSize: CGSize) {
        characterY = yPosition(for: bar, screenHeight: screenSize.height)
        startWalking(screenWidth: screenSize.width)
    }

    // withAnimation kullanmıyoruz: SwiftUI o zaman xPosition'ı hedefe anında
    // atar (sadece ekranda yumuşak kayar), hit-test bu değeri okuduğunda hep
    // uç noktada buluyordu — tıklama neredeyse hiç isabet etmiyordu. Bunun
    // yerine xPosition'ı her frame'de gerçek zamanlı elle ilerletiyoruz, o
    // yüzden state = gerçek konum.
    private func startWalking(screenWidth: CGFloat) {
        walkTimer?.invalidate()
        // GIF/konum değişince de çağrılıyor; kapalıyken yeniden başlamasın.
        guard appState.characterEnabled else { return }
        let leftBound = characterWidth / 2
        let rightBound = screenWidth - characterWidth / 2
        xPosition = min(max(xPosition, leftBound), rightBound)

        var lastTime = CACurrentMediaTime()
        walkTimer = Self.commonModeTimer(interval: 1.0 / 60.0) {
            let now = CACurrentMediaTime()
            // Herhangi bir nedenle timer gecikirse (sistem yükü vb.) biriken
            // dt figürü ileri zıplatmasın diye sınırlıyoruz.
            let dt = min(CGFloat(now - lastTime), 1.0 / 30.0)
            lastTime = now
            // Gesture iptal olursa onEnded gelmiyor ve isPressed true kalıp
            // karakteri sonsuza dek donduruyordu; fare bırakılmışsa sıfırla.
            if isPressed && NSEvent.pressedMouseButtons == 0 {
                isPressed = false
            }
            if isPressed { return }
            animationTime += Double(dt)

            // Menüden anlık değişebilsin diye her karede appState'ten okunuyor.
            let speed = CGFloat(appState.walkSpeed)
            var next = xPosition + (facingRight ? 1 : -1) * speed * dt
            if next >= rightBound {
                next = rightBound
                facingRight = false
            } else if next <= leftBound {
                next = leftBound
                facingRight = true
            }
            xPosition = next
        }
    }

    private func bounce() {
        withAnimation(.easeOut(duration: 0.1)) {
            isBouncing = true
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.1) {
            withAnimation(.easeIn(duration: 0.1)) {
                isBouncing = false
            }
        }
    }

    private func stopSound() {
        audioPlayer?.stop()
        audioPlayer = nil
    }

    private func playSound() {
        // Ses dosyası adlandırması: bkz. CharacterFile.findSound.
        if let url = appState.selectedCustom?.file.soundURL {
            do {
                audioPlayer = try AVAudioPlayer(contentsOf: url)
                audioPlayer?.play()
            } catch {
                NSSound(named: "Pop")?.play()
            }
        } else {
            NSSound(named: "Pop")?.play()
        }
    }

    // Overlay window varsayılan olarak tıklama geçirgen (ignoresMouseEvents = true).
    // Fare karakterin üstündeyken window'u geçici olarak geçirgen olmaktan çıkarıyoruz,
    // böylece tıklama karaktere gidiyor; başka yerdeyse alttaki uygulamaya/menüye geçiyor.
    private func startHitTestPolling(screenHeight: CGFloat) {
        hitTestTimer?.invalidate()
        hitTestTimer = Self.commonModeTimer(interval: 1.0 / 30.0) {
            guard let window = appState.overlayWindow else { return }
            let mouse = NSEvent.mouseLocation
            let charScreenX = window.frame.origin.x + xPosition
            let charScreenY = window.frame.origin.y + (screenHeight - characterY)
            let hitRadius = max(characterWidth, characterSize) / 2 + 10
            let dx = mouse.x - charScreenX
            let dy = mouse.y - charScreenY
            let inside = (dx * dx + dy * dy) <= (hitRadius * hitRadius)
            if window.ignoresMouseEvents == inside {
                window.ignoresMouseEvents = !inside
            }
        }
    }

    // scheduledTimer sadece .default modda çalışıyor: menü açıkken veya fare
    // basılıyken run loop eventTracking moduna geçip karakteri donduruyordu.
    // .common modu her ikisini de kapsıyor.
    private static func commonModeTimer(interval: TimeInterval, _ tick: @escaping () -> Void) -> Timer {
        let timer = Timer(timeInterval: interval, repeats: true) { _ in tick() }
        RunLoop.main.add(timer, forMode: .common)
        return timer
    }
}

#Preview {
    ContentView()
        .environmentObject(AppState())
}
