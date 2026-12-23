#include "portal.h"

#include "receiver.h"

#include <QDBusConnection>
#include <QDBusMessage>
#include <QDBusPendingCallWatcher>
#include <QDBusPendingReply>
#include <QRandomGenerator>
#include <QTimer>

#include <utility>

namespace
{
const QString Service = QStringLiteral("org.freedesktop.portal.Desktop");
const QString Path = QStringLiteral("/org/freedesktop/portal/desktop");
const QString Interface = QStringLiteral("org.freedesktop.portal.Background");
const QString Reason = QStringLiteral("Issun keeps showing what’s playing on Discord while its window is closed");
}

BackgroundPortal::BackgroundPortal(Receiver *receiver, bool available, QObject *parent)
    : QObject(parent)
    , m_receiver(receiver)
    , m_available(available)
{
}

void BackgroundPortal::request(bool autostart, const std::function<void(bool, bool, bool)> &done)
{
    if (!m_available) {
        m_receiver->log(QStringLiteral("[portal] not in a Flatpak, so there's no Background portal to ask"));
        QTimer::singleShot(0, this, [done] {
            done(false, false, false);
        });
        return;
    }
    if (m_done) {
        m_receiver->log(QStringLiteral("[portal] a request is still waiting, so this one is dropped"));
        QTimer::singleShot(0, this, [done] {
            done(false, false, false);
        });
        return;
    }
    QDBusConnection bus = QDBusConnection::sessionBus();
    const QString token = QStringLiteral("issun_%1").arg(QRandomGenerator::global()->generate(), 8, 16, QLatin1Char('0'));
    const QString sender = bus.baseService().mid(1).replace(u'.', u'_');
    m_handle = QStringLiteral("/org/freedesktop/portal/desktop/request/%1/%2").arg(sender, token);
    m_done = done;
    bus.connect(Service, m_handle, QStringLiteral("org.freedesktop.portal.Request"), QStringLiteral("Response"), this,
                SLOT(answered(uint, QVariantMap)));

    const QStringList commandLine{QStringLiteral("issun"), QStringLiteral("--background")};
    QDBusMessage call = QDBusMessage::createMethodCall(Service, Path, Interface, QStringLiteral("RequestBackground"));
    call << QString() << QVariantMap{{QStringLiteral("handle_token"), token},
                                     {QStringLiteral("reason"), Reason},
                                     {QStringLiteral("autostart"), autostart},
                                     {QStringLiteral("commandline"), commandLine},
                                     {QStringLiteral("dbus-activatable"), false}};
    m_receiver->log(QStringLiteral("[portal] RequestBackground with autostart %1 and the command %2")
                        .arg(autostart ? QStringLiteral("true") : QStringLiteral("false"), commandLine.join(u' ')));
    auto *watcher = new QDBusPendingCallWatcher(bus.asyncCall(call), this);
    connect(watcher, &QDBusPendingCallWatcher::finished, this, [this](QDBusPendingCallWatcher *finished) {
        finished->deleteLater();
        if (!finished->isError())
            return;
        m_receiver->log(QStringLiteral("[portal] RequestBackground failed: %1").arg(finished->error().message()));
        QDBusConnection::sessionBus().disconnect(Service, m_handle, QStringLiteral("org.freedesktop.portal.Request"),
                                                 QStringLiteral("Response"), this, SLOT(answered(uint, QVariantMap)));
        const auto done = std::exchange(m_done, {});
        done(false, false, false);
    });
}

void BackgroundPortal::answered(uint response, const QVariantMap &results)
{
    QDBusConnection::sessionBus().disconnect(Service, m_handle, QStringLiteral("org.freedesktop.portal.Request"), QStringLiteral("Response"), this,
                                             SLOT(answered(uint, QVariantMap)));
    const bool background = results.value(QStringLiteral("background")).toBool();
    const bool autostart = results.value(QStringLiteral("autostart")).toBool();
    m_receiver->log(QStringLiteral("[portal] RequestBackground answered %1: background %2, autostart %3")
                        .arg(response)
                        .arg(background ? QStringLiteral("true") : QStringLiteral("false"), autostart ? QStringLiteral("true") : QStringLiteral("false")));
    const auto done = std::exchange(m_done, {});
    if (done)
        done(response == 0, background, autostart);
}

void BackgroundPortal::setStatus(const QString &line)
{
    if (!m_available || line == m_lastStatus)
        return;
    m_lastStatus = line;
    QDBusMessage call = QDBusMessage::createMethodCall(Service, Path, Interface, QStringLiteral("SetStatus"));
    call << QVariantMap{{QStringLiteral("message"), line}};
    auto *watcher = new QDBusPendingCallWatcher(QDBusConnection::sessionBus().asyncCall(call), this);
    connect(watcher, &QDBusPendingCallWatcher::finished, this, [this, line](QDBusPendingCallWatcher *finished) {
        finished->deleteLater();
        if (finished->isError())
            m_receiver->log(QStringLiteral("[portal] SetStatus failed: %1").arg(finished->error().message()));
        else
            m_receiver->log(QStringLiteral("[portal] status line: %1").arg(line));
    });
}
