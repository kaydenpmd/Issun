// The window's side of the receiver (receiver.cpp), against the GNOME window's
// fake_receiver.py, which binds nothing and reaches nothing, with the same cases as
// the GNOME window's test_receiver.py.
#include "receiver.h"

#include <QElapsedTimer>
#include <QTest>

#include <memory>

using namespace Qt::StringLiterals;

class ReceiverTest : public QObject
{
    Q_OBJECT

private:
    QStringList m_kinds;

    std::unique_ptr<Receiver> start(const QString &mode, int sandboxMinimumMs = 10000)
    {
        qputenv("ISSUN_RECEIVER", QByteArray("python3 -I ") + ISSUN_FAKE_RECEIVER + ' ' + mode.toUtf8());
        auto receiver = std::make_unique<Receiver>(QStringList(), sandboxMinimumMs);
        m_kinds.clear();
        connect(receiver.get(), &Receiver::changed, this, [this](const QString &kind) {
            m_kinds << kind;
        });
        receiver->start();
        return receiver;
    }

    static void stop(Receiver &receiver)
    {
        bool stopped = false;
        receiver.stop([&stopped] {
            stopped = true;
        });
        QTRY_VERIFY_WITH_TIMEOUT(stopped, 15000);
    }

private Q_SLOTS:
    void eventsAndReplies()
    {
        auto receiver = start(u"normal"_s);
        QTRY_VERIFY_WITH_TIMEOUT(receiver->hasSnapshot(), 10000);
        QCOMPARE(receiver->hello().value(u"version").toString(), u"2026.12.22-dev"_s);
        QCOMPARE(m_kinds.mid(0, 4), QStringList({u"state"_s, u"hello"_s, u"settings"_s, u"snapshot"_s}));
        QVERIFY(receiver->problem().isEmpty());

        QList<QJsonObject> replies;
        const auto keep = [&replies](const QJsonObject &reply) {
            replies << reply;
        };
        receiver->request(u"newKey"_s, {}, keep);
        receiver->request(u"uptimeSummary"_s, {}, keep);
        receiver->request(u"enableFunnel"_s, {}, keep);
        QTRY_COMPARE_WITH_TIMEOUT(replies.size(), 3, 10000);
        QVERIFY(replies[0].value(u"ok").toBool());
        QCOMPARE(receiver->settings().value(u"key").toString(), u"nmlkjihgfedcba9876543210-yek-tset"_s);
        QCOMPARE(replies[1].value(u"text").toString(), u"no check-ins"_s);
        QVERIFY(!replies[2].value(u"ok").toBool());
        QCOMPARE(replies[2].value(u"output").toString(), u"Tailscale isn’t signed in."_s);
        stop(*receiver);
    }

    void aRequestWithNoReceiverFails()
    {
        Receiver receiver{QStringList()};
        QList<QJsonObject> replies;
        receiver.request(u"newKey"_s, {}, [&replies](const QJsonObject &reply) {
            replies << reply;
        });
        QTRY_COMPARE(replies.size(), 1);
        QCOMPARE(replies[0], QJsonObject({{u"ok"_s, false}, {u"error"_s, u"Issun’s receiver isn’t running."_s}}));
    }

    void linesWaitForTheReceiver()
    {
        Receiver receiver{QStringList()};
        receiver.log(u"[ui] a line before the receiver ran"_s);
        QCOMPARE(receiver.pending(), QStringList({u"[ui] a line before the receiver ran"_s}));
    }

    void anotherCopyIsRunning()
    {
        auto receiver = start(u"already"_s);
        QTRY_VERIFY_WITH_TIMEOUT(!receiver->problem().isEmpty(), 10000);
        QCOMPARE(receiver->problem(), u"Another copy of Issun is already running on this computer."_s);
        QCOMPARE(receiver->restarts(), 0);
        stop(*receiver);
    }

    void aReceiverThatStopsIsStartedAgain()
    {
        auto receiver = start(u"crash"_s);
        QTRY_VERIFY_WITH_TIMEOUT(!receiver->problem().isEmpty(), 10000);
        QCOMPARE(receiver->problem(), u"Issun’s receiver stopped, so Issun is starting it again."_s);
        QCOMPARE(receiver->restarts(), 1);
        const qsizetype hellos = m_kinds.count(u"hello"_s);
        QTRY_VERIFY_WITH_TIMEOUT(m_kinds.count(u"hello"_s) > hellos, 5000);
        stop(*receiver);
    }

    void aNewSandboxStartsAtOnce()
    {
        // With no minimum, every exit with 75 means a new sandbox, not a failure.
        auto receiver = start(u"sandbox"_s, 0);
        QTRY_VERIFY_WITH_TIMEOUT(m_kinds.count(u"hello"_s) >= 2, 10000);
        QVERIFY(receiver->problem().isEmpty());
        QCOMPARE(receiver->restarts(), 0);
        stop(*receiver);
    }

    void aReceiverThatWontStopGetsSigterm()
    {
        auto receiver = start(u"linger"_s);
        QTRY_VERIFY_WITH_TIMEOUT(receiver->hasSnapshot(), 10000);
        receiver->stopTimeoutMs = 1000;
        QElapsedTimer timer;
        timer.start();
        stop(*receiver);
        QVERIFY(timer.elapsed() < 5000);
        QVERIFY(!receiver->running());
    }
};

QTEST_GUILESS_MAIN(ReceiverTest)
#include "tst_receiver.moc"
