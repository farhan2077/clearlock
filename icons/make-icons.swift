#!/usr/bin/env swift
// Makes every icon file from the SVGs in this folder. Run it after changing one of them:
//   swift icons/make-icons.swift
//
// Writes png/, windows/clearlock.ico and favicon.svg here, and the Mac app's icon in
// macos/Clearlock/Resources/Assets.xcassets/AppIcon.appiconset.
import AppKit

let icons = URL(fileURLWithPath: CommandLine.arguments[0]).standardizedFileURL.deletingLastPathComponent()
let repo = icons.deletingLastPathComponent()
let appIcon = repo.appendingPathComponent("macos/Clearlock/Resources/Assets.xcassets/AppIcon.appiconset")

/// An SVG's text. `filled` crops it to the tile, without the margin macOS icons have
/// around it, as Windows and browsers expect.
func svg(_ name: String, filled: Bool) throws -> String {
    let text = try String(contentsOf: icons.appendingPathComponent(name), encoding: .utf8)
    guard filled else { return text }
    let margin = "viewBox=\"0 0 1024 1024\""
    guard text.contains(margin) else { fatalError("icons/\(name) has another viewBox than 0 0 1024 1024") }
    return text.replacingOccurrences(of: margin, with: "viewBox=\"100 100 824 824\"")
}

/// The icon as a PNG, from the drawing made for that size.
func png(_ px: Int, filled: Bool = false) throws -> Data {
    let name = px < 20 ? "clearlock-16.svg" : px < 48 ? "clearlock-32.svg" : "clearlock.svg"
    guard let drawing = NSImage(data: Data(try svg(name, filled: filled).utf8)), drawing.isValid else {
        fatalError("Can't draw icons/\(name)")
    }
    let context = CGContext(data: nil, width: px, height: px, bitsPerComponent: 8, bytesPerRow: 0,
                            space: CGColorSpace(name: CGColorSpace.sRGB)!,
                            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    NSGraphicsContext.saveGraphicsState()
    NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: false)
    drawing.draw(in: NSRect(x: 0, y: 0, width: px, height: px))
    NSGraphicsContext.restoreGraphicsState()
    return NSBitmapImageRep(cgImage: context.makeImage()!).representation(using: .png, properties: [:])!
}

/// A Windows .ico holding one PNG per size (Windows Vista and later read these).
func ico(_ sizes: [Int]) throws -> Data {
    func bytes<T: FixedWidthInteger>(_ value: T) -> Data { withUnsafeBytes(of: value.littleEndian) { Data($0) } }
    let images = try sizes.map { try png($0, filled: true) }
    var header = bytes(UInt16(0)) + bytes(UInt16(1)) + bytes(UInt16(sizes.count))
    var offset = 6 + 16 * sizes.count
    for (size, image) in zip(sizes, images) {
        let side = UInt8(size == 256 ? 0 : size) // 0 means 256
        header += Data([side, side, 0, 0]) + bytes(UInt16(1)) + bytes(UInt16(32))
        header += bytes(UInt32(image.count)) + bytes(UInt32(offset))
        offset += image.count
    }
    return images.reduce(header, +)
}

func write(_ data: Data, _ url: URL) throws {
    try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
    try data.write(to: url)
    print("Wrote \(url.path.dropFirst(repo.path.count + 1))")
}

// Plain PNGs, to use anywhere.
for px in [16, 32, 64, 128, 256, 512, 1024] {
    try write(png(px), icons.appendingPathComponent("png/clearlock-\(px).png"))
}

// Windows app.
try write(ico([16, 20, 24, 32, 40, 48, 64, 128, 256]), icons.appendingPathComponent("windows/clearlock.ico"))

// Website: the small drawing without the margin.
let favicon = try svg("clearlock-32.svg", filled: true)
    .replacingOccurrences(of: "<!--.*-->", with: "<!-- Website icon, made from clearlock-32.svg by make-icons.swift. -->",
                          options: .regularExpression)
try write(Data(favicon.utf8), icons.appendingPathComponent("favicon.svg"))

// Mac app.
var images: [[String: String]] = []
for points in [16, 32, 128, 256, 512] {
    for scale in [1, 2] {
        let name = "icon_\(points)x\(points)\(scale == 2 ? "@2x" : "").png"
        try write(png(points * scale), appIcon.appendingPathComponent(name))
        images.append(["idiom": "mac", "size": "\(points)x\(points)", "scale": "\(scale)x", "filename": name])
    }
}
let contents: [String: Any] = ["images": images, "info": ["author": "xcode", "version": 1]]
try write(JSONSerialization.data(withJSONObject: contents, options: [.prettyPrinted, .sortedKeys]),
          appIcon.appendingPathComponent("Contents.json"))
