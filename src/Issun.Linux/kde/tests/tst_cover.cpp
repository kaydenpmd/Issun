// A cover that fails (Cover.qml), against a server of the test's own on a free port.
#include <QBuffer>
#include <QImage>
#include <QQmlComponent>
#include <QQmlContext>
#include <QQmlEngine>
#include <QTcpServer>
#include <QTcpSocket>
#include <QTest>

#include <memory>

using namespace Qt::StringLiterals;

// The controller's place in the QML, for its log alone.
class Issun : public QObject
{
    Q_OBJECT

public:
    QStringList lines;

    Q_INVOKABLE void log(const QString &line)
    {
        lines << line;
    }
};

class CoverTest : public QObject
{
    Q_OBJECT

public:
    // The build has no display.
    static void initMain()
    {
        qputenv("QT_QPA_PLATFORM", "offscreen");
    }

private Q_SLOTS:
    void aCoverThatFailsIsAskedForAgain()
    {
        QImage picture(2, 2, QImage::Format_RGB32);
        picture.fill(Qt::red);
        QBuffer png;
        QVERIFY(picture.save(&png, "PNG"));

        // Refuses, stops halfway, and then works.
        const QByteArray whole = "HTTP/1.1 200 OK\r\nConnection: close\r\nContent-Length: " + QByteArray::number(png.size()) + "\r\n\r\n" + png.data();
        const QList<QByteArray> answers{
            "HTTP/1.1 503 Service Unavailable\r\nConnection: close\r\nContent-Length: 0\r\n\r\n",
            whole.chopped(png.size() / 2),
            whole,
        };
        QTcpServer server;
        QVERIFY(server.listen(QHostAddress::LocalHost));
        int requests = 0;
        connect(&server, &QTcpServer::newConnection, this, [&] {
            QTcpSocket *socket = server.nextPendingConnection();
            connect(socket, &QTcpSocket::readyRead, socket, [&, socket] {
                if (socket->readAll().endsWith("\r\n\r\n") && requests < answers.size())
                    socket->write(answers[requests++]);
            });
        });

        Issun issun;
        QQmlEngine engine;
        engine.rootContext()->setContextProperty(u"issun"_s, &issun);
        QQmlComponent component(&engine, QUrl::fromLocalFile(QStringLiteral(ISSUN_COVER_QML)));
        const std::unique_ptr<QObject> cover(component.create());
        QVERIFY2(cover, qPrintable(component.errorString()));
        cover->setProperty("timeLimit", 500);
        cover->setProperty("retryAfter", 500);
        const QString url = u"http://127.0.0.1:%1/cover.png"_s.arg(server.serverPort());
        cover->setProperty("source", QUrl(url));

        QTRY_COMPARE_WITH_TIMEOUT(issun.lines.size(), 1, 10000);
        QCOMPARE(issun.lines[0], u"[ui] couldn't load the cover from "_s + url);
        QCOMPARE(requests, 1);
        QTRY_COMPARE_WITH_TIMEOUT(issun.lines.size(), 2, 10000);
        QCOMPARE(issun.lines[1], u"[ui] couldn't load the cover from %1: it isn't whole after 0.5 s"_s.arg(url));
        QCOMPARE(requests, 2);
        QTRY_COMPARE_WITH_TIMEOUT(issun.lines.size(), 3, 10000);
        QVERIFY2(issun.lines[2].startsWith(u"[ui] loaded the cover, "_s), qPrintable(issun.lines[2]));
        QCOMPARE(requests, 3);
    }
};

QTEST_MAIN(CoverTest)
#include "tst_cover.moc"
