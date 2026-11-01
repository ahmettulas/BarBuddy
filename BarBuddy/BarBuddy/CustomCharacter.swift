//
//  CustomCharacter.swift
//  BarBuddy
//

import AppKit
import ImageIO

// App bundle'ına gömülü bir GIF karakterin kimliği (Characters/ klasörü).
// Sadece dosya adından türetiliyor, anında hazır: menü açılışta tam
// listeyle kuruluyor, sonradan öğe eklenmiyor (sonradan eklenince SwiftUI
// menüsü karışıyordu).
//
// Dosya adı = menüde görünen ad. GIF'teki karakter sola bakıyorsa adın
// sonuna "_left" eklenir (ör. "Savaşçı_left.gif"), yürürken doğru yöne çevrilir.
//
// Proje varsayılanı MainActor; bu tipler arka planda kullanıldığı için
// açıkça nonisolated (aksi halde Xcode debugger'ı uygulamayı durduruyordu).
nonisolated struct CharacterFile: Identifiable, Hashable, Sendable {
    let id: String          // dosya adı (ör. "Savaşçı.gif")
    let name: String
    let facesLeft: Bool
    let url: URL
    let soundURL: URL? // tıklayınca çalan ses, yoksa sistem "Pop" sesi
    let scale: CGFloat // boy çarpanı, bkz. scales

    // GIF'teki karakter çerçeveye göre küçük kalıyorsa boy çarpanı (ad → çarpan).
    // Listede olmayan karakter 1x.
    private static let scales: [String: CGFloat] = [
        "alkıskedy": 1.3,
        "dancecat": 1.3,
    ]

    init(url: URL) {
        let baseName = url.deletingPathExtension().lastPathComponent
        let leftSuffix = "_left"
        self.id = url.lastPathComponent
        self.facesLeft = baseName.lowercased().hasSuffix(leftSuffix)
        self.name = facesLeft ? String(baseName.dropLast(leftSuffix.count)) : baseName
        self.url = url
        self.soundURL = Self.findSound(for: name)
        self.scale = Self.scales[name] ?? 1
    }

    // Characters/ içinde GIF'le aynı adlı ses: "uicat.mp3", "uicatsound.mp3",
    // "uicat_sound.mp3", "uicat-sound.mp3" veya "uicat sound.mp3".
    private static func findSound(for name: String) -> URL? {
        let names = [name, name + "sound", name + "_sound", name + "-sound", name + " sound"]
        let extensions = ["mp3", "wav", "m4a", "caf", "aiff"]
        for candidate in names {
            for ext in extensions {
                if let url = Bundle.main.url(forResource: candidate, withExtension: ext) {
                    return url
                }
            }
        }
        return nil
    }

    static func bundled() -> [CharacterFile] {
        (Bundle.main.urls(forResourcesWithExtension: "gif", subdirectory: nil) ?? [])
            .map(CharacterFile.init(url:))
            .sorted { $0.name.localizedStandardCompare($1.name) == .orderedAscending }
    }
}

// Decode edilmiş GIF. Kareler bir kere hazırlanıp bellekte tutuluyor;
// ContentView geçen süreye göre hangi karenin gösterileceğini frame(at:) ile soruyor.
nonisolated struct CustomCharacter: Sendable {
    let file: CharacterFile
    let frames: [CGImage]
    let frameEnds: [Double] // her karenin bittiği an, kümülatif (sn)

    var duration: Double { frameEnds.last ?? 0 }

    var aspectRatio: CGFloat {
        CGFloat(frames[0].width) / CGFloat(max(frames[0].height, 1))
    }

    func frame(at time: Double) -> CGImage {
        guard frames.count > 1, duration > 0 else { return frames[0] }
        let t = time.truncatingRemainder(dividingBy: duration)
        let index = frameEnds.firstIndex { t < $0 } ?? frames.count - 1
        return frames[index]
    }

    var facesLeft: Bool { file.facesLeft }

    init?(file: CharacterFile) {
        guard let source = CGImageSourceCreateWithURL(file.url as CFURL, nil) else { return nil }
        let count = CGImageSourceGetCount(source)
        guard count > 0 else { return nil }

        // Her kare bir kere, küçültülerek decode ediliyor (büyük GIF'lerde
        // tam boy decode hem yavaş hem bellek canavarı).
        let options: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceThumbnailMaxPixelSize: Self.decodePixelSize,
            kCGImageSourceShouldCacheImmediately: true,
        ]
        var decoded: [CGImage] = []
        var ends: [Double] = []
        var total: Double = 0
        for i in 0..<count {
            guard let image = CGImageSourceCreateThumbnailAtIndex(source, i, options as CFDictionary) else { continue }
            decoded.append(image)
            total += Self.delay(source: source, index: i)
            ends.append(total)
        }

        // Tüm karelerde dolu olan alanın birleşimi: sabit kırpma alanı ki
        // karakter kareler arasında zıplamasın.
        let content = Self.contentRect(of: decoded)
        let frames = decoded.compactMap { Self.prepare($0, content: content) }
        guard !frames.isEmpty, frames.count == ends.count else { return nil }

        self.file = file
        self.frames = frames
        self.frameEnds = ends
    }

    // Karakter en fazla 80pt gösteriliyor; Retina'da 2x + pay. Büyük GIF'ler
    // (ör. 1000x1000 x 100 kare) aksi halde yüzlerce MB bellek yer.
    private static let maxPixelSize: CGFloat = 240
    // Kırpmadan önceki decode boyu; kırpınca ~maxPixelSize'a insin diye daha büyük.
    private static let decodePixelSize = 400

    // Alfa'sı dolu alanın tüm karelerdeki birleşimi.
    // Sonuç 0...1 normalize, sol-üst orijinli (CGImage.cropping ile aynı).
    private static func contentRect(of images: [CGImage]) -> CGRect {
        var union = CGRect.null
        for image in images {
            guard let box = alphaBounds(of: image) else { continue }
            union = union.union(box)
        }
        guard !union.isNull else { return CGRect(x: 0, y: 0, width: 1, height: 1) }
        // Küçük tarama yuvarlama hatası yapabilir, kenarlara biraz pay.
        return union.insetBy(dx: -0.02, dy: -0.02)
            .intersection(CGRect(x: 0, y: 0, width: 1, height: 1))
    }

    private static func alphaBounds(of image: CGImage) -> CGRect? {
        let width = image.width, height = image.height
        guard let ctx = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8,
                                  bytesPerRow: width * 4, space: CGColorSpaceCreateDeviceRGB(),
                                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue),
              let data = ctx.data else { return nil }
        ctx.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
        let pixels = data.bindMemory(to: UInt8.self, capacity: width * height * 4)

        // Bitmap belleğinde satır 0 = görüntünün üstü.
        var minX = width, minY = height, maxX = -1, maxY = -1
        for y in 0..<height {
            for x in 0..<width where pixels[(y * width + x) * 4 + 3] > 16 {
                minX = min(minX, x); maxX = max(maxX, x)
                minY = min(minY, y); maxY = max(maxY, y)
            }
        }
        guard maxX >= 0 else { return nil }
        return CGRect(x: CGFloat(minX) / CGFloat(width),
                      y: CGFloat(minY) / CGFloat(height),
                      width: CGFloat(maxX - minX + 1) / CGFloat(width),
                      height: CGFloat(maxY - minY + 1) / CGFloat(height))
    }

    // Kırp + gerekiyorsa küçült. Küçük (pixel-art) GIF'ler büyütülmüyor.
    private static func prepare(_ image: CGImage, content: CGRect) -> CGImage? {
        let full = CGFloat(image.width), fullH = CGFloat(image.height)
        let crop = CGRect(x: content.minX * full, y: content.minY * fullH,
                          width: content.width * full, height: content.height * fullH).integral
        guard let cropped = image.cropping(to: crop) else { return nil }

        let scale = min(1, maxPixelSize / CGFloat(max(cropped.width, cropped.height)))
        let width = max(1, Int(CGFloat(cropped.width) * scale))
        let height = max(1, Int(CGFloat(cropped.height) * scale))
        guard let ctx = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8,
                                  bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(),
                                  bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        ctx.interpolationQuality = scale < 1 ? .high : .none
        ctx.draw(cropped, in: CGRect(x: 0, y: 0, width: width, height: height))
        return ctx.makeImage()
    }

    // Tarayıcılar gibi: 0.02 sn altındaki gecikmeleri 0.1 sn sayıyoruz,
    // yoksa bazı GIF'ler aşırı hızlı oynuyor.
    private static func delay(source: CGImageSource, index: Int) -> Double {
        guard let props = CGImageSourceCopyPropertiesAtIndex(source, index, nil) as? [CFString: Any],
              let gif = props[kCGImagePropertyGIFDictionary] as? [CFString: Any] else {
            return 0.1
        }
        let value = (gif[kCGImagePropertyGIFUnclampedDelayTime] as? Double)
            ?? (gif[kCGImagePropertyGIFDelayTime] as? Double)
            ?? 0.1
        return value < 0.02 ? 0.1 : value
    }
}
