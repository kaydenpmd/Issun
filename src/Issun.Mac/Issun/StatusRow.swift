import SwiftUI

/// Whether a source is checking in. Once Issun knows what is connected, the row opens
/// into a list of that, as the row in Ammy does (the owner, Jan 1, 2027: "a drop-down
/// list of endpoints that's expanded by default", "same approach in issun since i'll
/// want to connect that to multiple").
struct StatusRow: View {
    let receiver: Receiver
    /// As in SourceRows, which has this row.
    let grouped: Bool

    /// Whether the list is open, once someone has opened or closed it.
    @AppStorage("sourcesExpanded") private var choice: Bool?

    /// Until then a list this long starts closed, as in Ammy.
    private static let long = 4

    private var isExpanded: Binding<Bool> {
        Binding {
            choice ?? ((receiver.snapshot?.sources.count ?? 0) < Self.long)
        } set: { isExpanded in
            choice = isExpanded
            receiver.log("[ui] the list under Status \(isExpanded ? "opened" : "closed", privacy: .public)")
        }
    }

    var body: some View {
        let words = receiver.snapshot.flatMap(StatusText.source)
        if let words, let sources = receiver.snapshot?.sources, !sources.isEmpty {
            if grouped {
                DisclosureGroup(isExpanded: isExpanded) {
                    names(sources)
                } label: {
                    // The triangle's name for VoiceOver, which is empty otherwise.
                    LabeledContent("Status", value: words)
                        .accessibilityElement()
                        .accessibilityLabel("Status, \(words)")
                }
            } else {
                // In the settings window's columns, the triangle is beside the words
                // and the names are under them.
                LabeledContent("Status:") {
                    DisclosureGroup(words, isExpanded: isExpanded) {
                        names(sources)
                    }
                }
            }
        } else {
            LabeledContent(grouped ? "Status" : "Status:") {
                // Until a source checks in, Windows shows a progress ring and the
                // owner's "Waiting...", then "Connected" (Nov 12, 2026), with no
                // mark since Dec 17, 2026 (the owner: "remove the checkmark from
                // the "status" card").
                if let words {
                    Text(words)
                } else {
                    HStack {
                        ProgressView().controlSize(.small)
                        Text("Waiting…")
                    }
                }
            }
        }
    }

    // By its place, because two iPhones both call themselves "iPhone".
    private func names(_ sources: [String]) -> some View {
        VStack(alignment: .leading) {
            ForEach(sources.indices, id: \.self) { Text(sources[$0]) }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }
}
