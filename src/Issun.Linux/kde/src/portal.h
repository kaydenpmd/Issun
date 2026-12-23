// Flatpak's Background portal, org.freedesktop.portal.Background, which lets Issun run
// with its window closed and starts it at login. KDE's portal writes the login entry
// with the command Issun gives, as GNOME's does. Outside a Flatpak there's no portal
// to ask, and the window says so in the log.
#pragma once

#include <QObject>
#include <QString>
#include <QVariantMap>

#include <functional>

class Receiver;

class BackgroundPortal : public QObject
{
    Q_OBJECT

public:
    BackgroundPortal(Receiver *receiver, bool available, QObject *parent = nullptr);

    // Asks to run in the background, and to start at login when autostart is
    // true, then calls done with whether the portal answered, and whether Issun
    // starts at login.
    void request(bool autostart, const std::function<void(bool answered, bool autostart)> &done);
    // The line some desktops show under Issun among apps running in the background.
    // Sent only when it changes.
    void setStatus(const QString &line);

private Q_SLOTS:
    void answered(uint response, const QVariantMap &results);

private:
    void disconnectResponse();

    Receiver *m_receiver;
    bool m_available;
    QString m_lastStatus;
    QString m_handle;
    std::function<void(bool, bool)> m_done;
};
