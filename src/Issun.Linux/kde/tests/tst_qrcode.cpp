// The QR code's picture (qrcode.cpp): one pixel a module, with the quiet zone of
// four modules, black on white, and white on black in the dark.
#include "qrcode.h"

#include <QTest>

using namespace Qt::StringLiterals;

namespace
{
const QString Payload = u"{\"endpoint\":\"https://mypc.example-tailnet.ts.net/now-playing\",\"key\":\"test-key-0123456789abcdefghijklmn\"}"_s;
}

class QrCodeTest : public QObject
{
    Q_OBJECT

private Q_SLOTS:
    void light()
    {
        const QImage image = QrCode::code(Payload, false);
        QVERIFY(!image.isNull());
        QCOMPARE(image.width(), image.height());
        // A version 1 code is 21 modules wide, and each version after it 4 more.
        const int modules = image.width() - 2 * QrCode::QuietZone;
        QVERIFY(modules >= 21);
        QCOMPARE((modules - 21) % 4, 0);
        QCOMPARE(image.pixel(0, 0), qRgb(255, 255, 255));
        // The corner of the finder pattern at the top left.
        QCOMPARE(image.pixel(QrCode::QuietZone, QrCode::QuietZone), qRgb(0, 0, 0));
    }

    void dark()
    {
        const QImage light = QrCode::code(Payload, false);
        const QImage dark = QrCode::code(Payload, true);
        QCOMPARE(dark.size(), light.size());
        QCOMPARE(dark.pixel(0, 0), qRgb(0, 0, 0));
        QCOMPARE(dark.pixel(QrCode::QuietZone, QrCode::QuietZone), qRgb(255, 255, 255));
    }

    void longerTextIsLarger()
    {
        QVERIFY(QrCode::code(Payload + Payload, false).width() > QrCode::code(Payload, false).width());
    }
};

QTEST_GUILESS_MAIN(QrCodeTest)
#include "tst_qrcode.moc"
