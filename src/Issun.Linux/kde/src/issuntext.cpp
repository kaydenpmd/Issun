#include "issuntext.h"

#include <QJsonDocument>
#include <QLocale>
#include <QRegularExpression>
#include <QUrl>

namespace IssunText
{
namespace
{
QString present(const QJsonValue &value)
{
    return value.toString().trimmed();
}

constexpr int StatusLimit = 95;

bool funnelReachesIssun(const QJsonObject &t)
{
    return t.value(u"funnelOn").toBool() && t.value(u"funnelTargetsPort").toBool();
}

bool clean(const QJsonObject &t)
{
    return funnelReachesIssun(t) && present(t.value(u"detail")).isEmpty();
}

// A past moment as Windows' TimeText.Moment writes one: the time in the locale's short
// form, and on another day the month and day before it, such as September 20, 9:14 PM.
QString moment(const QDateTime &at, const QDateTime &now)
{
    const QLocale locale;
    const QString time = locale.toString(at.time(), QLocale::ShortFormat);
    return at.date() == now.date() ? time : locale.toString(at.date(), u"MMMM d") + u", " + time;
}
}

QString sentence(const QString &text)
{
    const QString trimmed = text.trimmed();
    if (trimmed.isEmpty() || trimmed.endsWith(u'.') || trimmed.endsWith(u'?') || trimmed.endsWith(u'!'))
        return trimmed;
    const QString lastWord = trimmed.section(u' ', -1);
    if (lastWord.contains(u':') || lastWord.contains(u'/'))
        return trimmed;
    return trimmed + u'.';
}

QString linked(const QString &text)
{
    static const QRegularExpression link(QStringLiteral(R"((https?://[^\s<>()]+[^\s<>().,;:!?]|(?:login\.)?tailscale\.com/[^\s<>()]*[^\s<>().,;:!?]))"));
    const auto escaped = [](const QString &plain) {
        return plain.toHtmlEscaped().replace(u'\n', QStringLiteral("<br>"));
    };
    QString rich;
    qsizetype last = 0;
    for (auto it = link.globalMatch(text); it.hasNext();) {
        const auto match = it.next();
        rich += escaped(text.mid(last, match.capturedStart() - last));
        const QString shown = match.captured();
        const QString target = shown.startsWith(u"http") ? shown : QStringLiteral("https://") + shown;
        rich += QStringLiteral("<a href=\"%1\">%2</a>").arg(target.toHtmlEscaped(), shown.toHtmlEscaped());
        last = match.capturedEnd();
    }
    // Kirigami's InlineMessage guesses the format from the text's first tag, so the
    // span makes every message rich text, with or without a link.
    return QStringLiteral("<span>%1</span>").arg(rich + escaped(text.mid(last)));
}

std::optional<Problem> discordProblem(const QJsonObject &discord, const std::optional<Problem> &showing)
{
    const QString state = discord.value(u"state").toString();
    if (state == u"connected")
        return std::nullopt;
    if (state == u"connecting")
        return showing;
    const QString detail = present(discord.value(u"detail"));
    if (detail.isEmpty())
        return std::nullopt;
    return Problem{sentence(detail), QStringLiteral("warning"), {}};
}

std::optional<Problem> receiverProblem(const QJsonObject &server, const QString &settingsFile)
{
    if (server.value(u"listening").toBool())
        return std::nullopt;
    QString error = present(server.value(u"error"));
    if (error.isEmpty())
        return std::nullopt;
    error = sentence(error);
    if (server.value(u"portUnavailable").toBool() && !settingsFile.isEmpty())
        error += QStringLiteral(" To use another port, quit Issun, change “port” in %1, and open Issun again.").arg(settingsFile);
    return Problem{error, QStringLiteral("error"), {}};
}

QString tailscaleSentence(const QJsonObject &t, int port)
{
    if (t.isEmpty())
        return QStringLiteral("Checking Tailscale…");
    const QString detail = present(t.value(u"detail"));
    if (!detail.isEmpty())
        return sentence(detail);
    if (funnelReachesIssun(t))
        return QStringLiteral("Funnel is on for port %1.").arg(port);
    if (!t.value(u"installed").toBool())
        return QStringLiteral("Tailscale isn’t installed.");
    if (!t.value(u"running").toBool())
        return QStringLiteral("Tailscale isn’t running, or this computer isn’t signed in.");
    if (!t.value(u"funnelOn").toBool())
        return QStringLiteral("Funnel is off, so nothing outside your tailnet can reach this computer.");
    return QStringLiteral("Funnel is on, but not pointed at port %1.").arg(port);
}

bool offerFunnel(const QJsonObject &t)
{
    return !t.isEmpty() && t.value(u"installed").toBool() && t.value(u"running").toBool() && !clean(t);
}

std::optional<Problem> tailscaleProblem(const QJsonObject &t, int port)
{
    if (t.isEmpty() || clean(t))
        return std::nullopt;
    QStringList actions;
    if (offerFunnel(t))
        actions << QStringLiteral("funnel");
    actions << QStringLiteral("check");
    return Problem{tailscaleSentence(t, port), funnelReachesIssun(t) ? QStringLiteral("warning") : QStringLiteral("error"), actions};
}

bool sourceConnected(const QJsonObject &snapshot)
{
    return snapshot.value(u"lastCheckinAt").toDouble() > 0 && !snapshot.value(u"phoneSilent").toBool();
}

QString statusLine(const QJsonObject &snapshot, const QString &receiverProblem, const QDateTime &now)
{
    QString line;
    const QJsonObject server = snapshot.value(u"server").toObject();
    const QJsonObject track = snapshot.value(u"track").toObject();
    const double lastCheckin = snapshot.value(u"lastCheckinAt").toDouble();
    if (!receiverProblem.isEmpty())
        line = receiverProblem;
    else if (snapshot.isEmpty())
        line = QStringLiteral("Starting");
    else if (!track.isEmpty())
        line = QStringLiteral("%1 · %2").arg(track.value(u"title").toString(), track.value(u"artist").toString());
    else if (!server.value(u"listening").toBool())
        line = QStringLiteral("Not listening on port %1").arg(server.value(u"port").toInt());
    else if (lastCheckin <= 0)
        line = QStringLiteral("Waiting for the first push");
    else if (snapshot.value(u"phoneSilent").toBool())
        line = QStringLiteral("Source quiet since %1")
                   .arg(moment(QDateTime::fromSecsSinceEpoch(qint64(lastCheckin)),
                               now.isValid() ? now : QDateTime::currentDateTime()));
    else if (snapshot.value(u"discord").toObject().value(u"state").toString() != u"connected")
        line = QStringLiteral("Discord isn’t connected");
    else
        line = QStringLiteral("Not playing");
    line = line.simplified();
    if (line.size() > StatusLimit)
        line = line.left(StatusLimit - 1).trimmed() + u'…';
    return line;
}

QString coverUrl(const QString &url, const QString &endpointUrl, int port)
{
    if (url.isEmpty() || endpointUrl.isEmpty() || port < 1 || port > 65535)
        return url;
    QString base = endpointUrl;
    if (base.endsWith(QStringLiteral("/now-playing")))
        base.chop(QStringLiteral("/now-playing").size());
    while (base.endsWith(u'/'))
        base.chop(1);
    const QString prefix = base + QStringLiteral("/art/");
    if (!url.startsWith(prefix, Qt::CaseInsensitive))
        return url;
    return QStringLiteral("http://127.0.0.1:%1/art/%2").arg(QString::number(port), url.mid(prefix.size()));
}

std::optional<QString> address(const QString &typed)
{
    QString text = typed.trimmed();
    while (text.endsWith(u'/'))
        text.chop(1);
    if (text.isEmpty())
        return QString();
    if (!text.contains(QStringLiteral("://")))
        text.prepend(QStringLiteral("https://"));
    if (text.endsWith(QStringLiteral("/now-playing"), Qt::CaseInsensitive)) {
        text.chop(QStringLiteral("/now-playing").size());
        while (text.endsWith(u'/'))
            text.chop(1);
    }
    static const QRegularExpression space(QStringLiteral("\\s"));
    if (text.contains(space) || text.contains(u'?') || text.contains(u'#'))
        return std::nullopt;
    const QUrl url(text, QUrl::StrictMode);
    if (!url.isValid() || url.scheme().compare(u"https", Qt::CaseInsensitive) != 0 || !url.host().contains(u'.'))
        return std::nullopt;
    return text;
}

QString codeEndpoint(const std::optional<QString> &typedAddress, const QString &own)
{
    if (!typedAddress)
        return own;
    if (typedAddress->isEmpty())
        return QString();
    return *typedAddress + QStringLiteral("/now-playing");
}

QString payload(const QString &endpoint, const QString &key)
{
    // QJsonObject sorts its keys, which puts "endpoint" before "key", and Qt writes
    // slashes and other characters as they are, as the other apps do.
    QJsonObject fields{{QStringLiteral("key"), key}};
    if (!endpoint.isEmpty())
        fields.insert(QStringLiteral("endpoint"), endpoint);
    return QString::fromUtf8(QJsonDocument(fields).toJson(QJsonDocument::Compact));
}
}
