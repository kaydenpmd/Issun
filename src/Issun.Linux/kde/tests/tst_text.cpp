// The KDE window's words (issuntext.cpp), with the same cases as the GNOME window's
// test_text.py where the two windows share a rule.
#include "issuntext.h"

#include <QJsonArray>
#include <QJsonDocument>
#include <QLocale>
#include <QTest>

using namespace Qt::StringLiterals;
using namespace IssunText;

namespace
{
const QString NotRunning = u"Discord isn’t running. Open the Discord desktop app and Issun will connect by itself."_s;

QJsonObject merged(QJsonObject base, const QJsonObject &fields)
{
    for (auto it = fields.begin(); it != fields.end(); ++it)
        base.insert(it.key(), it.value());
    return base;
}

QJsonObject snapshot(const QJsonObject &fields = {})
{
    return merged({{u"track"_s, QJsonValue::Null},
                   {u"artworkUrl"_s, QJsonValue::Null},
                   {u"lastCheckinAt"_s, 0},
                   {u"phoneSilent"_s, false},
                   {u"discord"_s, QJsonObject{{u"state"_s, u"connected"_s}}},
                   {u"server"_s, QJsonObject{{u"listening"_s, true}, {u"port"_s, 48000}}},
                   {u"tailscale"_s, QJsonValue::Null},
                   {u"endpointUrl"_s, QJsonValue::Null}},
                  fields);
}

QJsonObject tailscale(const QJsonObject &fields = {})
{
    return merged({{u"installed"_s, true},
                   {u"running"_s, true},
                   {u"dnsName"_s, u"mypc.example-tailnet.ts.net"_s},
                   {u"funnelOn"_s, true},
                   {u"funnelTargetsPort"_s, true},
                   {u"detail"_s, QJsonValue::Null}},
                  fields);
}
}

class TextTest : public QObject
{
    Q_OBJECT

private Q_SLOTS:
    void sentences()
    {
        QCOMPARE(sentence(u"Lost the connection"_s), u"Lost the connection."_s);
        QCOMPARE(sentence(u" Is it on? "_s), u"Is it on?"_s);
        QCOMPARE(sentence(QString()), QString());
        // A command or an address at the end stays as people copy it.
        const QString command = u"Turn it on from Issun, or run: tailscale funnel --bg --https=443 localhost:8787"_s;
        QCOMPARE(sentence(command), command);
        QCOMPARE(sentence(u"Sign in at https://login.tailscale.com/f/funnel"_s), u"Sign in at https://login.tailscale.com/f/funnel"_s);
    }

    void links()
    {
        QCOMPARE(linked(u"See https://tailscale.com/download."_s),
                 u"<span>See <a href=\"https://tailscale.com/download\">https://tailscale.com/download</a>.</span>"_s);
        QCOMPARE(linked(u"Sign in at login.tailscale.com/admin/machines, then try again."_s),
                 u"<span>Sign in at <a href=\"https://login.tailscale.com/admin/machines\">login.tailscale.com/admin/machines</a>, then try again.</span>"_s);
        // Always rich text, so what the text holds shows as itself.
        QCOMPARE(linked(u"\"a\" & b\nc"_s), u"<span>&quot;a&quot; &amp; b<br>c</span>"_s);
    }

    void discord()
    {
        QVERIFY(!discordProblem({{u"state"_s, u"connected"_s}}, std::nullopt));
        const auto problem = discordProblem({{u"state"_s, u"disconnected"_s}, {u"detail"_s, NotRunning}}, std::nullopt);
        QVERIFY(problem);
        QCOMPARE(problem->text, NotRunning);
        QCOMPARE(problem->type, u"warning"_s);
        // While Issun tries again, the message on show stays.
        QCOMPARE(discordProblem({{u"state"_s, u"connecting"_s}}, problem), problem);
        QVERIFY(!discordProblem({{u"state"_s, u"disconnected"_s}}, std::nullopt));
    }

    void receiver()
    {
        QVERIFY(!receiverProblem({{u"listening"_s, true}}, u"/s.json"_s));
        const QJsonObject server{{u"listening"_s, false},
                                 {u"port"_s, 48000},
                                 {u"error"_s, u"Another program is using port 48000."_s},
                                 {u"portUnavailable"_s, true}};
        const auto problem = receiverProblem(server, u"/home/me/.var/app/io.github.kaydenpmd.Issun/config/issun/settings.json"_s);
        QVERIFY(problem);
        QCOMPARE(problem->type, u"error"_s);
        QCOMPARE(problem->text,
                 u"Another program is using port 48000. To use another port, quit Issun, change “port” in "
                 u"/home/me/.var/app/io.github.kaydenpmd.Issun/config/issun/settings.json, and open Issun again."_s);
    }

    // What setup says about Tailscale, and when it offers Turn On Funnel.
    void tailscaleStates()
    {
        QCOMPARE(tailscaleSentence(QJsonObject(), 48000), u"Checking Tailscale…"_s);
        QVERIFY(!offerFunnel(QJsonObject()));

        QCOMPARE(tailscaleSentence(tailscale(), 48000), u"Funnel is on for port 48000."_s);
        QVERIFY(!offerFunnel(tailscale()));

        const QJsonObject off = tailscale({{u"funnelOn"_s, false}, {u"funnelTargetsPort"_s, false}});
        QCOMPARE(tailscaleSentence(off, 48000), u"Funnel is off, so nothing outside your tailnet can reach this computer."_s);
        QVERIFY(offerFunnel(off));

        const QJsonObject missing = tailscale({{u"installed"_s, false}, {u"running"_s, false}, {u"funnelOn"_s, false}});
        QCOMPARE(tailscaleSentence(missing, 48000), u"Tailscale isn’t installed."_s);
        QVERIFY(!offerFunnel(missing));

        const QJsonObject temporary = tailscale({{u"detail"_s, u"Funnel reaches Issun, but it was started in a terminal without --bg"_s}});
        QCOMPARE(tailscaleSentence(temporary, 48000), u"Funnel reaches Issun, but it was started in a terminal without --bg."_s);
        QVERIFY(offerFunnel(temporary));
    }

    void statusLines()
    {
        const QJsonObject track{{u"title"_s, u"Don't Chart"_s}, {u"artist"_s, u"Cardi B"_s}};
        QCOMPARE(statusLine(snapshot({{u"track"_s, track}}), QString()), u"Don't Chart · Cardi B"_s);
        QCOMPARE(statusLine(QJsonObject(), QString()), u"Starting"_s);
        QCOMPARE(statusLine(QJsonObject(), u"Issun’s receiver stopped."_s), u"Issun’s receiver stopped."_s);
        QCOMPARE(statusLine(snapshot({{u"server"_s, QJsonObject{{u"listening"_s, false}, {u"port"_s, 48000}}}}), QString()),
                 u"Not listening on port 48000"_s);
        QCOMPARE(statusLine(snapshot(), QString()), u"Waiting for the first push"_s);
        QCOMPARE(statusLine(snapshot({{u"lastCheckinAt"_s, 5}, {u"discord"_s, QJsonObject{{u"state"_s, u"disconnected"_s}}}}), QString()),
                 u"Discord isn’t connected"_s);
        QCOMPARE(statusLine(snapshot({{u"lastCheckinAt"_s, 5}}), QString()), u"Not playing"_s);

        // A quiet source, in the locale's short time, and with the month and day on
        // another day, as Windows' tray says it. statusLine makes each run of spaces one
        // plain space, so the narrow one that CLDR puts before AM becomes plain too.
        QLocale::setDefault(QLocale(QLocale::English, QLocale::UnitedStates));
        const QDateTime at(QDate(2026, 12, 23), QTime(10, 45));
        const QJsonObject quiet{{u"lastCheckinAt"_s, double(at.toSecsSinceEpoch())}, {u"phoneSilent"_s, true}};
        QCOMPARE(QLocale().toString(QTime(10, 45), QLocale::ShortFormat).simplified(), u"10:45 AM"_s);
        QCOMPARE(statusLine(snapshot(quiet), QString(), QDateTime(QDate(2026, 12, 23), QTime(21, 14))), u"Source quiet since 10:45 AM"_s);
        QCOMPARE(statusLine(snapshot(quiet), QString(), QDateTime(QDate(2026, 12, 24), QTime(9, 0))),
                 u"Source quiet since December 23, 10:45 AM"_s);

        const QJsonObject longTrack{{u"title"_s, QString(80, u't')}, {u"artist"_s, QString(80, u'a')}};
        const QString line = statusLine(snapshot({{u"track"_s, longTrack}}), QString());
        QVERIFY(line.size() < 96);
        QVERIFY(line.endsWith(u'…'));
    }

    // The same cases as the GNOME window's test_text.py.
    void theStatusRowsWords()
    {
        const auto words = [](const QJsonArray &sources, bool silent) {
            return sourceStatus({{u"lastCheckinAt"_s, 1}, {u"phoneSilent"_s, silent}, {u"sources"_s, sources}});
        };
        QCOMPARE(words({}, true), u"Waiting…"_s);
        QCOMPARE(words({}, false), u"Connected"_s);
        QCOMPARE(words({u"Ammy on iPhone"_s}, false), u"Connected"_s);
        QCOMPARE(words({u"Ammy on iPhone"_s, u"Ammy on iPad"_s}, false), u"Connected to 2 devices"_s);
        QCOMPARE(sourceStatus({}), u"Waiting…"_s);
    }

    void coverUrls()
    {
        const QString endpoint = u"https://mypc.example-tailnet.ts.net/now-playing"_s;
        const QString apple = u"https://is1-ssl.mzstatic.com/image/thumb/a/600x600bb.jpg"_s;
        QCOMPARE(coverUrl(u"https://mypc.example-tailnet.ts.net/art/0123abcd.jpg"_s, endpoint, 48000), u"http://127.0.0.1:48000/art/0123abcd.jpg"_s);
        QCOMPARE(coverUrl(u"https://MYPC.example-tailnet.ts.net/art/0123abcd.jpg"_s, u"https://mypc.example-tailnet.ts.net/"_s, 48000),
                 u"http://127.0.0.1:48000/art/0123abcd.jpg"_s);
        QCOMPARE(coverUrl(apple, endpoint, 48000), apple);
        // With no port to read from, Issun's own address stays as it is.
        QCOMPARE(coverUrl(u"https://mypc.example-tailnet.ts.net/art/0123abcd.jpg"_s, endpoint, 0), u"https://mypc.example-tailnet.ts.net/art/0123abcd.jpg"_s);
        QCOMPARE(coverUrl(QString(), endpoint, 48000), QString());
    }

    void addresses()
    {
        QCOMPARE(address(u"mypc.example-tailnet.ts.net"_s), std::optional(u"https://mypc.example-tailnet.ts.net"_s));
        QCOMPARE(address(u" https://mypc.example-tailnet.ts.net/now-playing/ "_s), std::optional(u"https://mypc.example-tailnet.ts.net"_s));
        QCOMPARE(address(u"  "_s), std::optional(QString()));
        for (const QString &typed : {u"http://mypc.example-tailnet.ts.net"_s, u"localhost"_s, u"https://a.b/x?y=1"_s, u"a b.c"_s})
            QVERIFY2(!address(typed), qPrintable(typed));
    }

    void codeEndpoints()
    {
        const QString own = u"https://mypc.example-tailnet.ts.net/now-playing"_s;
        QCOMPARE(codeEndpoint(u"https://relay.example.com"_s, own), u"https://relay.example.com/now-playing"_s);
        QCOMPARE(codeEndpoint(QString(), own), QString());
        QCOMPARE(codeEndpoint(std::nullopt, own), own);
    }

    void payloads()
    {
        const QString payload = IssunText::payload(u"https://mypc.example-tailnet.ts.net/now-playing"_s, u"abc"_s);
        QCOMPARE(payload, u"{\"endpoint\":\"https://mypc.example-tailnet.ts.net/now-playing\",\"key\":\"abc\"}"_s);
        QCOMPARE(QJsonDocument::fromJson(payload.toUtf8()).object().value(u"key").toString(), u"abc"_s);
        QCOMPARE(IssunText::payload(QString(), u"abc"_s), u"{\"key\":\"abc\"}"_s);
    }
};

QTEST_GUILESS_MAIN(TextTest)
#include "tst_text.moc"
