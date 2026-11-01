//
//  EdgeGlow.swift
//  BarBuddy
//

import AppKit
import Combine
import QuartzCore

enum GlowMode {
    case rainbow // tam RGB halka
    case solid   // seçili tek renk
}

// LED efektleri. Renk moduyla birleşiyor: kayan efektlerde RGB dönen
// gökkuşağı, sabit renk ise kuyruklu iki ışık süzmesi; duran efektlerde
// halkanın tamamı yanıyor.
enum GlowEffect: String, CaseIterable {
    case flow    // kayma: ışık kenar boyunca akıyor
    case breathe // nefes: tüm halka yavaşça sönüp parlıyor
    case still   // statik: sabit halka

    var title: String {
        switch self {
        case .flow: "Kayma"
        case .breathe: "Nefes"
        case .still: "Statik"
        }
    }

    var icon: String {
        switch self {
        case .flow: "arrow.clockwise"
        case .breathe: "lungs.fill"
        case .still: "circle"
        }
    }

    var moves: Bool { self == .flow }
    var breathes: Bool { self == .breathe }
}

// Menüdeki hazır renk kutucukları. Bunların dışındaki her renk paletten
// seçilmiş sayılıyor (palet kutucuğu seçili görünür). Saf yardımcılar,
// nonisolated: AppState.init MainActor dışında çağırıyor.
nonisolated enum GlowPalette {
    static let presets: [NSColor] = [
        NSColor(srgbRed: 0.04, green: 0.45, blue: 1.00, alpha: 1), // mavi
        NSColor(srgbRed: 1.00, green: 0.23, blue: 0.19, alpha: 1), // kırmızı
        NSColor(srgbRed: 0.20, green: 0.84, blue: 0.29, alpha: 1), // yeşil
        NSColor(srgbRed: 1.00, green: 0.84, blue: 0.04, alpha: 1), // sarı
    ]

    static func components(_ color: NSColor) -> [Double] {
        let c = color.usingColorSpace(.sRGB) ?? color
        return [c.redComponent, c.greenComponent, c.blueComponent].map(Double.init)
    }

    static func color(components: [Double]) -> NSColor? {
        guard components.count == 3 else { return nil }
        return NSColor(srgbRed: components[0], green: components[1], blue: components[2], alpha: 1)
    }

    static func isSame(_ a: NSColor, _ b: NSColor) -> Bool {
        zip(components(a), components(b)).allSatisfy { abs($0 - $1) < 0.01 }
    }

    static func isPreset(_ color: NSColor) -> Bool {
        presets.contains { isSame($0, color) }
    }
}

struct GlowStyle: Equatable {
    var mode: GlowMode
    var effect: GlowEffect
    var color: NSColor
    var rotationsPerMinute: Double
    var lineWidth: CGFloat
}

// Ekran kenarı ışığı. Katmanlar:
//   container (mask: kenar şeridi + yumuşak halo, statik; nefes = opacity)
//     └ spinner (ekran köşegeni boyunda kare, kayarken dönüyor)
//         └ gradient (küçük conic gradient, spinner boyuna büyütülmüş)
// Animasyonlar tamamen Core Animation'da, her karede CPU işi yok. Gradient
// küçük çizilip büyütülüyor: tam boy conic gradient retina'da ~200MB tutuyordu.
final class EdgeGlowView: NSView {
    private let cornerRadius: CGFloat = 12
    // Çentiğin ekran kenarına birleştiği iç bükey köşe ve alt dış köşeler.
    private let notchTopRadius: CGFloat = 4
    private let notchBottomRadius: CGFloat = 10
    private let gradientSide: CGFloat = 512
    private let rotationKey = "rotation"
    private let breatheKey = "breathe"

    private let container = CALayer()
    private let spinner = CALayer()
    private let gradient = CAGradientLayer()
    private let maskLayer = CALayer()
    private var style: GlowStyle?

    private var lineWidth: CGFloat { style?.lineWidth ?? 3 }
    // Halo kalınlıkla büyüyor ama ince çizgide de görünür kalsın diye tabanı var.
    private var glowRadius: CGFloat { 8 + lineWidth * 3.5 }

    override init(frame: NSRect) {
        super.init(frame: frame)
        wantsLayer = true
        gradient.type = .conic
        gradient.startPoint = CGPoint(x: 0.5, y: 0.5)
        gradient.endPoint = CGPoint(x: 0.5, y: 0)
        gradient.bounds = CGRect(x: 0, y: 0, width: gradientSide, height: gradientSide)
        spinner.addSublayer(gradient)
        container.addSublayer(spinner)
        container.mask = maskLayer
        layer?.addSublayer(container)
        refreshGeometry()
    }

    required init?(coder: NSCoder) {
        fatalError("init(coder:) has not been implemented")
    }

    override func setFrameSize(_ newSize: NSSize) {
        super.setFrameSize(newSize)
        refreshGeometry()
    }

    // Çentik bilgisi window'un ekranından geliyor; window'a eklenince yeniden çiz.
    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        refreshGeometry()
    }

    func apply(_ newStyle: GlowStyle) {
        let old = style
        style = newStyle
        if old?.lineWidth != newStyle.lineWidth {
            refreshGeometry()
        }

        CATransaction.begin()
        CATransaction.setDisableActions(true)
        switch (newStyle.mode, newStyle.effect.moves) {
        case (.rainbow, _):
            gradient.colors = Self.rainbowColors()
            gradient.locations = nil
        case (.solid, true):
            let comet = Self.cometStops(color: newStyle.color)
            gradient.colors = comet.colors
            gradient.locations = comet.locations
        case (.solid, false):
            gradient.colors = [newStyle.color.cgColor, newStyle.color.cgColor]
            gradient.locations = nil
        }
        CATransaction.commit()

        let period = 60 / max(newStyle.rotationsPerMinute, 1)
        let periodChanged = old?.rotationsPerMinute != newStyle.rotationsPerMinute

        if !newStyle.effect.moves {
            spinner.removeAnimation(forKey: rotationKey)
        } else if periodChanged || spinner.animation(forKey: rotationKey) == nil {
            spin(period: period)
        }

        if !newStyle.effect.breathes {
            container.removeAnimation(forKey: breatheKey)
        } else if periodChanged || container.animation(forKey: breatheKey) == nil {
            breathe(period: period)
        }
    }

    // Hız değişince animasyon baştan kurulurken ışık zıplamasın diye
    // o anki ekrandaki açıdan devam ediyor.
    private func spin(period: CFTimeInterval) {
        let current = (spinner.presentation()?.value(forKeyPath: "transform.rotation.z") as? NSNumber)?.doubleValue ?? 0
        let animation = CABasicAnimation(keyPath: "transform.rotation.z")
        animation.fromValue = current
        animation.toValue = current - 2 * .pi // saat yönü
        animation.duration = period
        animation.repeatCount = .infinity
        animation.isRemovedOnCompletion = false
        spinner.add(animation, forKey: rotationKey)
    }

    // Bir nefes (sönüp parlama) = bir tur süresi.
    private func breathe(period: CFTimeInterval) {
        let animation = CABasicAnimation(keyPath: "opacity")
        animation.fromValue = 1
        animation.toValue = 0.12
        animation.duration = period / 2
        animation.autoreverses = true
        animation.repeatCount = .infinity
        animation.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
        animation.isRemovedOnCompletion = false
        container.add(animation, forKey: breatheKey)
    }

    func refreshGeometry() {
        guard bounds.width > 0, bounds.height > 0 else { return }
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        container.frame = bounds
        maskLayer.frame = bounds
        let notch = Self.notchRect(screen: window?.screen ?? NSScreen.main, size: bounds.size)
        maskLayer.contents = borderMask(size: bounds.size, notch: notch)

        // Dönerken köşeler açıkta kalmasın: kare, ekran köşegeni kadar.
        let side = hypot(bounds.width, bounds.height)
        spinner.bounds = CGRect(x: 0, y: 0, width: side, height: side)
        spinner.position = CGPoint(x: bounds.midX, y: bounds.midY)
        gradient.position = CGPoint(x: side / 2, y: side / 2)
        let scale = side / gradientSide
        gradient.transform = CATransform3DMakeScale(scale, scale, 1)
        CATransaction.commit()
    }

    // Kamera çentiği, view koordinatlarında (y yukarı). Çentik yüksekliği
    // menü çubuğu yüksekliğine eşit (safeAreaInsets.top); yanlardaki boş
    // alanların genişliğinden çentiğin x aralığı çıkıyor.
    private static func notchRect(screen: NSScreen?, size: CGSize) -> CGRect? {
        guard let screen, screen.safeAreaInsets.top > 0,
              let left = screen.auxiliaryTopLeftArea,
              let right = screen.auxiliaryTopRightArea else { return nil }
        let height = screen.safeAreaInsets.top
        let minX = left.width
        let maxX = size.width - right.width
        guard maxX > minX else { return nil }
        return CGRect(x: minX, y: size.height - height, width: maxX - minX, height: height)
    }

    // Şerit ekran kenarından içeride; çentik varsa üst kenar çentiğin
    // altından dolaşıyor (çentiğin arkasında kaybolmasın).
    private func borderPath(size: CGSize, notch: CGRect?) -> CGPath {
        let inset = lineWidth / 2
        let minX = inset, maxX = size.width - inset
        let minY = inset, maxY = size.height - inset
        let start = CGPoint(x: minX, y: size.height / 2)

        var corners: [(point: CGPoint, radius: CGFloat)] = [(CGPoint(x: minX, y: maxY), cornerRadius)]
        if let notch {
            let left = notch.minX - inset
            let right = notch.maxX + inset
            let bottom = notch.minY - inset
            corners += [
                (CGPoint(x: left, y: maxY), notchTopRadius),
                (CGPoint(x: left, y: bottom), notchBottomRadius),
                (CGPoint(x: right, y: bottom), notchBottomRadius),
                (CGPoint(x: right, y: maxY), notchTopRadius),
            ]
        }
        corners += [
            (CGPoint(x: maxX, y: maxY), cornerRadius),
            (CGPoint(x: maxX, y: minY), cornerRadius),
            (CGPoint(x: minX, y: minY), cornerRadius),
        ]

        let path = CGMutablePath()
        path.move(to: start)
        for (index, corner) in corners.enumerated() {
            let next = index + 1 < corners.count ? corners[index + 1].point : start
            path.addArc(tangent1End: corner.point, tangent2End: next, radius: corner.radius)
        }
        path.closeSubpath()
        return path
    }

    // Kenar şeridi + halo. Zaten bulanık olduğu için 1x çiziliyor,
    // retina çözünürlüğü sadece bellek harcardı.
    private func borderMask(size: CGSize, notch: CGRect?) -> CGImage? {
        let width = Int(size.width), height = Int(size.height)
        guard let ctx = CGContext(
            data: nil, width: width, height: height,
            bitsPerComponent: 8, bytesPerRow: 0,
            space: CGColorSpaceCreateDeviceRGB(),
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
        ) else { return nil }

        let path = borderPath(size: size, notch: notch)
        let white = CGColor(gray: 1, alpha: 1)
        ctx.setStrokeColor(white)
        ctx.setLineWidth(lineWidth)
        ctx.setLineJoin(.round)
        ctx.setShadow(offset: .zero, blur: glowRadius, color: white)
        // İkinci geçiş halo'yu yoğunlaştırıyor, tek geçişte çok sönük kalıyordu.
        for _ in 0..<2 {
            ctx.addPath(path)
            ctx.strokePath()
        }
        return ctx.makeImage()
    }

    private static func rainbowColors() -> [CGColor] {
        let steps = 12
        return (0...steps).map { i in
            NSColor(hue: CGFloat(i) / CGFloat(steps), saturation: 1, brightness: 1, alpha: 1).cgColor
        }
    }

    // Halka boyunca karşılıklı iki "kuyruklu yıldız": kuyruk soluk tabandan
    // başlayıp başa doğru parlaklaşıyor, baştan sonra keskin kesiliyor.
    // Taban tamamen sıfır değil ki kenar hep hafifçe belli olsun.
    private static func cometStops(color: NSColor) -> (colors: [CGColor], locations: [NSNumber]) {
        let base = color.withAlphaComponent(0.12).cgColor
        let tail = color.withAlphaComponent(0.35).cgColor
        let head = color.cgColor
        let colors = [base, tail, head, base, tail, head, base]
        let locations: [NSNumber] = [0, 0.3, 0.495, 0.5, 0.8, 0.995, 1]
        return (colors, locations)
    }
}

// Işık için ayrı, her zaman tıklama geçirgen pencere. Seviyesi Dock'un hemen
// altında: normal pencerelerin üstünde ama menü çubuğu ve Dock ikonları
// ışığın üstünde kalıyor. Karakter penceresi (.screenSaver) ise hepsinin üstünde.
final class EdgeGlowController {
    private let window: NSWindow
    private let glowView: EdgeGlowView
    private var cancellables = Set<AnyCancellable>()

    init(appState: AppState) {
        let frame = NSScreen.main?.frame ?? .zero
        window = NSWindow(contentRect: frame, styleMask: [.borderless], backing: .buffered, defer: false)
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = false
        window.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.dockWindow)) - 1)
        window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        window.ignoresMouseEvents = true

        glowView = EdgeGlowView(frame: CGRect(origin: .zero, size: frame.size))
        glowView.autoresizingMask = [.width, .height]
        window.contentView = glowView

        // $publisher'lar willSet'te yayınlıyor: appState'i okumak yerine
        // gelen değerleri kullanıyoruz.
        Publishers.CombineLatest3(
            Publishers.CombineLatest3(appState.$glowEnabled, appState.$glowMode, appState.$glowEffect),
            Publishers.CombineLatest(appState.$glowColor, appState.$glowSpeed),
            appState.$glowWidth
        )
        .sink { [weak self] first, second, width in
            let (enabled, mode, effect) = first
            let (color, speed) = second
            let style = GlowStyle(
                mode: mode,
                effect: effect,
                color: color,
                rotationsPerMinute: speed,
                lineWidth: CGFloat(width)
            )
            self?.update(enabled: enabled, style: style)
        }
        .store(in: &cancellables)

        // Çözünürlük / ekran değişince kenarlar ve çentik yeni ekrana otursun.
        NotificationCenter.default.publisher(for: NSApplication.didChangeScreenParametersNotification)
            .sink { [weak self] _ in
                guard let self, let screen = NSScreen.main else { return }
                window.setFrame(screen.frame, display: true)
                glowView.refreshGeometry()
            }
            .store(in: &cancellables)
    }

    private func update(enabled: Bool, style: GlowStyle) {
        guard enabled else {
            window.orderOut(nil)
            return
        }
        glowView.apply(style)
        window.orderFrontRegardless()
    }
}
