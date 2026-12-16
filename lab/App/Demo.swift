import AppKit
import CoreImage
import CoreImage.CIFilterBuiltins

/// What the mockup shows, all made up: Issun's own demo (DemoHost.cs on main),
/// one moment of it, with "PC" made "Mac".
enum Demo {
    /// `--expand` opens Diagnostics and Log, for the pictures of what they hold.
    static let expandAll = ProcessInfo.processInfo.arguments.contains("--expand")

    static let title = "Brush Gods"
    static let artist = "The Celestial Envoys"
    static let host = "issun-mac.example-tailnet.ts.net"
    static let endpoint = "https://\(host)/now-playing"
    static let key = "not-a-real-key-just-for-a-mockup"

    static let diag = "engine=yes want=yes route=BluetoothA2DPOutput resumes=1 fails=0 heals=0 cfg=0 routechg=1 int=0/0 mem=19MB avail=2071MB availmin=2068MB memwarn=0 state=background lpm=no thermal=fair appup=3574s devup=31067s pushfail=0/0"

    static let uptime = """
        relay starts            : 14
        silences detected live  : 9
        gaps including downtime : 3

        phone-only gaps, by app build
          1.0 (45)
            count    : 1
            longest  : 00:02:37
            median   : 00:02:37
            total    : 00:02:37
          1.0 (80)
            count    : 2
            longest  : 00:01:46
            median   : 00:01:46
            total    : 00:03:12

        (Demo figures.)
        """

    static let log = """
        2026-12-16T21:14:01  [demo] Issun for Mac mockup, running on made-up data: nothing is received, and nothing is sent to Discord
        2026-12-16T21:14:01  [http] listening on 127.0.0.1:8787
        2026-12-16T21:14:02  [rpc] connected to Discord
        2026-12-16T21:14:02  [demo] phone checked in: playing Paper Lanterns
        2026-12-16T21:14:02  [rpc] Paper Lanterns
        2026-12-16T21:14:28  [demo] phone checked in: playing i
        2026-12-16T21:14:28  [rpc] i
        2026-12-16T21:14:54  [demo] phone checked in: not playing
        2026-12-16T21:14:54  [rpc] cleared
        2026-12-16T21:15:04  [demo] phone checked in: playing Brush Gods
        2026-12-16T21:15:04  [rpc] Brush Gods
        2026-12-16T21:15:09  [demo] phone checked in: playing Brush Gods
        """

    /// DemoHost's third track's cover, the same pixels as on Windows.
    static let cover = DemoCover.make(top: (232, 220, 236), bottom: (120, 92, 140), disc: (250, 214, 120), seed: 3)

    static let qrCode = qr(#"{"endpoint":"\#(endpoint)","key":"\#(key)"}"#)

    private static func qr(_ text: String) -> NSImage {
        let filter = CIFilter.qrCodeGenerator()
        filter.message = Data(text.utf8)
        filter.correctionLevel = "M"
        guard let output = filter.outputImage,
              let image = CIContext().createCGImage(output, from: output.extent) else { return NSImage() }
        return NSImage(cgImage: image, size: output.extent.size)
    }
}

/// DemoCovers.cs, ported: an ink sun on tinted paper, 240 pixels square.
enum DemoCover {
    private static let size = 240

    static func make(top: (Double, Double, Double), bottom: (Double, Double, Double),
                     disc: (Double, Double, Double), seed: Int) -> NSImage {
        var rng = DotNetRandom(seed: seed)
        let n = Double(size)
        let cx = n * (0.35 + rng.nextDouble() * 0.3)
        let cy = n * (0.3 + rng.nextDouble() * 0.2)
        let radius = n * (0.16 + rng.nextDouble() * 0.08)
        let bars = (0..<3).map { _ in (y: n * (0.62 + rng.nextDouble() * 0.3), h: 3 + rng.nextDouble() * 6) }

        var pixels = [UInt8](repeating: 255, count: size * size * 4)
        for y in 0..<size {
            let t = Double(y) / (n - 1)
            for x in 0..<size {
                var r = top.0 + (bottom.0 - top.0) * t
                var g = top.1 + (bottom.1 - top.1) * t
                var b = top.2 + (bottom.2 - top.2) * t

                // Soft-edged disc.
                let dx = Double(x) - cx, dy = Double(y) - cy
                let cover = clamp(radius + 0.75 - (dx * dx + dy * dy).squareRoot())
                r += (disc.0 - r) * cover; g += (disc.1 - g) * cover; b += (disc.2 - b) * cover

                // Horizontal brush bars that thin out toward the right.
                for bar in bars {
                    let h = bar.h * (1 - Double(x) / n * 0.8)
                    let ink = clamp(h / 2 + 0.5 - abs(Double(y) - bar.y)) * 0.85
                    r += (24 - r) * ink; g += (20 - g) * ink; b += (18 - b) * ink
                }

                // Paper grain.
                let grain = (rng.nextDouble() - 0.5) * 10
                let i = (y * size + x) * 4
                pixels[i] = UInt8(clamp(r + grain, 255))
                pixels[i + 1] = UInt8(clamp(g + grain, 255))
                pixels[i + 2] = UInt8(clamp(b + grain, 255))
            }
        }

        guard let provider = CGDataProvider(data: Data(pixels) as CFData),
              let space = CGColorSpace(name: CGColorSpace.sRGB),
              let image = CGImage(width: size, height: size, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: size * 4,
                                  space: space, bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.noneSkipLast.rawValue),
                                  provider: provider, decode: nil, shouldInterpolate: true, intent: .defaultIntent)
        else { return NSImage() }
        return NSImage(cgImage: image, size: NSSize(width: size, height: size))
    }

    private static func clamp(_ value: Double, _ top: Double = 1) -> Double { min(max(value, 0), top) }
}

/// .NET's `new Random(seed)`, the subtractive generator it keeps for seeded use,
/// so the cover comes out as DemoCovers.cs draws it on Windows.
struct DotNetRandom {
    private var seeds = [Int](repeating: 0, count: 56)
    private var next = 0
    private var nextP = 21
    private static let big = Int(Int32.max)

    init(seed: Int) {
        var mj = 161_803_398 - abs(seed)
        seeds[55] = mj
        var mk = 1
        for i in 1..<55 {
            let ii = (21 * i) % 55
            seeds[ii] = mk
            mk = mj - mk
            if mk < 0 { mk += Self.big }
            mj = seeds[ii]
        }
        for _ in 1..<5 {
            for i in 1..<56 {
                seeds[i] -= seeds[1 + (i + 30) % 55]
                if seeds[i] < 0 { seeds[i] += Self.big }
            }
        }
    }

    mutating func nextDouble() -> Double {
        next = next + 1 >= 56 ? 1 : next + 1
        nextP = nextP + 1 >= 56 ? 1 : nextP + 1
        var value = seeds[next] - seeds[nextP]
        if value == Self.big { value -= 1 }
        if value < 0 { value += Self.big }
        seeds[next] = value
        return Double(value) * (1.0 / Double(Self.big))
    }
}
