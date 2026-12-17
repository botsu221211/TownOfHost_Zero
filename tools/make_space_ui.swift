// ルーム設定の宇宙っぽい絵を作る (左メニューのボタン Tab_Small_/Tab_Active_〇〇.png と、背景 SettingSpaceBg.jpg)
// 使い方: swift tools/make_space_ui.swift   (リポジトリの一番上で動かす。Resources に上書きで書き出す)
// クルーの絵は Resources/Icon_〇〇.png をそのまま使う
import AppKit
import CoreGraphics

let res = "Resources/"

struct Rng {
    var s: UInt64
    mutating func next() -> CGFloat {
        s = s &* 6364136223846793005 &+ 1442695040888963407
        return CGFloat((s >> 33) % 100000) / 100000
    }
}

func color(_ hex: UInt32, _ a: CGFloat = 1) -> CGColor {
    CGColor(red: CGFloat((hex >> 16) & 255) / 255, green: CGFloat((hex >> 8) & 255) / 255, blue: CGFloat(hex & 255) / 255, alpha: a)
}

func makeContext(_ w: Int, _ h: Int) -> CGContext {
    CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0,
              space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
}

func save(_ ctx: CGContext, _ name: String, jpeg: Bool = false) {
    let rep = NSBitmapImageRep(cgImage: ctx.makeImage()!)
    let data = jpeg ? rep.representation(using: .jpeg, properties: [.compressionFactor: 0.88])! : rep.representation(using: .png, properties: [:])!
    try! data.write(to: URL(fileURLWithPath: res + name))
    print("書き出し: \(name) (\(data.count / 1024)KB)")
}

func radial(_ ctx: CGContext, _ x: CGFloat, _ y: CGFloat, _ r: CGFloat, _ hex: UInt32, _ a: CGFloat) {
    let g = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [color(hex, a), color(hex, 0)] as CFArray, locations: [0, 1])!
    ctx.drawRadialGradient(g, startCenter: CGPoint(x: x, y: y), startRadius: 0, endCenter: CGPoint(x: x, y: y), endRadius: r, options: [])
}

func stars(_ ctx: CGContext, _ rect: CGRect, _ count: Int, _ seed: UInt64, maxR: CGFloat, glow: Bool, dim: CGFloat = 1) {
    var rng = Rng(s: seed)
    for _ in 0..<count {
        let x = rect.minX + rng.next() * rect.width, y = rect.minY + rng.next() * rect.height
        let big = rng.next() > 0.93
        let r = big ? maxR : 0.4 + rng.next() * maxR * 0.55
        let a = (0.35 + rng.next() * 0.65) * dim
        let tint: UInt32 = rng.next() > 0.8 ? 0xbfd8ff : (rng.next() > 0.85 ? 0xffe8c0 : 0xffffff)
        if big && glow { radial(ctx, x, y, r * 3, 0x9fc4ff, 0.18 * dim) }
        ctx.setFillColor(color(tint, a))
        ctx.fillEllipse(in: CGRect(x: x - r, y: y - r, width: r * 2, height: r * 2))
    }
}

func font(_ size: CGFloat) -> NSFont {
    NSFont(name: "HiraginoSans-W8", size: size) ?? NSFont(name: "HiraginoSans-W7", size: size) ?? NSFont.boldSystemFont(ofSize: size)
}

func drawText(_ ctx: CGContext, _ text: String, x: CGFloat, centerY: CGFloat, size: CGFloat, glowHex: UInt32, maxWidth: CGFloat) {
    var s = size
    var attr: NSAttributedString
    repeat {
        let shadow = NSShadow()
        shadow.shadowColor = NSColor(cgColor: color(glowHex, 0.9))
        shadow.shadowBlurRadius = 10
        shadow.shadowOffset = .zero
        attr = NSAttributedString(string: text, attributes: [.font: font(s), .foregroundColor: NSColor.white, .shadow: shadow, .kern: 1.0])
        s -= 1
    } while attr.size().width > maxWidth && s > 16
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(cgContext: ctx, flipped: false)
    attr.draw(at: NSPoint(x: x, y: centerY - attr.size().height / 2 + 2))
    NSGraphicsContext.restoreGraphicsState()
}

/// クルーの絵が無いボタン (プリセット・ゲーム設定・MODの設定) に描く惑星
func planet(_ ctx: CGContext, cx: CGFloat, cy: CGFloat, r: CGFloat, body: UInt32, shade: UInt32, ring: UInt32) {
    ctx.saveGState()
    // 輪の後ろ半分
    ctx.setStrokeColor(color(ring, 0.9)); ctx.setLineWidth(4)
    ctx.addEllipse(in: CGRect(x: cx - r * 1.75, y: cy - r * 0.45, width: r * 3.5, height: r * 0.9)); ctx.strokePath()
    // 本体
    ctx.addEllipse(in: CGRect(x: cx - r, y: cy - r, width: r * 2, height: r * 2)); ctx.clip()
    let g = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [color(body), color(shade)] as CFArray, locations: [0, 1])!
    ctx.drawRadialGradient(g, startCenter: CGPoint(x: cx - r * 0.4, y: cy + r * 0.4), startRadius: 0, endCenter: CGPoint(x: cx, y: cy), endRadius: r * 1.2, options: [.drawsAfterEndLocation])
    ctx.setFillColor(color(0xffffff, 0.18))
    ctx.fill(CGRect(x: cx - r, y: cy - r * 0.15, width: r * 2, height: r * 0.22))
    ctx.restoreGState()
    // 輪の前半分
    ctx.saveGState()
    ctx.clip(to: CGRect(x: cx - r * 2, y: cy - r, width: r * 4, height: r))
    ctx.setStrokeColor(color(ring)); ctx.setLineWidth(4)
    ctx.addEllipse(in: CGRect(x: cx - r * 1.75, y: cy - r * 0.45, width: r * 3.5, height: r * 0.9)); ctx.strokePath()
    ctx.restoreGState()
}

/******** 左メニューのボタン (560x100) ********/
let tabs: [(key: String, label: String, accent: UInt32, planet: (UInt32, UInt32, UInt32)?)] = [
    ("Preset", "プリセット", 0xb48cff, (0xd9c2ff, 0x5a2fa8, 0xffd27a)),
    ("VanillaGameSettings", "ゲーム設定", 0x6fd8ff, (0x9fe8ff, 0x1d5fa8, 0xe0f4ff)),
    ("ModMainSettings", "MODの設定", 0xffb35c, (0xffd6a0, 0xb0521d, 0xfff0c0)),
    ("ImpostorRoles", "インポスター", 0xff4d5e, nil),
    ("MadmateRoles", "マッドメイト", 0xff8c5a, nil),
    ("CrewmateRoles", "クルーメイト", 0x5ad8ff, nil),
    ("NeutralRoles", "ニュートラル", 0xffb84d, nil),
    ("Addons", "属性", 0x9dff8c, nil),
    ("UnitRoles", "コンビネーション", 0xd29bff, nil),
]

for (i, tab) in tabs.enumerated() {
    for active in [false, true] {
        let w = 560, h = 100
        let ctx = makeContext(w, h)
        let body = CGRect(x: 6, y: 6, width: CGFloat(w) - 12, height: CGFloat(h) - 12)
        let path = CGPath(roundedRect: body, cornerWidth: 24, cornerHeight: 24, transform: nil)
        // 外の光 (選んでいる時だけ)
        if active {
            ctx.saveGState()
            ctx.setShadow(offset: .zero, blur: 10, color: color(tab.accent, 0.9))
            ctx.addPath(path); ctx.setFillColor(color(0x000000, 1)); ctx.fillPath()
            ctx.restoreGState()
        }
        // 本体: 深い宇宙の色
        ctx.saveGState()
        ctx.addPath(path); ctx.clip()
        let top: UInt32 = active ? 0x1c2463 : 0x0c1233, bottom: UInt32 = active ? 0x2d1659 : 0x120a2a
        let g = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [color(top), color(bottom)] as CFArray, locations: [0, 1])!
        ctx.drawLinearGradient(g, start: CGPoint(x: 0, y: CGFloat(h)), end: CGPoint(x: CGFloat(w), y: 0), options: [])
        // 陣営の色の星雲
        radial(ctx, CGFloat(w) - 90, CGFloat(h) / 2, 170, tab.accent, active ? 0.32 : 0.14)
        radial(ctx, 60, 20, 120, 0x3a5bff, active ? 0.16 : 0.08)
        stars(ctx, body, 14, UInt64(i * 7 + 3), maxR: 1.6, glow: false, dim: 0.45)
        // 上のつや
        ctx.setFillColor(color(0xffffff, active ? 0.05 : 0.025))
        ctx.fill(CGRect(x: 0, y: CGFloat(h) / 2 + 6, width: CGFloat(w), height: CGFloat(h) / 2))
        ctx.restoreGState()
        // ふち
        ctx.addPath(path)
        ctx.setStrokeColor(active ? color(tab.accent, 1) : color(0x5a6fb0, 0.8))
        ctx.setLineWidth(active ? 4 : 2)
        ctx.strokePath()
        // 絵
        if let p = tab.planet {
            planet(ctx, cx: 62, cy: CGFloat(h) / 2, r: 22, body: p.0, shade: p.1, ring: p.2)
        } else if let icon = NSImage(contentsOfFile: res + "Icon_\(tab.key).png"),
                  let cg = icon.cgImage(forProposedRect: nil, context: nil, hints: nil) {
            ctx.draw(cg, in: CGRect(x: 18, y: 10, width: 80, height: 80))
        }
        drawText(ctx, tab.label, x: 112, centerY: CGFloat(h) / 2, size: 40, glowHex: active ? tab.accent : 0x3a5bff, maxWidth: CGFloat(w) - 140)
        save(ctx, "Tab_\(active ? "Active" : "Small")_\(tab.key).png")
    }
}

/******** 設定画面の背景 (1600x820 → 160px で 1 マス) ********/
do {
    let w = 1600, h = 820
    let ctx = makeContext(w, h)
    let full = CGRect(x: 0, y: 0, width: w, height: h)
    let path = CGPath(roundedRect: full.insetBy(dx: 4, dy: 4), cornerWidth: 34, cornerHeight: 34, transform: nil)
    ctx.addPath(path); ctx.clip()
    let g = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [color(0x060a1f), color(0x0a0620)] as CFArray, locations: [0, 1])!
    ctx.drawLinearGradient(g, start: CGPoint(x: 0, y: CGFloat(h)), end: CGPoint(x: CGFloat(w), y: 0), options: [])
    // 星雲
    radial(ctx, 1250, 640, 520, 0x5b2bd6, 0.16)
    radial(ctx, 900, 180, 460, 0x1f6fd6, 0.12)
    radial(ctx, 1450, 200, 300, 0xd62b8a, 0.07)
    radial(ctx, 600, 520, 380, 0x2bc4d6, 0.05)
    stars(ctx, full, 160, 11, maxR: 2.0, glow: true, dim: 0.5)
    // 左の列 (メニュー) は少し暗くして、右との境に光る線
    let leftW: CGFloat = 358
    ctx.setFillColor(color(0x02040e, 0.55))
    ctx.fill(CGRect(x: 0, y: 0, width: leftW, height: CGFloat(h)))
    let line = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: [color(0x6fd8ff, 0), color(0x6fd8ff, 0.8), color(0xb48cff, 0.8), color(0xb48cff, 0)] as CFArray, locations: [0, 0.3, 0.7, 1])!
    ctx.saveGState()
    ctx.clip(to: CGRect(x: leftW - 1, y: 0, width: 2, height: CGFloat(h)))
    ctx.drawLinearGradient(line, start: CGPoint(x: 0, y: 0), end: CGPoint(x: 0, y: CGFloat(h)), options: [])
    ctx.restoreGState()
    ctx.resetClip()
    ctx.addPath(path)
    ctx.setStrokeColor(color(0x6f8fe0, 0.7)); ctx.setLineWidth(4); ctx.strokePath()
    save(ctx, "SettingSpaceBg.jpg", jpeg: true)
}

/******** 角の丸い四角 (ボタン・行の背景。白なので色は SpriteRenderer で付ける。ふち 20px で伸ばす) ********/
do {
    let ctx = makeContext(64, 64)
    ctx.addPath(CGPath(roundedRect: CGRect(x: 0, y: 0, width: 64, height: 64), cornerWidth: 18, cornerHeight: 18, transform: nil))
    ctx.setFillColor(color(0xffffff)); ctx.fillPath()
    save(ctx, "UI_Round.png")
}

/******** 左上のロゴ (Zero の本来のロゴをそのままの色で。暗い背景でも読めるように白いふちを付ける) 560x190 ********/
do {
    let w = 560, h = 190
    let ctx = makeContext(w, h)
    let logo = NSImage(contentsOfFile: res + "TownOfHostZero-Logo.png")!.cgImage(forProposedRect: nil, context: nil, hints: nil)!
    let lh: CGFloat = 140, lw = lh * CGFloat(logo.width) / CGFloat(logo.height)
    let rect = CGRect(x: (CGFloat(w) - lw) / 2, y: CGFloat(h) - lh - 4, width: lw, height: lh)
    // 白いふち: ロゴの形を少しずつずらして白で塗る
    let edge = makeContext(w, h)
    for dx in stride(from: -3, through: 3, by: 1) {
        for dy in stride(from: -3, through: 3, by: 1) where dx * dx + dy * dy <= 10 {
            edge.saveGState()
            edge.clip(to: rect.offsetBy(dx: CGFloat(dx), dy: CGFloat(dy)), mask: logo)
            edge.setFillColor(color(0xffffff)); edge.fill(CGRect(x: 0, y: 0, width: w, height: h))
            edge.restoreGState()
        }
    }
    ctx.saveGState()
    ctx.setShadow(offset: .zero, blur: 12, color: color(0x6fc8ff, 0.8))
    ctx.draw(edge.makeImage()!, in: CGRect(x: 0, y: 0, width: w, height: h))
    ctx.restoreGState()
    ctx.draw(logo, in: rect)
    // 下: ROOM SETTINGS (字の間を空けた細めの字・両側に光る線)
    let label = NSAttributedString(string: "ROOM SETTINGS", attributes: [
        .font: NSFont(name: "HiraginoSans-W6", size: 24) ?? NSFont.systemFont(ofSize: 24, weight: .semibold),
        .foregroundColor: NSColor(cgColor: color(0xcfe9ff))!, .kern: 6.0])
    let ls = label.size()
    let ly: CGFloat = 8
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(cgContext: ctx, flipped: false)
    label.draw(at: NSPoint(x: (CGFloat(w) - ls.width) / 2 + 3, y: ly))
    NSGraphicsContext.restoreGraphicsState()
    let lineY = ly + ls.height / 2 - 1
    for (x0, x1, flip) in [(CGFloat(20), (CGFloat(w) - ls.width) / 2 - 14, false), ((CGFloat(w) + ls.width) / 2 + 14, CGFloat(w) - 20, true)] {
        let g = CGGradient(colorsSpace: CGColorSpaceCreateDeviceRGB(), colors: (flip ? [color(0x6fc8ff, 0.9), color(0x6fc8ff, 0)] : [color(0x6fc8ff, 0), color(0x6fc8ff, 0.9)]) as CFArray, locations: [0, 1])!
        ctx.saveGState()
        ctx.clip(to: CGRect(x: x0, y: lineY, width: x1 - x0, height: 2))
        ctx.drawLinearGradient(g, start: CGPoint(x: x0, y: 0), end: CGPoint(x: x1, y: 0), options: [])
        ctx.restoreGState()
    }
    save(ctx, "SettingHeaderLogo.png")
}
