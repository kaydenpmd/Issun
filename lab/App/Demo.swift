import AppKit
import CoreImage
import CoreImage.CIFilterBuiltins

/// What the mockup shows: Issun's own demo (DemoHost.cs on main), one moment of
/// it, with "PC" made "Mac" and real songs from Apple's catalog in place of its
/// made-up ones.
enum Demo {
    /// `--expand` opens Diagnostics and Log, for the pictures of what they hold.
    static let expandAll = ProcessInfo.processInfo.arguments.contains("--expand")

    // Apple Music's catalog ID 6844090814, a song with no explicit version, one
    // of two the owner offered on Dec 16, 2026. Its title is six cuneiform signs.
    static let title = "𒅐𒅨𒆙𒈙𒎑𒑧"
    static let artist = "Hylen, Hatsune Miku & Aoide"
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
        2026-12-16T21:14:01  [demo] Issun for Mac mockup, running on demo data: nothing is received, and nothing is sent to Discord
        2026-12-16T21:14:01  [http] listening on 127.0.0.1:8787
        2026-12-16T21:14:02  [rpc] connected to Discord
        2026-12-16T21:14:02  [demo] phone checked in: playing Levitating
        2026-12-16T21:14:02  [rpc] Levitating
        2026-12-16T21:14:28  [demo] phone checked in: playing Anti-Hero
        2026-12-16T21:14:28  [rpc] Anti-Hero
        2026-12-16T21:14:54  [demo] phone checked in: not playing
        2026-12-16T21:14:54  [rpc] cleared
        2026-12-16T21:15:04  [demo] phone checked in: playing 𒅐𒅨𒆙𒈙𒎑𒑧
        2026-12-16T21:15:04  [rpc] 𒅐𒅨𒆙𒈙𒎑𒑧
        2026-12-16T21:15:09  [demo] phone checked in: playing 𒅐𒅨𒆙𒈙𒎑𒑧
        """

    /// The song's cover from Apple's catalog, downloaded when the app starts, so this
    /// public repository holds no album art. 240 pixels, the size of Issun's demo covers.
    static let cover: NSImage = {
        let url = URL(string: "https://is1-ssl.mzstatic.com/image/thumb/Music211/v4/24/fe/fc/24fefcc0-cb07-fca8-db95-7cf9a306e5b7/711641502036.jpg/240x240bb.jpg")!
        guard let image = NSImage(contentsOf: url) else {
            NSLog("[mockup] couldn't download the cover from %@", url.absoluteString)
            return NSImage()
        }
        NSLog("[mockup] downloaded the cover, %.0f by %.0f", image.size.width, image.size.height)
        return image
    }()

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
