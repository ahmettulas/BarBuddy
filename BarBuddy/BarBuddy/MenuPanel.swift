//
//  MenuPanel.swift
//  BarBuddy
//

import SwiftUI
import AppKit

// .window stili: .menu stilindeki NSMenu Slider göstermiyor, hız çubuğu için panel.
// Akordeon düzen: açılışta sadece başlıklar (ve özetleri) görünüyor, aynı
// anda tek bölüm açılıyor — panel ekranın büyük kısmını kapatmasın.
struct CharacterMenuContent: View {
    @EnvironmentObject var appState: AppState
    @State private var expanded: PanelSection?
    @State private var showsPalette = false

    private enum PanelSection {
        case character, glow
    }

    var body: some View {
        VStack(spacing: 8) {
            card(.character, icon: "pawprint.fill", tint: .orange,
                 title: "Karakter", subtitle: characterSummary) {
                Toggle("Karakter", isOn: $appState.characterEnabled)
                    .toggleStyle(.switch)
                    .controlSize(.mini)
                    .labelsHidden()
            } content: {
                characterContent
                    .disabled(!appState.characterEnabled)
                    .opacity(appState.characterEnabled ? 1 : 0.45)
            }

            card(.glow, icon: "sparkles", tint: .purple,
                 title: "Kenar Işığı", subtitle: glowSummary) {
                Toggle("Kenar Işığı", isOn: $appState.glowEnabled)
                    .toggleStyle(.switch)
                    .controlSize(.mini)
                    .labelsHidden()
            } content: {
                glowContent
                    .disabled(!appState.glowEnabled)
                    .opacity(appState.glowEnabled ? 1 : 0.45)
            }

            HStack {
                Text("BarBuddy")
                    .font(.caption)
                    .foregroundStyle(.tertiary)
                Spacer()
                Button {
                    NSApplication.shared.terminate(nil)
                } label: {
                    Label("Çıkış", systemImage: "power")
                        .font(.caption)
                }
                .buttonStyle(.borderless)
                .keyboardShortcut("q")
            }
            .padding(.horizontal, 4)
            .padding(.top, 2)
        }
        .padding(10)
        .frame(width: 280)
    }

    // MARK: - Özetler (kapalı başlıkta görünen tek satır)

    private var characterSummary: String {
        guard appState.characterEnabled else { return "Kapalı" }
        let name = appState.characterFiles.first { $0.id == appState.selectedID }?.name ?? "Yok"
        let bar = appState.walkBar == .top ? "Menü çubuğu" : "Dock"
        return "\(name) · \(bar)"
    }

    private var glowSummary: String {
        guard appState.glowEnabled else { return "Kapalı" }
        let color = appState.glowMode == .rainbow ? "RGB" : "Sabit renk"
        return "\(color) · \(appState.glowEffect.title)"
    }

    // MARK: - Bölüm içerikleri

    private var characterContent: some View {
        VStack(alignment: .leading, spacing: 12) {
            if appState.characterFiles.isEmpty {
                Text("Characters/ klasöründe GIF yok")
                    .font(.callout)
                    .foregroundStyle(.secondary)
            } else if appState.characterFiles.count > 5 {
                ScrollView {
                    characterList
                }
                .frame(maxHeight: 150)
            } else {
                characterList
            }

            field("Konum") {
                Picker("Konum", selection: $appState.walkBar) {
                    Text("Dock").tag(WalkBar.bottom)
                    Text("Menü Çubuğu").tag(WalkBar.top)
                }
                .pickerStyle(.segmented)
                .labelsHidden()
            }

            field("Hız") {
                HStack(spacing: 8) {
                    Image(systemName: "tortoise.fill")
                        .foregroundStyle(.secondary)
                    Slider(value: $appState.walkSpeed, in: AppState.walkSpeedRange)
                    Image(systemName: "hare.fill")
                        .foregroundStyle(.secondary)
                }
            }
        }
    }

    private var characterList: some View {
        VStack(alignment: .leading, spacing: 2) {
            ForEach(appState.characterFiles) { file in
                characterRow(file)
            }
        }
    }

    private var glowContent: some View {
        VStack(alignment: .leading, spacing: 12) {
            field("Renk") {
                HStack(spacing: 0) {
                    swatch(isSelected: appState.glowMode == .rainbow,
                           fill: AngularGradient(colors: [.red, .yellow, .green, .cyan, .blue, .purple, .red],
                                                 center: .center)) {
                        appState.glowMode = .rainbow
                    }
                    ForEach(GlowPalette.presets.indices, id: \.self) { index in
                        let preset = GlowPalette.presets[index]
                        swatch(isSelected: appState.glowMode == .solid && GlowPalette.isSame(appState.glowColor, preset),
                               fill: Color(nsColor: preset)) {
                            appState.glowMode = .solid
                            appState.glowColor = preset
                        }
                    }
                    paletteButton
                }

                if showsPalette {
                    HueSaturationPicker(color: Binding(
                        get: { appState.glowColor },
                        set: { newColor in
                            appState.glowMode = .solid
                            appState.glowColor = newColor
                        }
                    ))
                    .transition(.opacity)
                }
            }

            field("Efekt") {
                HStack(spacing: 6) {
                    ForEach(GlowEffect.allCases, id: \.self) { effect in
                        effectChip(effect)
                    }
                }
            }

            // Statik efektte hareket yok, hız ayarı anlamsız.
            if appState.glowEffect != .still {
                field("Hız") {
                    HStack(spacing: 8) {
                        Image(systemName: "tortoise.fill")
                            .foregroundStyle(.secondary)
                        Slider(value: $appState.glowSpeed, in: AppState.glowSpeedRange)
                        Image(systemName: "hare.fill")
                            .foregroundStyle(.secondary)
                    }
                }
            }

            // step: her değişimde kenar maskesi yeniden çiziliyor,
            // sürüklerken gereksiz yere yüzlerce kez çizilmesin.
            field("Kalınlık") {
                HStack(spacing: 8) {
                    Text("İnce")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                    Slider(value: $appState.glowWidth, in: AppState.glowWidthRange, step: 0.5)
                    Text("Kalın")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }
        }
    }

    // MARK: - Parçalar

    private func card<Trailing: View, Content: View>(
        _ section: PanelSection,
        icon: String,
        tint: Color,
        title: String,
        subtitle: String,
        @ViewBuilder trailing: () -> Trailing,
        @ViewBuilder content: () -> Content
    ) -> some View {
        let isOpen = expanded == section
        return VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 10) {
                Image(systemName: icon)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundStyle(.white)
                    .frame(width: 26, height: 26)
                    .background(tint.gradient, in: RoundedRectangle(cornerRadius: 7))
                VStack(alignment: .leading, spacing: 1) {
                    Text(title)
                        .font(.system(size: 13, weight: .semibold))
                    Text(subtitle)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                }
                Spacer(minLength: 4)
                trailing()
                Image(systemName: "chevron.right")
                    .font(.caption.weight(.semibold))
                    .foregroundStyle(.tertiary)
                    .rotationEffect(.degrees(isOpen ? 90 : 0))
            }
            .padding(10)
            .contentShape(Rectangle())
            // Toggle kendi tıklamasını yutuyor; başlığın geri kalanı aç/kapa.
            .onTapGesture {
                withAnimation(.snappy(duration: 0.25)) {
                    expanded = isOpen ? nil : section
                }
            }

            if isOpen {
                Divider()
                    .padding(.horizontal, 10)
                content()
                    .padding(10)
                    .transition(.opacity)
            }
        }
        .background(Color.primary.opacity(0.05), in: RoundedRectangle(cornerRadius: 10))
    }

    private func field<Content: View>(_ title: String, @ViewBuilder content: () -> Content) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(title)
                .font(.caption.weight(.medium))
                .foregroundStyle(.secondary)
            content()
        }
    }

    // Seçili kutucuğun etrafında halka; kutucuklar satıra eşit yayılıyor.
    private func swatch<Fill: ShapeStyle>(isSelected: Bool, fill: Fill, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Circle()
                .fill(fill)
                .frame(width: 16, height: 16)
                .overlay(Circle().strokeBorder(.primary.opacity(0.15), lineWidth: 0.5))
                .padding(3)
                .overlay(Circle().strokeBorder(isSelected ? Color.primary : .clear, lineWidth: 1.5))
                .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .frame(maxWidth: .infinity)
    }

    // Paletten özel renk seçiliyken kutucuk o rengi gösteriyor; tıklayınca
    // panelin içinde renk alanı açılıp kapanıyor.
    private var paletteButton: some View {
        let isCustom = appState.glowMode == .solid && !GlowPalette.isPreset(appState.glowColor)
        return Button {
            withAnimation(.snappy(duration: 0.2)) {
                showsPalette.toggle()
            }
        } label: {
            ZStack {
                if isCustom {
                    Circle()
                        .fill(Color(nsColor: appState.glowColor))
                        .overlay(Circle().strokeBorder(.primary.opacity(0.15), lineWidth: 0.5))
                }
                Image(systemName: "paintpalette.fill")
                    .font(.system(size: isCustom ? 9 : 14))
                    .symbolRenderingMode(isCustom ? .monochrome : .multicolor)
                    .foregroundStyle(.white)
            }
            .frame(width: 16, height: 16)
            .padding(3)
            .overlay(Circle().strokeBorder(isCustom || showsPalette ? Color.primary : .clear, lineWidth: 1.5))
            .contentShape(Circle())
        }
        .buttonStyle(.plain)
        .frame(maxWidth: .infinity)
        .help("Paletten renk seç")
    }

    private func effectChip(_ effect: GlowEffect) -> some View {
        let isSelected = appState.glowEffect == effect
        return Button {
            appState.glowEffect = effect
        } label: {
            VStack(spacing: 4) {
                Image(systemName: effect.icon)
                    .font(.system(size: 14))
                Text(effect.title)
                    .font(.caption)
            }
            .frame(maxWidth: .infinity)
            .padding(.vertical, 8)
            .foregroundStyle(isSelected ? Color.accentColor : .primary)
            .background(isSelected ? Color.accentColor.opacity(0.15) : Color.primary.opacity(0.05),
                        in: RoundedRectangle(cornerRadius: 8))
            .overlay(RoundedRectangle(cornerRadius: 8)
                .strokeBorder(isSelected ? Color.accentColor.opacity(0.6) : .clear, lineWidth: 1))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }

    private func characterRow(_ file: CharacterFile) -> some View {
        let isSelected = appState.selectedID == file.id
        return Button {
            appState.selectedID = file.id
        } label: {
            HStack {
                Text(file.name)
                Spacer()
                if isSelected {
                    Image(systemName: "checkmark")
                        .foregroundStyle(Color.accentColor)
                }
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 5)
            .background(isSelected ? Color.accentColor.opacity(0.12) : .clear,
                        in: RoundedRectangle(cornerRadius: 6))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }
}

// Panelin içinde renk alanı: yatay = renk tonu, dikey = doygunluk (altta
// beyaza gidiyor). Parlaklık hep tam: koyu renk kenar ışığında görünmüyor.
// NSColorPanel yerine bu: o ayrı pencereye tıklayınca menü paneli kapanıyor
// ve seçim yarıda kalıyordu.
struct HueSaturationPicker: View {
    @Binding var color: NSColor

    private let height: CGFloat = 80
    private let hueStops = (0...12).map { Color(hue: Double($0) / 12, saturation: 1, brightness: 1) }

    var body: some View {
        GeometryReader { geo in
            let hsb = color.usingColorSpace(.sRGB) ?? color
            ZStack {
                RoundedRectangle(cornerRadius: 8)
                    .fill(LinearGradient(colors: hueStops, startPoint: .leading, endPoint: .trailing))
                RoundedRectangle(cornerRadius: 8)
                    .fill(LinearGradient(colors: [.clear, .white], startPoint: .top, endPoint: .bottom))
                RoundedRectangle(cornerRadius: 8)
                    .strokeBorder(.primary.opacity(0.15), lineWidth: 0.5)
                Circle()
                    .fill(Color(nsColor: color))
                    .frame(width: 14, height: 14)
                    .overlay(Circle().strokeBorder(.white, lineWidth: 2))
                    .shadow(color: .black.opacity(0.35), radius: 1.5)
                    .position(x: hsb.hueComponent * geo.size.width,
                              y: (1 - hsb.saturationComponent) * geo.size.height)
            }
            .contentShape(Rectangle())
            .gesture(
                DragGesture(minimumDistance: 0)
                    .onChanged { value in
                        // Uçlar kırpılıyor: ton 1 = 0'a, doygunluk 0 tonu
                        // kaybettiriyor; ikisinde de gösterge yerinden zıplıyordu.
                        let hue = min(max(value.location.x / geo.size.width, 0), 0.999)
                        let saturation = min(max(1 - value.location.y / geo.size.height, 0.03), 1)
                        color = NSColor(hue: hue, saturation: saturation, brightness: 1, alpha: 1)
                    }
            )
        }
        .frame(height: height)
    }
}
