#include "qrcode.h"

#include <QPainter>
#include <QQuickWindow>

#include <qrencode.h>

#include <algorithm>
#include <cmath>

QrCode::QrCode(QQuickItem *parent)
    : QQuickPaintedItem(parent)
{
    setAntialiasing(false);
}

void QrCode::setText(const QString &text)
{
    if (text == m_text)
        return;
    m_text = text;
    remake();
    Q_EMIT textChanged();
}

void QrCode::setDark(bool dark)
{
    if (dark == m_dark)
        return;
    m_dark = dark;
    remake();
    Q_EMIT darkChanged();
}

void QrCode::remake()
{
    m_image = m_text.isEmpty() ? QImage() : code(m_text, m_dark);
    update();
}

void QrCode::paint(QPainter *painter)
{
    if (m_image.isNull())
        return;
    // The painter works in the item's units, and its picture has the window's
    // device pixels, so each module is sized and placed in whole device pixels.
    const qreal ratio = window() ? window()->effectiveDevicePixelRatio() : 1.0;
    const int side = m_image.width();
    const int available = int(std::floor(std::min(width(), height()) * ratio));
    const int module = std::max(1, available / side);
    const qreal size = module * side / ratio;
    const qreal x = std::round((width() - size) / 2 * ratio) / ratio;
    const qreal y = std::round((height() - size) / 2 * ratio) / ratio;
    painter->setRenderHint(QPainter::SmoothPixmapTransform, false);
    painter->drawImage(QRectF(x, y, size, size), m_image);
}

QImage QrCode::code(const QString &text, bool dark)
{
    const QByteArray bytes = text.toUtf8();
    // The whole text is one block of bytes, as QRCoder writes the same JSON on Windows.
    QRcode *qr = QRcode_encodeString8bit(bytes.constData(), 0, QR_ECLEVEL_M);
    if (!qr)
        return {};
    const int width = qr->width;
    const int side = width + 2 * QuietZone;
    const QRgb ink = dark ? qRgb(255, 255, 255) : qRgb(0, 0, 0);
    const QRgb paper = dark ? qRgb(0, 0, 0) : qRgb(255, 255, 255);
    QImage image(side, side, QImage::Format_RGB32);
    image.fill(paper);
    for (int y = 0; y < width; ++y) {
        for (int x = 0; x < width; ++x) {
            if (qr->data[y * width + x] & 1)
                image.setPixel(x + QuietZone, y + QuietZone, ink);
        }
    }
    QRcode_free(qr);
    return image;
}
