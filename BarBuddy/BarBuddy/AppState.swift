//
//  AppState.swift
//  BarBuddy
//

import AppKit
import Combine

enum WalkBar {
    case bottom // Dock hizası, büyük boy
    case top    // menü çubuğu hizası, küçük boy
}

final class AppState: ObservableObject {
    // Yürüme hızı, pt/sn. Menü panelindeki slider bu aralıkta.
    static let walkSpeedRange: ClosedRange<Double> = 20...500
    static let defaultWalkSpeed: Double = 120

    // Seçili GIF'in dosya adı (CharacterFile.id).
    @Published var selectedID: String? {
        didSet { UserDefaults.standard.set(selectedID, forKey: Keys.selectedID) }
    }
    @Published var characterEnabled: Bool {
        didSet { UserDefaults.standard.set(characterEnabled, forKey: Keys.characterEnabled) }
    }
    @Published var walkBar: WalkBar = .bottom
    @Published var walkSpeed: Double {
        didSet { UserDefaults.standard.set(walkSpeed, forKey: Keys.walkSpeed) }
    }

    // Ekran kenarı ışığı (bkz. EdgeGlow.swift). Hız: dakikadaki tur sayısı.
    static let glowSpeedRange: ClosedRange<Double> = 2...40
    static let defaultGlowSpeed: Double = 10
    // Şerit kalınlığı, pt. Üst sınır düşük tutuldu: kalın şerit ekranı yiyor.
    static let glowWidthRange: ClosedRange<Double> = 1...6
    static let defaultGlowWidth: Double = 3

    @Published var glowEnabled: Bool {
        didSet { UserDefaults.standard.set(glowEnabled, forKey: Keys.glowEnabled) }
    }
    @Published var glowMode: GlowMode {
        didSet { UserDefaults.standard.set(glowMode == .solid, forKey: Keys.glowSolid) }
    }
    // Sabit renk modunun rengi: hazır renklerden biri ya da paletten seçilen.
    @Published var glowColor: NSColor {
        didSet { UserDefaults.standard.set(GlowPalette.components(glowColor), forKey: Keys.glowColor) }
    }
    @Published var glowSpeed: Double {
        didSet { UserDefaults.standard.set(glowSpeed, forKey: Keys.glowSpeed) }
    }
    @Published var glowEffect: GlowEffect {
        didSet { UserDefaults.standard.set(glowEffect.rawValue, forKey: Keys.glowEffect) }
    }
    @Published var glowWidth: Double {
        didSet { UserDefaults.standard.set(glowWidth, forKey: Keys.glowWidth) }
    }

    // Characters/ klasöründeki GIF'ler build sırasında app bundle'ına
    // kopyalanıyor. Liste (menü) açılışta hemen hazır; kareler ise arka
    // planda decode ediliyor (büyük GIF saniyeler sürebiliyor).
    let characterFiles: [CharacterFile]
    @Published private(set) var loadedCharacters: [String: CustomCharacter] = [:]

    // AppDelegate overlay window'u oluşturunca burayı set ediyor.
    // ContentView bunu hover-based click-through için kullanıyor.
    weak var overlayWindow: NSWindow?

    private enum Keys {
        static let selectedID = "selectedCharacterID"
        static let characterEnabled = "characterEnabled"
        static let walkSpeed = "walkSpeedPointsPerSecond"
        static let glowEnabled = "glowEnabled"
        static let glowSolid = "glowSolidColor"
        static let glowColor = "glowColorRGB"
        static let glowSpeed = "glowRotationsPerMinute"
        static let glowEffect = "glowEffect"
        static let glowWidth = "glowLineWidth"
    }

    var selectedCustom: CustomCharacter? {
        guard let selectedID else { return nil }
        return loadedCharacters[selectedID] // henüz yüklenmediyse nil → boş
    }

    init() {
        let files = CharacterFile.bundled()
        characterFiles = files

        let defaults = UserDefaults.standard
        let savedID = defaults.string(forKey: Keys.selectedID)
        // Kayıtlı GIF bundle'dan çıkarılmışsa ilk GIF'e düş.
        selectedID = files.contains { $0.id == savedID } ? savedID : files.first?.id
        characterEnabled = defaults.object(forKey: Keys.characterEnabled) as? Bool ?? true
        let savedSpeed = defaults.object(forKey: Keys.walkSpeed) as? Double ?? Self.defaultWalkSpeed
        walkSpeed = min(max(savedSpeed, Self.walkSpeedRange.lowerBound), Self.walkSpeedRange.upperBound)

        glowEnabled = defaults.object(forKey: Keys.glowEnabled) as? Bool ?? false
        glowMode = defaults.bool(forKey: Keys.glowSolid) ? .solid : .rainbow
        let savedColor = (defaults.array(forKey: Keys.glowColor) as? [Double]).flatMap(GlowPalette.color(components:))
        glowColor = savedColor ?? GlowPalette.presets[0]
        let savedGlowSpeed = defaults.object(forKey: Keys.glowSpeed) as? Double ?? Self.defaultGlowSpeed
        glowSpeed = min(max(savedGlowSpeed, Self.glowSpeedRange.lowerBound), Self.glowSpeedRange.upperBound)
        glowEffect = defaults.string(forKey: Keys.glowEffect).flatMap(GlowEffect.init(rawValue:)) ?? .flow
        let savedWidth = defaults.object(forKey: Keys.glowWidth) as? Double ?? Self.defaultGlowWidth
        glowWidth = min(max(savedWidth, Self.glowWidthRange.lowerBound), Self.glowWidthRange.upperBound)

        // Seçili GIF önce yüklensin ki ekranda bir an önce görünsün.
        let selected = selectedID
        let ordered = files.sorted { a, _ in a.id == selected }
        Task.detached(priority: .userInitiated) { [weak self] in
            for file in ordered {
                guard let character = CustomCharacter(file: file) else { continue }
                await self?.store(character)
            }
        }
    }

    private func store(_ character: CustomCharacter) {
        loadedCharacters[character.file.id] = character
    }
}
