// Draws the PowerMeter app icon and writes an .icns (plus an optional 1024 px preview PNG).
// Usage (from the project root): swift scripts/make-icon.swift Resources/AppIcon.icns [preview.png]
// A power gauge with a lightning bolt over the Growatt logo (Resources/growatt-logo.png, supplied by
// the user) in its reversed form for dark backgrounds: "ROWATT" white, the "G" in its own green.
// Without the logo file it falls back to a "GROWATT" text wordmark.
import AppKit

let canvas = 1024
let tile = CGRect(x: 100, y: 100, width: 824, height: 824)  // macOS icon grid: 824 pt body
let tileRadius: CGFloat = 185
let gaugeCenter = CGPoint(x: 512, y: 592)
let gaugeRadius: CGFloat = 248
let gaugeWidth: CGFloat = 46
let gaugeStart: CGFloat = 215  // degrees; the gauge sweeps clockwise to gaugeEnd
let gaugeEnd: CGFloat = -35
let gaugeValue: CGFloat = 0.72
let logoPath = "Resources/growatt-logo.png"
let logoGreenEndsAt: CGFloat = 34 / 182  // the G spans x 0–30 of the 182 px logo; "ROWATT" starts at 37
let logoWidth: CGFloat = 560

enum Palette {
    static let brandGreen: UInt32 = 0x7EC137  // measured from the Growatt logo
    static var top: CGColor { rgb(0x2C343A) }
    static var bottom: CGColor { rgb(0x0E1215) }
    static var green: CGColor { rgb(brandGreen) }
    static var amber: CGColor { rgb(0xFFC542) }

    static func green(_ alpha: CGFloat) -> CGColor { rgb(brandGreen, alpha) }

    static func rgb(_ hex: UInt32, _ alpha: CGFloat = 1) -> CGColor {
        CGColor(srgbRed: CGFloat((hex >> 16) & 0xFF) / 255, green: CGFloat((hex >> 8) & 0xFF) / 255,
                blue: CGFloat(hex & 0xFF) / 255, alpha: alpha)
    }

    static func white(_ alpha: CGFloat) -> CGColor { CGColor(gray: 1, alpha: alpha) }
}

func gradient(_ colors: [CGColor], _ locations: [CGFloat]? = nil) -> CGGradient {
    CGGradient(colorsSpace: CGColorSpace(name: CGColorSpace.sRGB), colors: colors as CFArray, locations: locations)!
}

func radians(_ degrees: CGFloat) -> CGFloat { degrees * .pi / 180 }

func drawTile(_ ctx: CGContext) {
    let path = CGPath(roundedRect: tile, cornerWidth: tileRadius, cornerHeight: tileRadius, transform: nil)
    ctx.saveGState()
    ctx.setShadow(offset: CGSize(width: 0, height: -14), blur: 36, color: CGColor(gray: 0, alpha: 0.45))
    ctx.addPath(path)
    ctx.setFillColor(Palette.bottom)
    ctx.fillPath()
    ctx.restoreGState()

    ctx.saveGState()
    ctx.addPath(path)
    ctx.clip()
    ctx.drawLinearGradient(gradient([Palette.top, Palette.bottom]),
                           start: CGPoint(x: 512, y: tile.maxY), end: CGPoint(x: 512, y: tile.minY), options: [])
    let glow = gradient([Palette.green(0.26), Palette.green(0)])
    ctx.drawRadialGradient(glow, startCenter: gaugeCenter, startRadius: 0,
                           endCenter: gaugeCenter, endRadius: 400, options: [])
    let sheen = gradient([Palette.white(0.10), Palette.white(0)])
    ctx.drawLinearGradient(sheen, start: CGPoint(x: 512, y: tile.maxY), end: CGPoint(x: 512, y: tile.midY + 60), options: [])
    ctx.restoreGState()

    let edge = CGPath(roundedRect: tile.insetBy(dx: 1.5, dy: 1.5), cornerWidth: tileRadius - 1.5,
                      cornerHeight: tileRadius - 1.5, transform: nil)
    ctx.addPath(edge)
    ctx.setStrokeColor(Palette.white(0.12))
    ctx.setLineWidth(3)
    ctx.strokePath()
}

func arc(from start: CGFloat, to end: CGFloat, radius: CGFloat = gaugeRadius) -> CGPath {
    let path = CGMutablePath()
    path.addArc(center: gaugeCenter, radius: radius, startAngle: radians(start), endAngle: radians(end), clockwise: true)
    return path
}

func drawGauge(_ ctx: CGContext) {
    ctx.setLineCap(.round)
    ctx.addPath(arc(from: gaugeStart, to: gaugeEnd))
    ctx.setStrokeColor(Palette.white(0.12))
    ctx.setLineWidth(gaugeWidth)
    ctx.strokePath()

    for step in 0...10 {
        let angle = radians(gaugeStart - (gaugeStart - gaugeEnd) * CGFloat(step) / 10)
        let inner: CGFloat = 190, outer: CGFloat = step % 5 == 0 ? 214 : 206
        ctx.move(to: CGPoint(x: gaugeCenter.x + inner * cos(angle), y: gaugeCenter.y + inner * sin(angle)))
        ctx.addLine(to: CGPoint(x: gaugeCenter.x + outer * cos(angle), y: gaugeCenter.y + outer * sin(angle)))
    }
    ctx.setStrokeColor(Palette.white(0.30))
    ctx.setLineWidth(7)
    ctx.strokePath()

    let valueEnd = gaugeStart - (gaugeStart - gaugeEnd) * gaugeValue
    let band = arc(from: gaugeStart, to: valueEnd)
        .copy(strokingWithWidth: gaugeWidth, lineCap: .round, lineJoin: .round, miterLimit: 10)
    // The glow is cast by the gradient layer itself, so no differently coloured fill shows at the edges.
    ctx.saveGState()
    ctx.setShadow(offset: .zero, blur: 28, color: Palette.green(0.65))
    ctx.beginTransparencyLayer(auxiliaryInfo: nil)
    ctx.addPath(band)
    ctx.clip()
    ctx.drawLinearGradient(gradient([Palette.green, Palette.amber]),
                           start: CGPoint(x: gaugeCenter.x - gaugeRadius, y: gaugeCenter.y - 120),
                           end: CGPoint(x: gaugeCenter.x + gaugeRadius * 0.85, y: gaugeCenter.y + 160), options: [])
    ctx.endTransparencyLayer()
    ctx.restoreGState()
}

func drawBolt(_ ctx: CGContext) {
    let unit: [(CGFloat, CGFloat)] = [(0.20, 1.0), (-0.44, -0.07), (-0.03, -0.07), (-0.18, -1.0), (0.46, 0.13), (0.05, 0.13)]
    let scale: CGFloat = 152
    let path = CGMutablePath()
    for (index, point) in unit.enumerated() {
        let p = CGPoint(x: gaugeCenter.x + point.0 * scale, y: gaugeCenter.y - 6 + point.1 * scale)
        index == 0 ? path.move(to: p) : path.addLine(to: p)
    }
    path.closeSubpath()
    ctx.saveGState()
    ctx.setShadow(offset: .zero, blur: 44, color: Palette.green(0.75))
    ctx.addPath(path)
    ctx.setFillColor(Palette.white(1))
    ctx.fillPath()
    ctx.restoreGState()
    ctx.saveGState()
    ctx.addPath(path)
    ctx.clip()
    ctx.drawLinearGradient(gradient([Palette.white(1), Palette.rgb(0xEEF8E2)]),
                           start: CGPoint(x: 512, y: gaugeCenter.y + scale), end: CGPoint(x: 512, y: gaugeCenter.y - scale), options: [])
    ctx.restoreGState()
}

func drawWordmark() {
    let attributes: [NSAttributedString.Key: Any] = [
        .font: NSFont.systemFont(ofSize: 92, weight: .heavy),
        .foregroundColor: NSColor(white: 1, alpha: 0.96),
        .kern: 14,
    ]
    let text = NSAttributedString(string: "GROWATT", attributes: attributes)
    let size = text.size()
    // Kerning adds space after the last letter too; shift by half of it to stay optically centred.
    text.draw(at: CGPoint(x: (CGFloat(canvas) - size.width + 14) / 2, y: 196))
}

/// The Growatt logo, reversed for a dark background: everything right of the G is recoloured white
/// (keeping the logo's own alpha, so edges stay smooth), the G keeps its green. False if no logo file.
func drawLogo(_ ctx: CGContext) -> Bool {
    guard let data = FileManager.default.contents(atPath: logoPath),
          let logo = NSBitmapImageRep(data: data)?.cgImage else { return false }
    let height = logoWidth * CGFloat(logo.height) / CGFloat(logo.width)
    let rect = CGRect(x: (CGFloat(canvas) - logoWidth) / 2, y: 196, width: logoWidth, height: height)
    ctx.saveGState()
    ctx.interpolationQuality = .high
    ctx.beginTransparencyLayer(in: rect, auxiliaryInfo: nil)
    ctx.draw(logo, in: rect)
    ctx.setBlendMode(.sourceIn)
    ctx.setFillColor(Palette.white(0.97))
    ctx.fill(CGRect(x: rect.minX + rect.width * logoGreenEndsAt, y: rect.minY,
                    width: rect.width * (1 - logoGreenEndsAt), height: rect.height))
    ctx.endTransparencyLayer()
    ctx.restoreGState()
    return true
}

func bitmap(_ pixels: Int, draw: (CGContext) -> Void) -> NSBitmapImageRep {
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: pixels, pixelsHigh: pixels, bitsPerSample: 8,
                               samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB,
                               bytesPerRow: 0, bitsPerPixel: 0)!
    let context = NSGraphicsContext(bitmapImageRep: rep)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = context
    draw(context.cgContext)
    NSGraphicsContext.restoreGraphicsState()
    return rep
}

func png(_ rep: NSBitmapImageRep) -> Data { rep.representation(using: .png, properties: [:])! }

func writeIcns(master: NSBitmapImageRep, to output: URL) throws {
    let iconset = FileManager.default.temporaryDirectory.appending(path: "AppIcon-\(UUID().uuidString).iconset")
    try FileManager.default.createDirectory(at: iconset, withIntermediateDirectories: true)
    defer { try? FileManager.default.removeItem(at: iconset) }
    for points in [16, 32, 128, 256, 512] {
        for scale in [1, 2] {
            let pixels = points * scale
            let rep = bitmap(pixels) { ctx in
                ctx.interpolationQuality = .high
                ctx.draw(master.cgImage!, in: CGRect(x: 0, y: 0, width: pixels, height: pixels))
            }
            let name = scale == 1 ? "icon_\(points)x\(points).png" : "icon_\(points)x\(points)@2x.png"
            try png(rep).write(to: iconset.appending(path: name))
        }
    }
    let iconutil = Process()
    iconutil.executableURL = URL(fileURLWithPath: "/usr/bin/iconutil")
    iconutil.arguments = ["-c", "icns", iconset.path, "-o", output.path]
    try iconutil.run()
    iconutil.waitUntilExit()
    guard iconutil.terminationStatus == 0 else {
        throw CocoaError(.fileWriteUnknown, userInfo: [NSLocalizedDescriptionKey: "iconutil failed (\(iconutil.terminationStatus))"])
    }
}

let arguments = CommandLine.arguments
guard arguments.count >= 2 else {
    FileHandle.standardError.write(Data("usage: swift scripts/make-icon.swift <out.icns> [preview.png]\n".utf8))
    exit(2)
}
let master = bitmap(canvas) { ctx in
    drawTile(ctx)
    drawGauge(ctx)
    drawBolt(ctx)
    if !drawLogo(ctx) {
        FileHandle.standardError.write(Data("make-icon: no \(logoPath), using the text wordmark\n".utf8))
        drawWordmark()
    }
}
do {
    try writeIcns(master: master, to: URL(fileURLWithPath: arguments[1]))
    if arguments.count >= 3 { try png(master).write(to: URL(fileURLWithPath: arguments[2])) }
    print("Wrote \(arguments[1])")
} catch {
    FileHandle.standardError.write(Data("make-icon failed: \(error.localizedDescription)\n".utf8))
    exit(1)
}
