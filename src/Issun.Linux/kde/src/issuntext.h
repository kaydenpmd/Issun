// The KDE window's words, worked out from what the receiver reports, with the rules
// of the Mac app's StatusText.swift and PairingCode.swift and the GNOME window's
// text.py. KDE's inline messages hold whole sentences, as Windows' InfoBars do, so
// a problem is the receiver's own sentence with the buttons that can fix it.
#pragma once

#include <QDateTime>
#include <QJsonObject>
#include <QString>
#include <QStringList>

#include <optional>

namespace IssunText
{
struct Problem {
    QString text;
    // "error" or "warning", for the inline message's look.
    QString type;
    // "funnel" turns Funnel on, "check" asks Tailscale again.
    QStringList actions;
    bool operator==(const Problem &) const = default;
};

// The text with a period at its end, for an inline message, unless its last word
// holds a colon or a slash, as a command or an address does, which people copy.
QString sentence(const QString &text);

// The text as rich text, with each web address in it a link, as Windows'
// LinkTextBlock and the GNOME window's dialogs make them, and each line break kept.
QString linked(const QString &text);

// Why Discord isn't connected. None while it is, and before Issun's first try.
// While Issun tries again, the problem on show stays, as on the Mac.
std::optional<Problem> discordProblem(const QJsonObject &discord, const std::optional<Problem> &showing);

// Why the receiver isn't listening, and how to change the port when the port is why.
std::optional<Problem> receiverProblem(const QJsonObject &server, const QString &settingsFile);

// Tailscale's state as a sentence. An empty object means Issun hasn't asked yet.
QString tailscaleSentence(const QJsonObject &tailscale, int port);
// Whether to offer Turn On Funnel: whenever Funnel isn't cleanly reaching Issun,
// once Tailscale is installed and signed in.
bool offerFunnel(const QJsonObject &tailscale);
// What Tailscale still needs, as Windows shows it: a warning while Funnel reaches
// Issun, and an error otherwise (StatusText.TailscaleProblemIsWarning).
std::optional<Problem> tailscaleProblem(const QJsonObject &tailscale, int port);

// Whether a source is checking in, for the Status row.
bool sourceConnected(const QJsonObject &snapshot);

// One line for the Background portal's status and the tray icon's tooltip: what's
// playing, otherwise the thing most worth knowing, in the order and words of Windows'
// tray tooltip (TrayText.cs). The portal asks for fewer than 96 characters.
// An empty snapshot means the receiver hasn't sent one yet. A quiet source's time is
// written beside now, which is the clock's time unless a test gives one.
QString statusLine(const QJsonObject &snapshot, const QString &receiverProblem, const QDateTime &now = QDateTime());

// Where the window fetches a cover, by Windows' CoverUrl.ForWindow and the GNOME
// window's covers.for_window: Issun's own covers from 127.0.0.1, because the public
// address goes out through Tailscale Funnel and back, and fails whenever Funnel is
// down. Every other address stays as it is.
QString coverUrl(const QString &url, const QString &endpointUrl, int port);

// What a typed endpoint means as an address, by Windows' NormaliseAddress: an
// empty string for a blank field, and none when it can't be one.
std::optional<QString> address(const QString &typed);
// The endpoint the QR code holds: the field's as an address, none for a blank
// field, and Issun's own while the field can't be an address.
QString codeEndpoint(const std::optional<QString> &typedAddress, const QString &own);
// The QR code's text: plain JSON with the endpoint and the key, as on Windows and
// the Mac. It isn't a link, so it names no app.
QString payload(const QString &endpoint, const QString &key);
}
