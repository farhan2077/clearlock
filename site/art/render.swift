// Renders the site's 3D art: a small path tracer on the GPU (Metal, Apple frameworks only).
// Usage: swift site/art/render.swift [scene ...] [--draft] [--out folder]
// The shapes live in scenes.metal. Finished files go to site/src/assets/art as WebP (needs cwebp).
import CoreGraphics
import Foundation
import ImageIO
import Metal

struct Uniforms {
    var size: SIMD2<Int32>
    var scene: Int32
    var sample: Int32
    var fov: Float
    var pitch: Float
    var yaw: Float
    var center: SIMD4<Float>
    var pose: SIMD4<Float>
}

struct Scene {
    let id: Int32
    let name: String
    let width: Int, height: Int
    var poses: [SIMD4<Float>] = [[0, 0, 0, 0]]
    let center: SIMD4<Float>  // point the camera looks at; w is the distance
    let fov: Float            // half the visible height at that distance
    let pitch: Float, yaw: Float
}

/// A touch, from resting (frame 0) through the wind-up (6) to contact (12), then the eyes shut (13), then a
/// character's own extras, then three pictures of the reaction to being blocked.
/// src/components/Stage.astro and src/scripts/interruptions.ts count on this order.
let touch: [SIMD4<Float>] = (0...12).map { [Float($0) / 12, 0, 0, 0] }
let acting = touch + [[0, 1, 0, 0]]
let reaction: [SIMD4<Float>] = [[0, 0, 0, 0.3], [0, 0, 0, 0.75], [0, 0, 0, 1]]

let scenes = [
    Scene(id: 0, name: "laptop", width: 2136, height: 1920, center: [0, -0.5, 0, 22], fov: 1.6, pitch: 0, yaw: 0),
    // The tail to each side
    Scene(id: 1, name: "cat", width: 760, height: 720, poses: acting + [[0, 0, -1, 0], [0, 0, 1, 0]] + reaction, center: [0.1, -1.25, 0, 16], fov: 2.75, pitch: 0.16, yaw: -0.22),
    Scene(id: 2, name: "dog", width: 760, height: 720, poses: acting + [[0, 0, -1, 0], [0, 0, 1, 0]] + reaction, center: [0.1, -1.3, 0, 16], fov: 2.75, pitch: 0.12, yaw: 0.3),
    Scene(id: 3, name: "toddler", width: 860, height: 720, poses: acting + reaction, center: [0.55, -0.75, 0, 16], fov: 2.45, pitch: 0.08, yaw: 0.42),
    // A look to each side
    Scene(id: 4, name: "friend", width: 720, height: 560, poses: acting + [[0, 0, -1, 0], [0, 0, 1, 0]], center: [0, 0.1, 0, 16], fov: 1.75, pitch: -0.05, yaw: 0),
    Scene(id: 5, name: "friend-hands", width: 720, height: 560, poses: touch, center: [0, 0.1, 0, 16], fov: 1.75, pitch: -0.05, yaw: 0),
    Scene(id: 6, name: "coworker", width: 960, height: 920, poses: acting + reaction, center: [-1.05, -1.57, 0, 16], fov: 3.27, pitch: 0.06, yaw: -0.4),
    // Four wing positions, from raised to lowered. A strip can't be wider than 16,383 pixels, WebP's limit
    Scene(id: 7, name: "parrot", width: 760, height: 720, poses: acting + [[0, 0, 1, 1], [0, 0, 0.33, 1], [0, 0, -0.33, 1], [0, 0, -1, 1], [0, 0, 0.3, 0], [0, 0, 0.75, 0], [0, 0, 1, 0]], center: [0, -0.95, 0, 16], fov: 2.45, pitch: 0.0, yaw: 0.45),
    Scene(id: 8, name: "racer", width: 900, height: 600, center: [0, 0.1, 0, 16], fov: 1.75, pitch: 0.1, yaw: 0.5),
]

var args = Array(CommandLine.arguments.dropFirst())
let draft = args.contains("--draft")
args.removeAll { $0 == "--draft" }
let here = URL(fileURLWithPath: #filePath).deletingLastPathComponent()
var out = here.deletingLastPathComponent().appending(path: "src/assets/art")
if let i = args.firstIndex(of: "--out") {
    out = URL(fileURLWithPath: args[i + 1])
    args.removeSubrange(i...(i + 1))
}
try FileManager.default.createDirectory(at: out, withIntermediateDirectories: true)

let device = MTLCreateSystemDefaultDevice()!
let library = try device.makeLibrary(source: String(contentsOf: here.appending(path: "scenes.metal"), encoding: .utf8), options: nil)
let pipeline = try device.makeComputePipelineState(function: library.makeFunction(name: "trace")!)
let queue = device.makeCommandQueue()!

func render(_ scene: Scene, pose: SIMD4<Float>, width: Int, height: Int, samples: Int) -> [Float] {
    let buffer = device.makeBuffer(length: width * height * 16, options: .storageModeShared)!
    memset(buffer.contents(), 0, buffer.length)
    for sample in 0..<samples {
        var u = Uniforms(size: [Int32(width), Int32(height)], scene: scene.id, sample: Int32(sample),
                         fov: scene.fov, pitch: scene.pitch, yaw: scene.yaw, center: scene.center, pose: pose)
        let commands = queue.makeCommandBuffer()!
        let encoder = commands.makeComputeCommandEncoder()!
        encoder.setComputePipelineState(pipeline)
        encoder.setBuffer(buffer, offset: 0, index: 0)
        encoder.setBytes(&u, length: MemoryLayout<Uniforms>.stride, index: 1)
        encoder.dispatchThreads(MTLSize(width: width, height: height, depth: 1),
                                threadsPerThreadgroup: MTLSize(width: 8, height: 8, depth: 1))
        encoder.endEncoding()
        commands.commit()
        commands.waitUntilCompleted()
        if let error = commands.error { fatalError("\(scene.name): \(error)") }
    }
    let values = buffer.contents().bindMemory(to: Float.self, capacity: width * height * 4)
    return Array(UnsafeBufferPointer(start: values, count: width * height * 4))
}

/// Soft shoulder for highlights, then sRGB.
func tone(_ x: Float) -> Float {
    let v = max(0, x)
    let c = v < 0.7 ? v : 0.7 + 0.3 * (1 - exp(-(v - 0.7) / 0.3))
    return c <= 0.0031308 ? 12.92 * c : 1.055 * pow(c, 1 / 2.4) - 0.055
}

for scene in scenes where args.isEmpty || args.contains(scene.name) {
    let start = Date()
    let scale = draft ? 0.5 : 1.0
    let width = Int(Double(scene.width) * scale), height = Int(Double(scene.height) * scale)
    let poses = scene.poses
    let frames = poses.count
    let samples = draft ? 24 : frames > 1 ? 128 : 320  // a strip is shown at half size or less, which hides the rest of the noise
    var pixels = [UInt8](repeating: 0, count: width * frames * height * 4)
    for frame in 0..<frames {
        let sum = render(scene, pose: poses[frame], width: width, height: height, samples: samples)
        for y in 0..<height {
            for x in 0..<width {
                let i = (y * width + x) * 4, o = (y * width * frames + frame * width + x) * 4
                let alpha = sum[i + 3] / Float(samples)
                for c in 0..<3 where sum[i + 3] > 0 {
                    pixels[o + c] = UInt8(min(255, tone(sum[i + c] / sum[i + 3]) * alpha * 255 + 0.5))
                }
                pixels[o + 3] = UInt8(min(255, alpha * 255 + 0.5))
            }
        }
    }
    let context = CGContext(data: &pixels, width: width * frames, height: height, bitsPerComponent: 8,
                            bytesPerRow: width * frames * 4, space: CGColorSpace(name: CGColorSpace.sRGB)!,
                            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue)!
    let png = draft ? out.appending(path: "\(scene.name).png")
                    : FileManager.default.temporaryDirectory.appending(path: "clearlock-\(scene.name).png")
    let destination = CGImageDestinationCreateWithURL(png as CFURL, "public.png" as CFString, 1, nil)!
    CGImageDestinationAddImage(destination, context.makeImage()!, nil)
    guard CGImageDestinationFinalize(destination) else { fatalError("Couldn't write \(png.path)") }
    if !draft {
        let webp = Process()
        webp.executableURL = URL(fileURLWithPath: "/usr/bin/env")
        webp.arguments = ["cwebp", "-quiet", "-q", "84", "-alpha_q", "92", "-m", "6", png.path, "-o", out.appending(path: "\(scene.name).webp").path]
        try webp.run()
        webp.waitUntilExit()
        guard webp.terminationStatus == 0 else { fatalError("cwebp failed for \(scene.name)") }
        try? FileManager.default.removeItem(at: png)
    }
    print("\(scene.name): \(width)x\(height), \(frames) frame(s), \(String(format: "%.1f", Date().timeIntervalSince(start))) s")
}
