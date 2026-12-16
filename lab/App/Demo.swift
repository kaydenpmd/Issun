import AppKit
import CoreImage
import CoreImage.CIFilterBuiltins

/// What the mockup shows: Issun's own demo (DemoHost.cs on main), one moment of
/// it, with "PC" made "Mac" and a real song from Apple's catalog in place of its
/// made-up one.
enum Demo {
    // Apple Music's catalog ID 6844090814, a song with no explicit version, one
    // of two the owner offered on Dec 16, 2026. Its title is six cuneiform signs.
    static let title = "𒅐𒅨𒆙𒈙𒎑𒑧"
    static let artist = "Hylen, Hatsune Miku & Aoide"
    static let endpoint = "https://issun-mac.example-tailnet.ts.net/now-playing"
    static let key = "not-a-real-key-just-for-a-mockup"
    // A string, because SwiftUI formats an interpolated number as 8,787.
    static let port = "8787"
    static let discordUser = "demo-user"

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

    static let qrCode = qr(pairing, inverted: false)
    static let qrCodeDark = qr(pairing, inverted: true)

    private static let pairing = #"{"endpoint":"\#(endpoint)","key":"\#(key)"}"#

    /// Black modules on white, or white on black when inverted.
    private static func qr(_ text: String, inverted: Bool) -> NSImage {
        let filter = CIFilter.qrCodeGenerator()
        filter.message = Data(text.utf8)
        // The message is fixed and short, so the filter can't fail on it.
        var output = filter.outputImage!
        // Core Image leaves one module of quiet zone round the code, measured
        // in run 49895172674's pictures. Windows Issun has the standard four
        // (PairingCode.cs), so three more modules of white go round it here,
        // before the dark code is inverted.
        let paper = CIImage(color: .white).cropped(to: output.extent.insetBy(dx: -3, dy: -3))
        output = output.composited(over: paper)
        if inverted {
            let invert = CIFilter.colorInvert()
            invert.inputImage = output
            output = invert.outputImage!
        }
        let image = CIContext().createCGImage(output, from: output.extent)!
        return NSImage(cgImage: image, size: output.extent.size)
    }
}
