// The QR code with the endpoint and the key, from libqrencode at error correction M,
// as the GNOME window, Windows and the Mac make it: black on white, or white on black
// in the dark, with the standard quiet zone of four modules. Each module is a whole
// number of device pixels, so the code stays sharp at any scale. KDE Frameworks'
// Prison makes its codes with libqrencode too, but at error correction Q whenever
// the text fits, with no setting for the level, so it can't make the same code.
#pragma once

#include <QImage>
#include <QQuickPaintedItem>
#include <QtQml/qqmlregistration.h>

class QrCode : public QQuickPaintedItem
{
    Q_OBJECT
    QML_ELEMENT
    Q_PROPERTY(QString text READ text WRITE setText NOTIFY textChanged)
    Q_PROPERTY(bool dark READ dark WRITE setDark NOTIFY darkChanged)

public:
    static constexpr int QuietZone = 4;

    explicit QrCode(QQuickItem *parent = nullptr);

    QString text() const { return m_text; }
    void setText(const QString &text);
    bool dark() const { return m_dark; }
    void setDark(bool dark);

    void paint(QPainter *painter) override;

    // The code for text, one pixel a module. A null image when libqrencode can't
    // make one.
    static QImage code(const QString &text, bool dark);

Q_SIGNALS:
    void textChanged();
    void darkChanged();

private:
    void remake();

    QString m_text;
    bool m_dark = false;
    QImage m_image;
};
