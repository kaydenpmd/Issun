import AppKit
import CoreImage
import CoreImage.CIFilterBuiltins

/// The QR code that gives a source its endpoint and key in one scan, as Windows'
/// PairingCode.cs draws it. The payload is plain JSON, {"endpoint": "...", "key":
/// "..."}, the two values the Source pane shows under the same names, with the
/// endpoint left out when the field is blank, so the source keeps its own. It isn't
/// a link, so it names no app.
@MainActor
enum PairingCode {
    /// One context for every code, because Core Image's contexts are costly to
    /// make and are meant to be reused.
    private static let context = CIContext()

    static func payload(endpoint: String?, key: String) -> String {
        var fields = ["key": key]
        fields["endpoint"] = endpoint
        // Sorted keys put the endpoint first, as Windows writes it.
        let data = try? JSONSerialization.data(withJSONObject: fields, options: [.sortedKeys, .withoutEscapingSlashes])
        return data.flatMap { String(data: $0, encoding: .utf8) } ?? "{}"
    }

    /// What the typed endpoint means as an address, by Windows' NormaliseAddress:
    /// "" for a blank field, and nil when it can't be one. https:// is assumed when
    /// no scheme is typed, and a pasted endpoint loses its /now-playing, which the
    /// code adds back for the source.
    static func address(_ typed: String) -> String? {
        var text = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        while text.hasSuffix("/") { text.removeLast() }
        if text.isEmpty { return "" }
        if !text.contains("://") { text = "https://" + text }
        if text.lowercased().hasSuffix("/now-playing") {
            text.removeLast("/now-playing".count)
            while text.hasSuffix("/") { text.removeLast() }
        }
        guard let url = URL(string: text), url.scheme?.lowercased() == "https",
              url.host()?.contains(".") == true, url.query() == nil, url.fragment() == nil
        else { return nil }
        return text
    }

    /// Black modules on white, or white on black for dark mode, as Windows draws
    /// it (the owner, Nov 12, 2026), with error correction M, as on Windows.
    static func image(_ payload: String, dark: Bool) -> NSImage? {
        let filter = CIFilter.qrCodeGenerator()
        filter.message = Data(payload.utf8)
        filter.correctionLevel = "M"
        guard var output = filter.outputImage else { return nil }
        // Core Image leaves one module of quiet zone round the code, measured in
        // run 49895172674's pictures. Windows has the standard four, so three
        // more modules of white go round it here, before a dark code is inverted.
        let paper = CIImage(color: .white).cropped(to: output.extent.insetBy(dx: -3, dy: -3))
        output = output.composited(over: paper)
        if dark {
            let invert = CIFilter.colorInvert()
            invert.inputImage = output
            guard let inverted = invert.outputImage else { return nil }
            output = inverted
        }
        guard let image = context.createCGImage(output, from: output.extent) else { return nil }
        return NSImage(cgImage: image, size: output.extent.size)
    }
}
